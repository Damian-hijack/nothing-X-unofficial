using System.Buffers.Binary;
using System.Text;
using NothingX.Core.Devices;
using NothingX.Core.Protocol;

namespace NothingX.Core.Transport;

/// <summary>
/// Full binary-protocol virtual Nothing / CMF device for offline testing, demos, and UI development.
/// Responds to real SPP frames (including B187 payload-only CRC mode and 6-byte ANC format).
/// </summary>
public sealed class SimulatedNothingDevice : INothingTransport
{
    private readonly FrameCodec _rxParser = new();
    private DeviceProfile _profile;
    private bool _connected;
    private bool _useB187Quirks;

    // Virtual device state
    private byte _ancModeByte = PayloadCodec.AncHighByte;
    private bool _personalizedAnc;
    private int _eqPreset = 3;
    private float _customBass = 1.5f;
    private float _customMid = 0.0f;
    private float _customTreble = 2.0f;
    private bool _advancedEqEnabled;
    private List<EqBand> _advancedBands =
    [
        new(EqBand.Peak, 1.5f, 60f, 1.0f),
        new(EqBand.Peak, 0.5f, 150f, 1.2f),
        new(EqBand.Peak, 0.0f, 400f, 1.4f),
        new(EqBand.Peak, -0.5f, 1000f, 1.2f),
        new(EqBand.Peak, 0.5f, 2500f, 1.2f),
        new(EqBand.Peak, 1.5f, 5000f, 1.1f),
        new(EqBand.Peak, 2.0f, 10000f, 1.0f),
        new(EqBand.Peak, 1.0f, 14000f, 0.8f)
    ];
    private bool _bassEnabled = true;
    private int _bassLevel = 3;
    private SpatialAudioMode _spatialMode = SpatialAudioMode.Off;
    private bool _inEarEnabled = true;
    private bool _latencyEnabled;
    private bool _dualEnabled = true;
    private bool _mimiEnabled;
    private bool _caseLedEnabled = true;
    private bool _superMicEnabled;
    private bool _callTransparency;
    private bool _walkieTalkie;
    private bool _longPower;
    private bool _ringLeft;
    private bool _ringRight;
    private bool _ringHeadphone;
    private int _batteryLeft = 86;
    private int _batteryRight = 84;
    private int _batteryCase = 68;
    private int _batteryStereo = 92;
    private byte[] _gestureBytes;

    public bool IsConnected => _connected;
    public bool IsSimulated => true;
    public string? ConnectedDeviceId => _connected ? $"sim:{_profile.Id}" : null;
    public string? ConnectedDeviceName => _connected ? _profile.DisplayName : null;
    public string? ConnectedMacAddress => _connected ? "AA:BB:CC:11:22:33" : null;

    public event Action<byte[]>? BytesReceived;
    public event Action<string>? Disconnected;
    public event Action<string, string>? DiagnosticLog;

    public SimulatedNothingDevice(string modelId = "cmf_buds_pro_2")
    {
        _profile = DeviceCatalog.FindById(modelId) ?? DeviceCatalog.FindById("ear_2")!;
        _useB187Quirks = _profile.Id == "cmf_buds_pro_2";
        _eqPreset = _profile.Presets.FirstOrDefault()?.Index ?? 0;
        _gestureBytes = BuildDefaultGestures(_profile);
    }

    public void SelectModel(string modelId)
    {
        _profile = DeviceCatalog.FindById(modelId) ?? _profile;
        _useB187Quirks = _profile.Id == "cmf_buds_pro_2";
        _eqPreset = _profile.Presets.FirstOrDefault()?.Index ?? 0;
        _gestureBytes = BuildDefaultGestures(_profile);
    }

    public Task<IReadOnlyList<PairedDeviceInfo>> DiscoverDevicesAsync(CancellationToken ct = default)
    {
        IReadOnlyList<PairedDeviceInfo> list = DeviceCatalog.All
            .Select((p, idx) => new PairedDeviceInfo(
                $"sim:{p.Id}",
                $"{p.DisplayName} (Demo)",
                $"AA:BB:CC:11:{(idx / 16):X1}{(idx % 16):X1}:{p.ModelCode[^2..]}",
                p.Id == _profile.Id && _connected,
                true,
                IsSimulated: true))
            .ToList();
        return Task.FromResult(list);
    }

    public Task ConnectAsync(PairedDeviceInfo device, CancellationToken ct = default)
    {
        string id = device.Id.StartsWith("sim:", StringComparison.OrdinalIgnoreCase)
            ? device.Id[4..]
            : device.Id;
        SelectModel(id);
        _connected = true;
        DiagnosticLog?.Invoke("SIM", $"Virtual RFCOMM channel opened to {_profile.DisplayName} ({_profile.ModelCode})");
        return Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        if (_connected)
        {
            _connected = false;
            DiagnosticLog?.Invoke("SIM", $"Virtual RFCOMM disconnected from {_profile.DisplayName}");
            Disconnected?.Invoke("User disconnected (Simulator)");
        }
        return Task.CompletedTask;
    }

