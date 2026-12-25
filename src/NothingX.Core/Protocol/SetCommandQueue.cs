namespace NothingX.Core.Protocol;

/// <summary>
/// Serializes 0xF0xx write commands so only one mutation is in flight at a time,
/// matching the ACK pattern (resp &amp; 0x8000 == 0, resp &amp; 0x7FFF == req &amp; 0x7FFF, seq == opId)
/// with a configurable timeout (default 2s, matching radiance-project/ear-web).
/// </summary>
public sealed class SetCommandQueue : IDisposable
{
    private sealed record PendingWrite(ushort Command, byte Sequence, byte[] Payload, TaskCompletionSource<bool> Completion);

    private readonly Func<ushort, byte, byte[], Task> _sendRaw;
    private readonly Func<byte> _nextSequence;
    private readonly TimeSpan _ackTimeout;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _lock = new();
    private PendingWrite? _inflight;
    private CancellationTokenSource? _timeoutCts;
    private bool _disposed;

    public event Action<ushort, byte, string>? TimedOut;

    public SetCommandQueue(
        Func<ushort, byte, byte[], Task> sendRaw,
        Func<byte> nextSequence,
        TimeSpan? ackTimeout = null)
    {
        _sendRaw = sendRaw;
        _nextSequence = nextSequence;
        _ackTimeout = ackTimeout ?? TimeSpan.FromSeconds(2);
    }

    public async Task<bool> EnqueueAsync(ushort command, byte[] payload, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            byte seq = _nextSequence();
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(_ackTimeout);

            lock (_lock)
            {
                _inflight = new PendingWrite(command, seq, payload, tcs);
                _timeoutCts = timeoutCts;
            }

            using var reg = timeoutCts.Token.Register(() =>
            {
                PendingWrite? timedOut = null;
                lock (_lock)
                {
                    if (_inflight is not null && ReferenceEquals(_inflight.Completion, tcs))
                    {
                        timedOut = _inflight;
                        _inflight = null;
                        _timeoutCts = null;
                    }
                }
                if (timedOut is not null)
                {
                    TimedOut?.Invoke(timedOut.Command, timedOut.Sequence, "No ACK received before timeout");
                    timedOut.Completion.TrySetResult(false);
                }
            });

            await _sendRaw(command, seq, payload).ConfigureAwait(false);
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                _inflight = null;
                _timeoutCts = null;
            }
            _gate.Release();
        }
    }

    public bool TryCompleteAck(EarFrame frame)
    {
        lock (_lock)
        {
            if (_inflight is null)
            {
                return false;
            }

            if (NothingCommands.IsAckFor(frame.Command, _inflight.Command) &&
                (frame.Sequence == _inflight.Sequence || frame.Sequence == 0))
            {
                var pending = _inflight;
                _inflight = null;
                _timeoutCts = null;
                pending.Completion.TrySetResult(true);
                return true;
            }
        }
        return false;
    }

    public void CancelPending()
    {
        lock (_lock)
        {
            _inflight?.Completion.TrySetResult(false);
            _inflight = null;
            _timeoutCts?.Cancel();
            _timeoutCts = null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        CancelPending();
        _gate.Dispose();
    }
}