    public Task SendAsync(byte[] frame, CancellationToken ct = default)
    {
        if (!_connected)
        {
            throw new InvalidOperationException("Simulator device is not connected.");
        }

        var frames = _rxParser.Feed(frame);
        foreach (var req in frames)
        {
            HandleRequest(req);
        }
        return Task.CompletedTask;
    }

    public void EmitBatteryPush(int left, int right, int caseLevel, bool caseCharging = false)
    {
        _batteryLeft = Math.Clamp(left, 0, 100);
        _batteryRight = Math.Clamp(right, 0, 100);
        _batteryCase = Math.Clamp(caseLevel, 0, 100);
        byte[] payload = BuildBatteryPayload(caseCharging);
        byte[] raw = FrameCodec.Encode(NothingCommands.PushBattery, 0, payload, payloadOnlyCrc: _useB187Quirks);
        raw[1] = NothingCommands.PushCrcFlags;
        if (!_useB187Quirks)
        {
            ushort full = Crc16Arc.Compute(raw.AsSpan(0, raw.Length - 2));
            raw[^2] = (byte)(full & 0xFF);
            raw[^1] = (byte)(full >> 8);
        }
        BytesReceived?.Invoke(raw);
    }

    private void Reply(ushort cmd, byte seq, byte[] payload)
    {
        byte[] raw = FrameCodec.Encode(cmd, seq, payload, payloadOnlyCrc: _useB187Quirks);
        BytesReceived?.Invoke(raw);
    }

    private void HandleRequest(EarFrame req)
    {
        ushort respCmd = (ushort)(req.Command & 0x7FFF);

        switch (req.Command)
        {
            case NothingCommands.ReadModelId:
            {
                string code = _useB187Quirks ? "B187" : _profile.ModelCode;
                if (code.Length == 4 && code[0] == 'B')
                {
                    byte lo = Convert.ToByte(code[2..4], 16);
                    byte hi = (byte)(0xB0 | (code[1] - '0'));
                    Reply(respCmd, req.Sequence, [lo, hi]);
                }
                else
                {
                    Reply(respCmd, req.Sequence, []);
                }
                break;
            }
            case NothingCommands.ReadSerial:
            {
                string serial = _profile.SerialPrefixes.FirstOrDefault() is { } p
                    ? $"{p}46032540000326"
                    : $"SH24{(_profile.SerialSkus.FirstOrDefault() ?? "17")}99001234";
                byte[] header = new byte[7];
                byte[] body = Encoding.ASCII.GetBytes($"1,4,{serial}\n");
                Reply(respCmd, req.Sequence, [.. header, .. body]);
                break;
            }
            case NothingCommands.ReadFirmware:
                Reply(respCmd, req.Sequence, Encoding.ASCII.GetBytes(_useB187Quirks ? "1.0.1.74" : "1.0.1.102"));
                break;
            case NothingCommands.ReadBattery:
                Reply(respCmd, req.Sequence, BuildBatteryPayload(caseCharging: false));
                break;
            case NothingCommands.ReadAnc:
                Reply(respCmd, req.Sequence, _useB187Quirks
                    ? [0x02, 0x01, 0x00, 0x01, _ancModeByte, 0x00]
                    : [0x01, _ancModeByte, 0x00]);
                break;
            case NothingCommands.ReadAncConfig:
                Reply(respCmd, req.Sequence, []); // Matches live B187 trace
                break;
            case NothingCommands.ReadEqPreset:
            case NothingCommands.ReadListeningMode:
                Reply(respCmd, req.Sequence, [(byte)_eqPreset]);
                break;
            case NothingCommands.ReadPersonalizedAnc:
                Reply(respCmd, req.Sequence, _profile.Features.PersonalizedAnc ? [_personalizedAnc ? (byte)1 : (byte)0, 0x01] : []);
                break;
            case NothingCommands.ReadMimiEnable:
                Reply(respCmd, req.Sequence, _profile.Features.PersonalSoundProfile ? [_mimiEnabled ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadSoundProfileId:
                Reply(respCmd, req.Sequence, _profile.Features.PersonalSoundProfile
                    ? Encoding.ASCII.GetBytes("a4f8c2d9103b4e5f7c2a9b10d3e4f5a6")
                    : []);
                break;
            case NothingCommands.ReadInEar:
                Reply(respCmd, req.Sequence, [0x03, 0x01, _inEarEnabled ? (byte)1 : (byte)0, 0x02, 0x00, 0x03, 0x01]);
                break;
            case NothingCommands.ReadLatency:
                Reply(respCmd, req.Sequence, [_latencyEnabled ? (byte)1 : (byte)2]);
                break;
            case NothingCommands.ReadEnhancedBass:
                Reply(respCmd, req.Sequence, _profile.Features.BassEnhance
                    ? PayloadCodec.EncodeEnhancedBass(_bassEnabled, _bassLevel, _profile.Features.ThreeStageBass)
                    : []);
                break;
            case NothingCommands.ReadSpatialAudio:
                Reply(respCmd, req.Sequence, _profile.Features.SpatialAudio
                    ? PayloadCodec.EncodeSpatialAudio(_spatialMode)
                    : []);
                break;
            case NothingCommands.ReadDualEnable:
                Reply(respCmd, req.Sequence, _profile.Features.DualConnection ? [_dualEnabled ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadDualList:
                Reply(respCmd, req.Sequence, _profile.Features.DualConnection
                    ? BuildDualListPayload(req.Payload.Length >= 1 ? req.Payload[0] : 0)
                    : []);
                break;
            case NothingCommands.ReadCustomEq:
                Reply(respCmd, req.Sequence, PayloadCodec.EncodeCustomEq(_customBass, _customMid, _customTreble, _profile.CustomEqSpec));
                break;
            case NothingCommands.ReadAdvancedEqStatus:
                Reply(respCmd, req.Sequence, _profile.Features.AdvancedEq ? [_advancedEqEnabled ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadAdvancedEqBands:
                Reply(respCmd, req.Sequence, _profile.Features.AdvancedEq ? PayloadCodec.EncodeAdvancedEqBands(_advancedBands) : []);
                break;
            case NothingCommands.ReadLedCaseColor:
                Reply(respCmd, req.Sequence, _profile.Features.CaseLed ? [_caseLedEnabled ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadSuperMicEnable:
                Reply(respCmd, req.Sequence, _profile.Features.SuperMic ? [_superMicEnabled ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadCallTransparency:
                Reply(respCmd, req.Sequence, _profile.Features.CallTransparency ? [_callTransparency ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadWalkieTalkieMode:
                Reply(respCmd, req.Sequence, _profile.Features.WalkieTalkieMode ? [_walkieTalkie ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadLongPowerMode:
                Reply(respCmd, req.Sequence, _profile.Features.LongPowerMode ? [_longPower ? (byte)1 : (byte)0] : []);
                break;
            case NothingCommands.ReadGestures:
                Reply(respCmd, req.Sequence, _gestureBytes);
                break;
            case NothingCommands.ReadFindState:
                Reply(respCmd, req.Sequence, _profile.FormFactor is FormFactor.OverEar or FormFactor.Neckband
                    ? [0x01, 0x06, _ringHeadphone ? (byte)1 : (byte)0]
                    : [0x02, 0x02, _ringLeft ? (byte)1 : (byte)0, 0x03, _ringRight ? (byte)1 : (byte)0]);
                break;

            // Writes -> ACK (0x70xx)
            case NothingCommands.SetAnc:
                if (req.Payload.Length >= 2) _ancModeByte = req.Payload[1];
                Reply(respCmd, req.Sequence, [0x00]);
                break;
            case NothingCommands.SetEqPreset:
            case NothingCommands.SetListeningMode:
                if (req.Payload.Length >= 1) _eqPreset = req.Payload[0];
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetPersonalizedAnc:
                if (req.Payload.Length >= 1) _personalizedAnc = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, [0x00]);
                break;
            case NothingCommands.SetMimiEnable:
                if (req.Payload.Length >= 1) _mimiEnabled = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetInEar:
                if (req.Payload.Length >= 3) _inEarEnabled = req.Payload[2] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetLatency:
                if (req.Payload.Length >= 1) _latencyEnabled = req.Payload[0] == 0x01;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetEnhancedBass:
                var bass = PayloadCodec.DecodeEnhancedBass(req.Payload, _profile.Features.ThreeStageBass);
                if (bass is not null)
                {
                    _bassEnabled = bass.Value.Enabled;
                    _bassLevel = bass.Value.Level;
                }
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetSpatialAudio:
                _spatialMode = PayloadCodec.DecodeSpatialAudio(req.Payload);
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetDualEnable:
                if (req.Payload.Length >= 1) _dualEnabled = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetDualConnect:
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetCustomEq:
                var ceq = PayloadCodec.DecodeCustomEq(req.Payload);
                if (ceq is not null)
                {
                    _customBass = ceq.Value.Bass;
                    _customMid = ceq.Value.Mid;
                    _customTreble = ceq.Value.Treble;
                }
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetAdvancedEqEnabled:
                if (req.Payload.Length >= 1) _advancedEqEnabled = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetAdvancedEqBands:
                var bands = PayloadCodec.DecodeAdvancedEqBands(req.Payload);
                if (bands.Count > 0) _advancedBands = bands;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetLedCaseColor:
                if (req.Payload.Length >= 1) _caseLedEnabled = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetSuperMicEnable:
                if (req.Payload.Length >= 1) _superMicEnabled = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetCallTransparency:
                if (req.Payload.Length >= 1) _callTransparency = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetWalkieTalkieMode:
                if (req.Payload.Length >= 1) _walkieTalkie = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetLongPowerMode:
                if (req.Payload.Length >= 1) _longPower = req.Payload[0] != 0;
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetRingBuds:
                if (req.Payload.Length == 1)
                {
                    bool on = req.Payload[0] == 0x01;
                    _ringLeft = on;
                    _ringRight = on;
                }
                else if (req.Payload.Length >= 2)
                {
                    bool on = req.Payload[1] == 0x01;
                    switch (req.Payload[0])
                    {
                        case 0x02: _ringLeft = on; break;
                        case 0x03: _ringRight = on; break;
                        case 0x06: _ringHeadphone = on; break;
                    }
                }
                Reply(respCmd, req.Sequence, []);
                break;
            case NothingCommands.SetUtcTime:
                Reply(respCmd, req.Sequence, []);
                break;
            default:
                if (NothingCommands.IsSetCommand(req.Command))
                {
                    Reply(respCmd, req.Sequence, []);
                }
                else
                {
                    Reply(respCmd, req.Sequence, []);
                }
                break;
        }
    }

    private byte[] BuildBatteryPayload(bool caseCharging)
    {
        if (_profile.FormFactor is FormFactor.OverEar or FormFactor.Neckband)
        {
            return [0x01, PayloadCodec.BatteryStereoId, (byte)_batteryStereo];
        }
        byte caseByte = (byte)(_batteryCase | (caseCharging ? PayloadCodec.BatteryChargingMask : 0));
        return
        [
            0x03,
            PayloadCodec.BatteryLeftId, (byte)_batteryLeft,
            PayloadCodec.BatteryRightId, (byte)_batteryRight,
            PayloadCodec.BatteryCaseId, caseByte
        ];
    }

    private static byte[] BuildDualListPayload(int offset)
    {
        var entries = new[]
        {
            (Flags: (byte)0x11, Mac: new byte[] { 0x4A, 0x12, 0x8F, 0x33, 0x90, 0x01 }, Name: "Windows Workstation"),
            (Flags: (byte)0x01, Mac: new byte[] { 0x9C, 0x54, 0x2B, 0xA0, 0x17, 0xC4 }, Name: "Nothing Phone (3)")
        };
        if (offset < 0 || offset >= entries.Length)
        {
            return [0x00, 0x00, 0x00];
        }
        var slice = entries.Skip(offset).ToArray();
        var bytes = new List<byte> { 0x00, 0x00, (byte)slice.Length };
        foreach (var e in slice)
        {
            bytes.Add(e.Flags);
            bytes.AddRange(e.Mac);
            byte[] nameBytes = Encoding.UTF8.GetBytes(e.Name);
            bytes.Add((byte)nameBytes.Length);
            bytes.AddRange(nameBytes);
        }
        return bytes.ToArray();
    }

    private static byte[] BuildDefaultGestures(DeviceProfile profile)
    {
        var entries = new List<(byte dev, byte btn, byte type, byte action)>
        {
            (0x02, 0x01, 0x02, 0x09), // Left double -> Skip Forward
            (0x02, 0x01, 0x03, 0x08), // Left triple -> Skip Back
            (0x02, 0x01, 0x07, 0x16), // Left hold -> Noise Control
            (0x02, 0x01, 0x09, 0x01), // Left double-hold -> No Action
            (0x03, 0x01, 0x02, 0x09),
            (0x03, 0x01, 0x03, 0x08),
            (0x03, 0x01, 0x07, 0x16),
            (0x03, 0x01, 0x09, 0x01)
        };
        if (profile.Features.SmartDial)
        {
            entries.AddRange(
            [
                (0x04, 0x01, 0x01, 0x02), // Single press -> Play/Pause
                (0x04, 0x01, 0x02, 0x09), // Double press -> Skip Forward
                (0x04, 0x01, 0x03, 0x08), // Triple press -> Skip Back
                (0x04, 0x01, 0x07, 0x16), // Press & hold -> Noise Control
                (0x04, 0x01, 0x0A, 0x17), // Rotate -> Volume Control
            ]);
        }

        var result = new byte[1 + (entries.Count * 4)];
        result[0] = (byte)entries.Count;
        int offset = 1;
        foreach (var e in entries)
        {
            result[offset++] = e.dev;
            result[offset++] = e.btn;
            result[offset++] = e.type;
            result[offset++] = e.action;
        }
        return result;
    }

    public ValueTask DisposeAsync()
    {
        _connected = false;
        return ValueTask.CompletedTask;
    }
}
