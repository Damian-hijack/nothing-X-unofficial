/* Nothing X for Windows — Live Bluetooth WebView2 Bridge (No Demo Mode) */
(() => {
  "use strict";

  const hasWebView2 = !!(window.chrome && window.chrome.webview && window.chrome.webview.postMessage);
  const pending = new Map();
  let reqCounter = 0;

  let settings = {
    theme: "dark",
    autoConnect: true,
    startMinimizedToTray: false,
    launchOnStartup: false,
    rememberLowLatencyPerDevice: true
  };
  let logs = [];
  let state = {
    isConnected: false,
    isSimulated: false,
    connectionStatus: "Waiting for earbuds…",
    deviceName: "Waiting for Earbuds",
    macAddress: "",
    modelCode: "UNKNOWN",
    firmwareVersion: "",
    profileId: "",
    profile: null,
    battery: {
      left: { level: 0, isCharging: false, connected: false },
      right: { level: 0, isCharging: false, connected: false },
      case: { level: 0, isCharging: false, connected: false },
      stereo: { level: 0, isCharging: false, connected: false },
      singleBudInCaseHint: null
    },
    ancMode: "Off",
    ancStrength: "High",
    personalizedAnc: false,
    eqPresetIndex: 0,
    customBass: 0,
    customMid: 0,
    customTreble: 0,
    advancedEqEnabled: false,
    advancedEqBands: [],
    bassEnhanceEnabled: false,
    bassEnhanceLevel: 1,
    spatialAudioMode: "Off",
    inEarDetection: false,
    lowLatencyMode: false,
    dualConnectionEnabled: false,
    dualConnectionStatusKnown: false,
    dualDevices: [],
    personalSoundProfileEnabled: false,
    soundProfileId: "",
    caseLedEnabled: false,
    superMicEnabled: false,
    callTransparencyEnabled: false,
    longPowerModeEnabled: false,
    isRingingLeft: false,
    isRingingRight: false,
    isRingingHeadphone: false,
    gestures: []
  };

  let isPortableMode = true;
  let isDeveloperMode = false;
  let logsLoaded = false;
  let appVersion = "1.3.7";

  function postWindowAction(action) {
    if (!hasWebView2) return;
    try {
      window.chrome.webview.postMessage(JSON.stringify({ id: "win", action, payload: {} }));
    } catch (err) {
      console.error("Window action error:", err);
    }
  }

  function applyDeveloperMode() {
    const navBtn = document.getElementById("logsNavBtn");
    const viewLogs = document.getElementById("view-logs");
    if (isDeveloperMode) {
      if (navBtn) navBtn.classList.remove("hidden");
      if (!logsLoaded && hasWebView2) {
        logsLoaded = true;
        safeRpc("getLogs").then(loadedLogs => {
          if (Array.isArray(loadedLogs)) {
            logs = loadedLogs;
            renderLogs();
          }
        }).catch(() => { });
      }
      return;
    }
    if (navBtn) navBtn.remove();
    if (viewLogs) viewLogs.remove();
    logs = [];
    if (!document.querySelector(".view.active")) {
      switchView("device");
    }
  }

  function renderVariantBadge() {
    const badge = document.getElementById("modeBadge");
    const showBadge = isDeveloperMode || isPortableMode;
    if (badge) {
      badge.textContent = isDeveloperMode ? "DEVELOPER" : (isPortableMode ? "PORTABLE" : "");
      badge.classList.toggle("hidden", !showBadge);
    }
    const ver = document.getElementById("versionChip");
    if (ver) {
      ver.textContent = isDeveloperMode
        ? `DEVELOPER v${appVersion}`
        : (isPortableMode ? `PORTABLE v${appVersion}` : `v${appVersion}`);
    }
    const infoTitle = document.getElementById("variantInfoLabel");
    const infoBody = document.getElementById("variantInfoBody");
    if (infoTitle) {
      infoTitle.textContent = isDeveloperMode
        ? "Developer Info & Credits"
        : (isPortableMode ? "Portable Info & Credits" : "Info & Credits");
    }
    if (infoBody) {
      if (isDeveloperMode) {
        infoBody.innerHTML = '<strong>Developer Build:</strong> Private diagnostic build with the live Bluetooth SPP <strong>Logs</strong> tab enabled. Settings, cache, and custom JSON profiles live beside the executable in <code>.\\data\\</code> (read-only fallback: <code>%LocalAppData%\\NothingX\\</code>).';
      } else if (isPortableMode) {
        infoBody.innerHTML = '<strong>True Single-EXE Portable:</strong> All UI assets &amp; fonts are embedded inside <code>NothingX-Portable-win-x64.exe</code>. Settings, cache, and custom JSON profiles live beside the executable in <code>.\\data\\</code> (read-only fallback: <code>%LocalAppData%\\NothingX\\</code>).';
      } else {
        infoBody.innerHTML = '<strong>Standalone Windows App:</strong> Per-user install under <code>%LocalAppData%\\Programs\\NothingX\\</code> with Start Menu &amp; Uninstall support. Settings, cache, and custom JSON profiles live in <code>%LocalAppData%\\NothingX\\</code>.';
      }
    }
    document.title = isDeveloperMode
      ? "NOTHING X — Developer"
      : (isPortableMode ? "NOTHING X — Portable" : "NOTHING X");
  }

  function applyWindowMaximized() {
    document.documentElement.classList.remove("window-maximized");
  }

  function rpc(action, payload = {}) {
    if (!hasWebView2) {
      return Promise.reject(new Error("Bluetooth bridge unavailable outside NothingX.exe"));
    }
    const id = String(++reqCounter);
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        if (pending.has(id)) {
          pending.delete(id);
          reject(new Error(`Timed out waiting for host response (${action})`));
        }
      }, 15000);
      pending.set(id, {
        resolve: (val) => { clearTimeout(timer); resolve(val); },
        reject: (err) => { clearTimeout(timer); reject(err); }
      });
      try {
        window.chrome.webview.postMessage(JSON.stringify({ id, action, payload }));
      } catch (err) {
        clearTimeout(timer);
        pending.delete(id);
        reject(err);
      }
    });
  }

  function safeRpc(action, payload = {}) {
    return rpc(action, payload).catch(err => {
      showToast(err?.message || `Action failed: ${action}`);
      return null;
    });
  }

  if (hasWebView2) {
    window.chrome.webview.addEventListener("message", (ev) => {
      try {
        const msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data;
        if (!msg) return;
        if (msg.type === "response") {
          const p = pending.get(msg.id);
          if (p) {
            pending.delete(msg.id);
            msg.ok ? p.resolve(msg.data) : p.reject(new Error(msg.error || "Bridge error"));
          }
        } else if (msg.type === "state" && msg.data) {
          state = msg.data;
          renderAll();
        } else if (msg.type === "windowState" && msg.data) {
          if (typeof msg.data.isPortable === "boolean") isPortableMode = msg.data.isPortable;
          if (typeof msg.data.isDeveloper === "boolean") isDeveloperMode = msg.data.isDeveloper;
          if (typeof msg.data.appVersion === "string" && msg.data.appVersion) appVersion = msg.data.appVersion;
          applyWindowMaximized(!!msg.data.isMaximized);
          applyDeveloperMode();
          renderVariantBadge();
        } else if (msg.type === "log" && msg.data) {
          if (!isDeveloperMode) return;
          logs.push(msg.data);
          if (logs.length > 300) logs.shift();
          renderLogs();
        }
      } catch (err) {
        console.error("WebView2 message error:", err);
      }
    });
  }

  let toastTimer = null;
  function showToast(msg) {
    const el = document.getElementById("toast");
    const text = String(msg || "");
    el.textContent = text;
    el.classList.add("show");
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.remove("show"), text.length > 55 ? 4600 : 2600);
  }

  function applyTheme(theme) {
    document.documentElement.setAttribute("data-theme", theme === "light" ? "light" : "dark");
    const chk = document.getElementById("setThemeLight");
    if (chk) chk.checked = theme === "light";
  }

  function getDeviceVisual(profile) {
    if (!profile) {
      return `<div class="hero-waiting-dot"><span></span><span></span><span></span></div>`;
    }
    const ff = profile.formFactor || "InEarTws";
    const isCmf = profile.brand === "Cmf";
    let key = "nothing_ear";
    if (ff === "OverEar") key = "headphone";
    else if (ff === "Neckband") key = "neckband";
    else if (ff === "OpenEar") key = "open_ear";
    else if (isCmf) key = "cmf_buds";
    const alt = escapeHtml(profile.displayName || "Nothing Audio Device");
    return `<img class="device-render render-dark" src="img/${key}.webp" alt="${alt}" loading="eager" decoding="async" />`
      + `<img class="device-render render-light" src="img/${key}_light.webp" alt="" aria-hidden="true" loading="eager" decoding="async" />`;
  }

  function renderBattery() {
    const grid = document.getElementById("batteryGrid");
    const connected = !!state.isConnected;
    const bat = connected ? (state.battery || {}) : {};
    const emptyUnit = { level: 0, connected: false, isCharging: false };
    const units = connected && bat.stereo && bat.stereo.connected
      ? [{ label: "Headphones", unit: bat.stereo }]
      : [
          { label: "Left", unit: connected && bat.left ? bat.left : emptyUnit },
          { label: "Case", unit: connected && bat.case ? bat.case : emptyUnit },
          { label: "Right", unit: connected && bat.right ? bat.right : emptyUnit },
        ];

    const circ = 2 * Math.PI * 30;
    grid.innerHTML = units.map(({ label, unit }) => {
      const pct = unit.connected ? Math.max(0, Math.min(100, unit.level)) : 0;
      const offset = circ - (pct / 100) * circ;
      const cls = !unit.connected ? "" : pct <= 20 ? "low" : pct <= 45 ? "mid" : "";
      const txt = unit.connected ? `${pct}%${unit.isCharging ? "+" : ""}` : "--";
      return `<div class="bat-item">
        <div class="bat-ring-wrap">
          <svg class="bat-ring-svg" viewBox="0 0 72 72">
            <circle class="bat-track" cx="36" cy="36" r="30"></circle>
            <circle class="bat-progress ${cls}" cx="36" cy="36" r="30" style="stroke-dasharray:${circ.toFixed(1)};stroke-dashoffset:${offset.toFixed(1)}"></circle>
          </svg>
          <span class="bat-value">${txt}</span>
        </div>
        <span class="bat-name">${label}${unit.isCharging ? " ⚡" : ""}</span>
      </div>`;
    }).join("");

    document.getElementById("batUpdated").textContent = connected ? "LIVE" : "OFFLINE";

    const hint = document.getElementById("singleBudHint");
    if (connected && bat.singleBudInCaseHint) {
      hint.textContent = bat.singleBudInCaseHint;
      hint.classList.remove("hidden");
    } else {
      hint.classList.add("hidden");
    }
  }

  const PRESET_CURVES = {
    "balanced": [0, 0, 0],
    "voice": [-1.5, 2.5, 0.5],
    "more treble": [-0.5, 0.5, 3.5],
    "more bass": [3.5, 0, -0.5],
    "dirac opteo": [1.5, 0.5, 2.0],
    "rock": [3.0, -0.5, 2.5],
    "electronic": [3.5, -1.0, 3.0],
    "pop": [1.5, 2.0, 1.5],
    "enhance vocals": [-1.5, 3.5, 1.0],
    "classical": [1.0, 0.5, 2.5],
  };

  function getActivePreset() {
    const presets = state.profile?.presets || [];
    return presets.find(pr => pr.index === state.eqPresetIndex) || null;
  }

  function getCustomPresetOption() {
    const presets = state.profile?.presets || [];
    return presets.find(pr => String(pr.name || "").toLowerCase() === "custom") || null;
  }

  function getDisplayedEqBands() {
    const preset = getActivePreset();
    const key = String(preset?.name || "").toLowerCase();
    const isCustom = !preset || key === "custom";
    if (isCustom) {
      return {
        bass: Number(state.customBass || 0),
        mid: Number(state.customMid || 0),
        treble: Number(state.customTreble || 0),
        isCustom: true,
        presetName: preset?.name || "Custom",
      };
    }
    const curve = PRESET_CURVES[key] || [0, 0, 0];
    return {
      bass: curve[0],
      mid: curve[1],
      treble: curve[2],
      isCustom: false,
      presetName: preset.name,
    };
  }

  function syncPresetPillActive() {
    document.querySelectorAll("#eqPresetRow [data-preset]").forEach(btn => {
      btn.classList.toggle("active", Number(btn.dataset.preset) === state.eqPresetIndex);
    });
  }

  let switchedToCustomFromPreset = false;
  function promoteToCustomEqIfNeeded() {
    const displayed = getDisplayedEqBands();
    if (displayed.isCustom) return { ok: true, promoted: false };
    const customOpt = getCustomPresetOption();
    if (!customOpt) {
      showToast("This model does not support Custom EQ");
      return { ok: false, promoted: false };
    }
    state.customBass = displayed.bass;
    state.customMid = displayed.mid;
    state.customTreble = displayed.treble;
    state.eqPresetIndex = customOpt.index;
    switchedToCustomFromPreset = true;
    syncPresetPillActive();
    return { ok: true, promoted: true, customIndex: customOpt.index };
  }

  async function commitCustomEq(promoted) {
    if (promoted || switchedToCustomFromPreset) {
      switchedToCustomFromPreset = false;
      const customOpt = getCustomPresetOption();
      if (customOpt) {
        const okPreset = await controlRpc("setEqPreset", { index: customOpt.index });
        if (okPreset === false) {
          showToast("Earbuds did not acknowledge Custom EQ switch");
        }
      }
    }
    const okEq = await controlRpc("setCustomEq", {
      bass: state.customBass,
      mid: state.customMid,
      treble: state.customTreble,
    });
    if (okEq === false) {
      showToast("Earbuds did not acknowledge Custom EQ change");
    }
  }

  let draggingNodeIdx = -1;
  let lastEqLayoutKey = "";
  function renderEqSvg() {
    const svg = document.getElementById("eqSvg");
    const w = 560, h = 150, padX = 40, padY = 18;
    const innerW = w - padX * 2, innerH = h - padY * 2;
    const useAdv = state.advancedEqEnabled && state.profile?.features?.advancedEq && state.advancedEqBands?.length > 0;
    const displayed = getDisplayedEqBands();
    const maxDb = useAdv ? 12 : 6;
    const points = useAdv
      ? state.advancedEqBands.map((b, i) => ({
          idx: i,
          label: b.frequencyHz >= 1000 ? `${(b.frequencyHz / 1000).toFixed(b.frequencyHz % 1000 === 0 ? 0 : 1)}k` : `${Math.round(b.frequencyHz)}`,
          db: b.gainDb
        }))
      : [
          { idx: 0, label: "BASS", db: displayed.bass },
          { idx: 1, label: "MID", db: displayed.mid },
          { idx: 2, label: "TREBLE", db: displayed.treble },
        ];

    const coords = points.map((pt, i) => {
      const x = padX + (innerW * (points.length === 1 ? 0.5 : i / (points.length - 1)));
      const y = padY + innerH * (1 - (pt.db + maxDb) / (maxDb * 2));
      return { ...pt, x, y };
    });

    let pathD = `M ${coords[0].x} ${coords[0].y}`;
    for (let i = 0; i < coords.length - 1; i++) {
      const p0 = coords[i], p1 = coords[i + 1];
      const cx = (p0.x + p1.x) / 2;
      pathD += ` C ${cx} ${p0.y}, ${cx} ${p1.y}, ${p1.x} ${p1.y}`;
    }
    const fillD = `${pathD} L ${coords[coords.length - 1].x} ${h - padY} L ${coords[0].x} ${h - padY} Z`;

    const layoutKey = `${useAdv ? "adv" : "std"}:${points.length}`;
    if (lastEqLayoutKey !== layoutKey || !svg.querySelector(".eq-curve-path")) {
      lastEqLayoutKey = layoutKey;
      let grid = "";
      for (let g = -maxDb; g <= maxDb; g += maxDb / 2) {
        const gy = padY + innerH * (1 - (g + maxDb) / (maxDb * 2));
        grid += `<line x1="${padX}" y1="${gy}" x2="${w - padX}" y2="${gy}" stroke="var(--border)" stroke-width="${g === 0 ? 1.5 : 1}" stroke-dasharray="${g === 0 ? "none" : "3 5"}"/>`;
        grid += `<text x="${padX - 10}" y="${gy + 4}" text-anchor="end" fill="var(--text-subtle)" font-family="Cascadia Mono, Consolas, monospace" font-size="10">${g > 0 ? "+" : ""}${g}</text>`;
      }
      const nodes = coords.map(c => `
        <g class="eq-node" data-idx="${c.idx}" style="cursor:ns-resize">
          <circle class="eq-node-halo" cx="${c.x}" cy="${c.y}" r="14" fill="var(--accent-soft)"></circle>
          <circle class="eq-node-dot" cx="${c.x}" cy="${c.y}" r="6.5" fill="var(--accent)" stroke="var(--surface)" stroke-width="2"></circle>
          <text x="${c.x}" y="${h - 4}" text-anchor="middle" fill="var(--text-muted)" font-family="Cascadia Mono, Consolas, monospace" font-size="10">${c.label}</text>
        </g>`).join("");

      svg.innerHTML = `${grid}
        <path class="eq-fill-path" d="${fillD}" fill="var(--accent-soft)"></path>
        <path class="eq-curve-path" d="${pathD}" fill="none" stroke="var(--accent)" stroke-width="2.5"></path>
        ${nodes}`;
    } else {
      svg.classList.toggle("eq-animate", draggingNodeIdx < 0);
      svg.querySelector(".eq-fill-path").setAttribute("d", fillD);
      svg.querySelector(".eq-curve-path").setAttribute("d", pathD);
      svg.querySelectorAll(".eq-node").forEach((g, i) => {
        const c = coords[i];
        if (!c) return;
        const halo = g.querySelector(".eq-node-halo");
        const dot = g.querySelector(".eq-node-dot");
        const txt = g.querySelector("text");
        if (halo) { halo.setAttribute("cx", c.x); halo.setAttribute("cy", c.y); }
        if (dot) { dot.setAttribute("cx", c.x); dot.setAttribute("cy", c.y); }
        if (txt) { txt.textContent = c.label; }
      });
    }

    const eqModeChip = document.getElementById("eqModeChip");
    if (eqModeChip) {
      if (!state.isConnected || useAdv) {
        eqModeChip.classList.add("hidden");
      } else {
        eqModeChip.classList.remove("hidden");
        eqModeChip.className = displayed.isCustom ? "chip ok" : "chip";
        eqModeChip.textContent = displayed.isCustom ? "CUSTOM" : "PRESET PREVIEW";
        eqModeChip.title = displayed.isCustom
          ? "Custom 3-band EQ stored on the earbuds"
          : "Visual curve preview for this preset (firmware reports preset index only). Drag a node or slider to switch to Custom.";
      }
    }

    document.getElementById("bassValLabel").textContent = `${displayed.bass >= 0 ? "+" : ""}${Number(displayed.bass).toFixed(1)} dB`;
    document.getElementById("midValLabel").textContent = `${displayed.mid >= 0 ? "+" : ""}${Number(displayed.mid).toFixed(1)} dB`;
    document.getElementById("trebleValLabel").textContent = `${displayed.treble >= 0 ? "+" : ""}${Number(displayed.treble).toFixed(1)} dB`;
    document.getElementById("sliderBass").value = displayed.bass;
    document.getElementById("sliderMid").value = displayed.mid;
    document.getElementById("sliderTreble").value = displayed.treble;
    document.getElementById("customEqSliders").classList.toggle("hidden", useAdv);
  }

  function setupEqPointerDrag() {
    const svg = document.getElementById("eqSvg");
    const updateFromY = (clientY, commit) => {
      if (draggingNodeIdx < 0) return;
      const rect = svg.getBoundingClientRect();
      const padY = 18, innerH = 150 - 36;
      const svgY = ((clientY - rect.top) / rect.height) * 150;
      const useAdv = state.advancedEqEnabled && state.profile?.features?.advancedEq && state.advancedEqBands?.length > 0;
      const maxDb = useAdv ? 12 : 6;
      const norm = 1 - Math.max(0, Math.min(1, (svgY - padY) / innerH));
      const db = Math.round(((norm * maxDb * 2) - maxDb) * 2) / 2;

      if (useAdv) {
        state.advancedEqBands[draggingNodeIdx].gainDb = db;
        renderEqSvg();
        if (commit) controlRpc("setAdvancedEqBands", { bands: state.advancedEqBands });
      } else {
        const promo = promoteToCustomEqIfNeeded();
        if (!promo.ok) return;
        if (draggingNodeIdx === 0) state.customBass = db;
        if (draggingNodeIdx === 1) state.customMid = db;
        if (draggingNodeIdx === 2) state.customTreble = db;
        renderEqSvg();
        if (commit) commitCustomEq(promo.promoted);
      }
    };

    svg.addEventListener("pointerdown", (e) => {
      if (!state.isConnected) {
        showToast("No earbuds connected — click Switch to connect");
        return;
      }
      const node = e.target.closest(".eq-node");
      if (!node) return;
      const useAdv = state.advancedEqEnabled && state.profile?.features?.advancedEq && state.advancedEqBands?.length > 0;
      if (!useAdv) {
        const promo = promoteToCustomEqIfNeeded();
        if (!promo.ok) return;
      }
      draggingNodeIdx = Number(node.dataset.idx);
      svg.classList.remove("eq-animate");
      svg.setPointerCapture(e.pointerId);
      updateFromY(e.clientY, false);
    });
    svg.addEventListener("pointermove", (e) => updateFromY(e.clientY, false));
    svg.addEventListener("pointerup", (e) => {
      if (draggingNodeIdx >= 0) {
        updateFromY(e.clientY, true);
        draggingNodeIdx = -1;
        svg.classList.add("eq-animate");
      }
    });
    svg.addEventListener("pointercancel", () => {
      if (draggingNodeIdx >= 0) {
        draggingNodeIdx = -1;
        switchedToCustomFromPreset = false;
        svg.classList.add("eq-animate");
      }
    });
  }

  function renderAll() {
    const connected = !!state.isConnected;
    const p = connected ? state.profile : null;
    const f = p?.features || {};

    const statusDot = document.getElementById("topStatusDot");
    statusDot.className = "status-dot" + (connected ? " connected" : "");
    document.getElementById("topStatusText").textContent = connected ? "LIVE" : "OFFLINE";
    renderVariantBadge();
    document.getElementById("brandDot").className = "brand-dot" + (connected ? "" : " idle");

    const eyebrowText = connected
      ? `${p?.brand === "Cmf" ? "CMF BY NOTHING" : "NOTHING AUDIO"} · ${state.modelCode || p?.modelCode || "UNKNOWN"}`
      : (state.connectionStatus || "BLUETOOTH SPP · AUTO-DETECT");
    const eyebrowEl = document.getElementById("heroEyebrow");
    eyebrowEl.textContent = eyebrowText;
    eyebrowEl.title = eyebrowText;
    document.getElementById("deviceTitle").textContent = connected
      ? (p?.displayName || state.deviceName || "Nothing Audio Device")
      : "Waiting for Earbuds";
    document.getElementById("modelBadge").textContent = connected
      ? `MODEL ${state.modelCode || p?.modelCode || "UNKNOWN"}`
      : "NOT CONNECTED";
    document.getElementById("modelBadge").className = connected ? "chip ok" : "chip";
    document.getElementById("fwBadge").textContent = connected && state.firmwareVersion ? `FW v${state.firmwareVersion}` : "FW —";
    document.getElementById("verifyBadge").textContent = connected
      ? (p?.verificationStatus || "DETECTED").toUpperCase()
      : "AUTO-DETECT";
    document.getElementById("heroVisual").innerHTML = getDeviceVisual(p);
    document.getElementById("heroDot").className = "status-dot" + (connected ? " connected" : "");
    document.getElementById("heroConnectBtn").textContent = connected ? "Refresh" : "Connect";
    document.getElementById("disconnectBtn").classList.toggle("hidden", !connected);

    renderBattery();

    // Dim live controls cleanly when no earbuds are connected
    document.querySelectorAll(".device-grid > .card").forEach((card, idx) => {
      if (idx >= 2) card.classList.toggle("card-offline", !connected);
    });

    // ANC
    document.getElementById("ancSection").classList.toggle("hidden", connected && f.anc === false);
    document.getElementById("ancReadout").textContent = !connected
      ? "OFFLINE"
      : (f.anc === false
        ? "OPEN / NO ANC"
        : (state.ancMode === "NoiseCancellation" ? `ANC · ${String(state.ancStrength || "High").toUpperCase()}` : String(state.ancMode || "Off").toUpperCase()));
    document.getElementById("ancDot").className = "dot" + (connected && state.ancMode === "NoiseCancellation" ? " red" : "");
    document.querySelectorAll("[data-anc]").forEach(btn => {
      const m = btn.dataset.anc;
      btn.classList.remove("active", "anc-active");
      if (connected && state.ancMode === m) btn.classList.add(m === "NoiseCancellation" ? "anc-active" : "active");
    });
    document.getElementById("ancStrengthRow").classList.toggle("hidden", !connected || state.ancMode !== "NoiseCancellation");
    document.querySelectorAll("[data-strength]").forEach(btn => {
      btn.classList.toggle("active", state.ancStrength === btn.dataset.strength);
      btn.classList.toggle("hidden", btn.dataset.strength === "Adaptive" && f.adaptiveAnc === false);
    });
    document.getElementById("personalizedAncRow").classList.toggle("hidden", !f.personalizedAnc);
    document.getElementById("togglePersonalizedAnc").checked = !!state.personalizedAnc;

    // Bass & Spatial
    document.getElementById("bassSection").classList.toggle("hidden", !f.bassEnhance);
    document.getElementById("toggleBass").checked = !!state.bassEnhanceEnabled;
    const maxBass = f.threeStageBass ? 3 : 5;
    document.getElementById("bassSubLabel").textContent = f.threeStageBass ? "3-stage boost (1–3)" : "Dynamic boost (1–5)";
    const meter = document.getElementById("bassLevelMeter");
    meter.innerHTML = Array.from({ length: maxBass }, (_, i) => {
      const lvl = i + 1;
      const active = connected && state.bassEnhanceEnabled && state.bassEnhanceLevel >= lvl;
      return `<button class="level-dot-btn ${active ? "active" : ""}" data-bass="${lvl}">${lvl}</button>`;
    }).join("");
    meter.querySelectorAll("[data-bass]").forEach(b => b.addEventListener("click", () => controlRpc("setBassEnhance", { enabled: true, level: Number(b.dataset.bass) })));

    document.getElementById("spatialSection").classList.toggle("hidden", !f.spatialAudio);
    document.getElementById("spatialHeadTrackedBtn").classList.toggle("hidden", !f.headTracking);
    document.getElementById("spatialReadout").textContent = String(state.spatialAudioMode || "Off").toUpperCase();
    document.querySelectorAll("[data-spatial]").forEach(btn => btn.classList.toggle("active", connected && btn.dataset.spatial === state.spatialAudioMode));

    // Equalizer
    const presetRow = document.getElementById("eqPresetRow");
    presetRow.innerHTML = (p?.presets || []).map(pr =>
      `<button class="preset-pill ${state.eqPresetIndex === pr.index ? "active" : ""}" data-preset="${pr.index}">${pr.name}</button>`
    ).join("");
    presetRow.querySelectorAll("[data-preset]").forEach(btn => btn.addEventListener("click", async () => {
      switchedToCustomFromPreset = false;
      const idx = Number(btn.dataset.preset);
      const ok = await controlRpc("setEqPreset", { index: idx });
      if (ok === false) {
        showToast("Earbuds did not acknowledge EQ preset change");
      }
    }));
    document.getElementById("advEqChip").classList.toggle("hidden", !f.advancedEq);
    document.getElementById("advEqToggleWrap").classList.toggle("hidden", !f.advancedEq);
    document.getElementById("toggleAdvEq").checked = !!state.advancedEqEnabled;
    renderEqSvg();

    // Toggles
    document.getElementById("rowInEar").classList.toggle("hidden", connected && f.inEarDetection === false);
    document.getElementById("toggleInEar").checked = connected && !!state.inEarDetection;
    document.getElementById("toggleLatency").checked = connected && !!state.lowLatencyMode;
    document.getElementById("latencyChip").textContent = connected && state.lowLatencyMode ? "LOW LAT" : "STD";
    document.getElementById("rowDual").classList.toggle("hidden", !f.dualConnection);
    document.getElementById("toggleDual").checked = !!state.dualConnectionEnabled;

    // Multipoint Hosts
    const dualHosts = (connected && f.dualConnection) ? (state.dualDevices || []) : [];
    document.getElementById("dualCountChip").textContent = !connected ? "—" : (f.dualConnection ? String(dualHosts.length) : "N/A");
    document.getElementById("dualList").innerHTML = dualHosts.map(d => {
      const macDisplay = String(d.macAddress || "").replace(/-/g, ":");
      const selfChip = d.isCurrentHost ? '<span class="chip ok" style="padding:1px 6px;font-size:8.5px;">THIS PC</span>' : "";
      const btnLabel = d.isConnected ? (d.isCurrentHost ? "Active" : "Disconnect") : "Connect";
      const btnClass = d.isConnected ? "btn sm primary" : "btn sm";
      return `
      <div class="dual-item">
        <div style="min-width:0;">
          <div style="font-weight:600; font-size:12px; display:flex; align-items:center; gap:5px; min-width:0;">
            <span style="white-space:nowrap; overflow:hidden; text-overflow:ellipsis;">${escapeHtml(d.name)}</span>
            ${selfChip}
          </div>
          <div class="mono muted" style="font-size:9.5px;">${escapeHtml(macDisplay)} · ${d.isConnected ? "Connected" : "Paired"}</div>
        </div>
        <button class="${btnClass}" data-dual-mac="${escapeHtml(macDisplay)}" data-dual-conn="${!d.isConnected}" ${d.isCurrentHost && d.isConnected ? 'title="This PC is the active control link"' : ""}>
          ${btnLabel}
        </button>
      </div>`;
    }).join("");
    document.querySelectorAll("[data-dual-mac]").forEach(btn => btn.addEventListener("click", async () => {
      const ok = await controlRpc("setDualConnect", { mac: btn.dataset.dualMac, connect: btn.dataset.dualConn === "true" });
      if (ok === false) showToast(isDeveloperMode ? "Earbuds did not acknowledge host switch — see Logs" : "Earbuds did not acknowledge host switch");
    }));

    const emptyHint = document.getElementById("dualEmptyHint");
    if (dualHosts.length === 0) {
      emptyHint.textContent = !connected
        ? "Connect your Nothing / CMF earbuds in Windows Bluetooth to view multipoint hosts."
        : (!f.dualConnection
          ? `${p?.displayName || "This model"} does not expose multipoint host switching over SPP.`
          : (!state.dualConnectionStatusKnown
            ? (isDeveloperMode
              ? "Reading Dual Connection status from earbuds… check Logs tab for 0x4027 / 0x4028 if empty."
              : "Reading Dual Connection status from earbuds…")
            : (state.dualConnectionEnabled
              ? "Dual Connection is enabled. No paired host entries were reported by the earbuds."
              : "Dual Connection is disabled. Enable it in Controls to manage 2 paired hosts.")));
      emptyHint.classList.remove("hidden");
    } else if (state.dualConnectionStatusKnown && !state.dualConnectionEnabled) {
      emptyHint.textContent = isDeveloperMode
        ? "Hosts reported while Dual Connect toggle reads off — check 0x4027 in Logs."
        : "Hosts reported while Dual Connect toggle reads off.";
      emptyHint.classList.remove("hidden");
    } else {
      emptyHint.classList.add("hidden");
    }

    const hasSavedMimi = !!(connected && f.personalSoundProfile && state.soundProfileId && !/^0+$/.test(state.soundProfileId));
    document.getElementById("rowMimi").classList.toggle("hidden", !hasSavedMimi);
    document.getElementById("toggleMimi").checked = !!state.personalSoundProfileEnabled;
    if (hasSavedMimi) {
      document.getElementById("mimiSub").textContent = `ID: ${state.soundProfileId.slice(0, 8)}…`;
    }

    document.getElementById("rowSuperMic").classList.toggle("hidden", !f.superMic);
    document.getElementById("toggleSuperMic").checked = !!state.superMicEnabled;
    document.getElementById("rowCaseLed").classList.toggle("hidden", !f.caseLed);
    document.getElementById("toggleCaseLed").checked = !!state.caseLedEnabled;
    document.getElementById("rowCallTrans").classList.toggle("hidden", !f.callTransparency);
    document.getElementById("toggleCallTrans").checked = !!state.callTransparencyEnabled;
    document.getElementById("rowLongPower").classList.toggle("hidden", !f.longPowerMode);
    document.getElementById("toggleLongPower").checked = !!state.longPowerModeEnabled;

    // Ring buttons
    const isSingleUnit = p?.formFactor === "OverEar" || p?.formFactor === "Neckband";
    document.getElementById("ringLeftBtn").classList.toggle("hidden", isSingleUnit);
    document.getElementById("ringRightBtn").classList.toggle("hidden", isSingleUnit);
    document.getElementById("ringHpBtn").classList.toggle("hidden", !isSingleUnit);
    document.getElementById("ringLeftBtn").classList.toggle("ringing", !!state.isRingingLeft);
    document.getElementById("ringLeftBtn").textContent = state.isRingingLeft ? "Stop L" : "Ring L";
    document.getElementById("ringRightBtn").classList.toggle("ringing", !!state.isRingingRight);
    document.getElementById("ringRightBtn").textContent = state.isRingingRight ? "Stop R" : "Ring R";
    document.getElementById("ringHpBtn").classList.toggle("ringing", !!state.isRingingHeadphone);
    document.getElementById("ringHpBtn").textContent = state.isRingingHeadphone ? "Stop" : "Ring HP";

    // Gestures
    document.getElementById("gesturesBody").innerHTML = (connected && state.gestures?.length)
      ? state.gestures.map(g =>
        `<div class="gesture-chip">
          <span class="gesture-zone">${escapeHtml(g.deviceLabel)}</span>
          <span class="gesture-main">${escapeHtml(g.gestureLabel)}</span>
          <span class="gesture-act">${escapeHtml(g.actionLabel)}</span>
        </div>`).join("")
      : `<div class="muted">${connected ? "Reading gesture mapping from earbuds…" : "Gesture & Smart Dial mapping appears here once your earbuds connect."}</div>`;
  }

  function renderLogs() {
    const box = document.getElementById("logBox");
    if (!box) return;
    box.innerHTML = logs.slice(-250).map(l => {
      const t = typeof l.timestamp === "string" && l.timestamp.includes("T") ? l.timestamp.split("T")[1].slice(0, 8) : l.timestamp;
      return `<div class="log-row"><span class="log-time">${t || ""}</span><span class="log-dir ${l.direction}">${l.direction}</span><div>${escapeHtml(l.summary)}${l.hex ? `<div class="log-hex">${l.hex}</div>` : ""}</div></div>`;
    }).join("");
    box.scrollTop = box.scrollHeight;
  }

  function renderSettings() {
    applyTheme(settings.theme);
    document.getElementById("setAutoConnect").checked = !!settings.autoConnect;
    document.getElementById("setStartMinimized").checked = !!settings.startMinimizedToTray;
    document.getElementById("setLaunchStartup").checked = !!settings.launchOnStartup;
    document.getElementById("setRememberLatency").checked = !!settings.rememberLowLatencyPerDevice;
  }

  function escapeHtml(str) {
    return String(str || "").replace(/[&<>"']/g, s => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;" }[s]));
  }

  function switchView(view) {
    if (view === "logs" && !isDeveloperMode) view = "device";
    const navTarget = view === "hub" ? "device" : view;
    document.querySelectorAll(".nav-pills [data-view]").forEach(b => b.classList.toggle("active", b.dataset.view === navTarget));
    document.querySelectorAll(".view").forEach(v => v.classList.toggle("active", v.id === `view-${view}`));
  }

  async function scanDevices() {
    const container = document.getElementById("pairedDevicesList");
    container.innerHTML = `<div class="hint-line">Scanning paired Windows Bluetooth devices…</div>`;
    let devices = [];
    try {
      devices = await rpc("discoverDevices");
    } catch (err) {
      container.innerHTML = `<div class="hint-line">Bluetooth scan failed: ${escapeHtml(err?.message || String(err))}. Ensure Bluetooth is ON in Windows Settings.</div>`;
      return;
    }
    if (!devices || !devices.length) {
      container.innerHTML = `<div class="hint-line">No paired Bluetooth devices found. Open Windows BT settings, pair and connect your earbuds, then click Scan.</div>`;
      return;
    }
    container.innerHTML = devices.map(d => `
      <div class="dual-item">
        <div style="min-width:0;">
          <div style="font-weight:600; display:flex; align-items:center; gap:5px; flex-wrap:wrap;">
            <span>${escapeHtml(d.name)}</span>
            ${d.supportsNothingSpp ? '<span class="chip ok">SPP</span>' : ''}
            ${d.isConnected ? '<span class="chip red">CONNECTED</span>' : ''}
          </div>
          <div class="mono muted" style="font-size:10.5px;">${d.macAddress} · ${d.isConnected ? "Active in Windows" : "Paired (not active)"}</div>
        </div>
        <button class="btn primary sm" data-connect-id="${escapeHtml(d.id)}" data-connect-name="${escapeHtml(d.name)}" data-connect-mac="${d.macAddress}">Connect</button>
      </div>`).join("");
    container.querySelectorAll("[data-connect-id]").forEach(btn => {
      btn.addEventListener("click", async () => {
        btn.disabled = true;
        btn.textContent = "Connecting…";
        try {
          await rpc("connect", { id: btn.dataset.connectId, name: btn.dataset.connectName, macAddress: btn.dataset.connectMac, simulated: false });
          switchView("device");
          showToast(`Connected live to ${state.deviceName}`);
        } catch (err) {
          btn.disabled = false;
          btn.textContent = "Connect";
          showToast(err?.message || (isDeveloperMode ? "Connection failed — see Logs tab" : "Connection failed"));
        }
      });
    });
  }

  async function saveSettings(patch) {
    const prev = { ...settings };
    Object.assign(settings, patch);
    if ("theme" in patch) applyTheme(settings.theme);
    renderSettings();
    const updated = await safeRpc("updateSettings", patch);
    if (updated && typeof updated === "object") {
      settings = updated;
      renderSettings();
    } else {
      settings = prev;
      if ("theme" in patch) applyTheme(settings.theme);
      renderSettings();
    }
  }

  function controlRpc(action, payload = {}) {
    if (!state.isConnected) {
      showToast("No earbuds connected — click Switch to connect");
      return Promise.resolve(null);
    }
    return safeRpc(action, payload);
  }

  function bindEvents() {
    document.querySelectorAll("[data-view]").forEach(btn => btn.addEventListener("click", () => switchView(btn.dataset.view)));
    document.getElementById("openHubBtn").addEventListener("click", () => { switchView("hub"); scanDevices(); });
    document.getElementById("backToDeviceBtn").addEventListener("click", () => switchView("device"));
    document.addEventListener("keydown", e => {
      if (e.key === "Escape" && document.getElementById("view-hub").classList.contains("active")) switchView("device");
    });
    document.getElementById("winMinBtn")?.addEventListener("click", () => postWindowAction("windowMinimize"));
    document.getElementById("winCloseBtn")?.addEventListener("click", () => postWindowAction("windowClose"));

    const topbar = document.querySelector(".topbar");
    topbar?.addEventListener("mousedown", (e) => {
      if (e.button !== 0) return;
      if (e.target.closest("button, a, input, select, .nav-pills, .win-controls, .icon-btn")) return;
      postWindowAction("windowDrag");
    });

    document.getElementById("themeToggleBtn").addEventListener("click", () => {
      const next = document.documentElement.getAttribute("data-theme") === "light" ? "dark" : "light";
      saveSettings({ theme: next });
    });
    document.getElementById("heroConnectBtn").addEventListener("click", async () => {
      if (!state.isConnected) {
        switchView("hub");
        scanDevices();
        return;
      }
      await safeRpc("refreshAll");
      showToast("Refreshed from earbuds");
    });
    document.getElementById("disconnectBtn").addEventListener("click", () => safeRpc("disconnect"));
    document.getElementById("scanDevicesBtn").addEventListener("click", scanDevices);
    document.getElementById("openBtSettingsBtn").addEventListener("click", () => safeRpc("openBluetoothSettings"));

    document.querySelectorAll("[data-anc]").forEach(btn => btn.addEventListener("click", () => controlRpc("setAnc", { mode: btn.dataset.anc, strength: state.ancStrength })));
    document.querySelectorAll("[data-strength]").forEach(btn => btn.addEventListener("click", () => controlRpc("setAnc", { mode: "NoiseCancellation", strength: btn.dataset.strength })));
    document.querySelectorAll("[data-spatial]").forEach(btn => btn.addEventListener("click", () => controlRpc("setSpatialAudio", { mode: btn.dataset.spatial })));

    document.getElementById("togglePersonalizedAnc").addEventListener("change", e => controlRpc("setPersonalizedAnc", { enabled: e.target.checked }));
    document.getElementById("toggleBass").addEventListener("change", e => controlRpc("setBassEnhance", { enabled: e.target.checked, level: state.bassEnhanceLevel || 3 }));
    document.getElementById("toggleAdvEq").addEventListener("change", e => controlRpc("setAdvancedEqEnabled", { enabled: e.target.checked }));
    document.getElementById("toggleInEar").addEventListener("change", e => controlRpc("setInEar", { enabled: e.target.checked }));
    document.getElementById("toggleLatency").addEventListener("change", e => controlRpc("setLowLatency", { enabled: e.target.checked }));
    document.getElementById("toggleDual").addEventListener("change", async e => {
      const target = e.target.checked;
      const ok = await controlRpc("setDualEnable", { enabled: target });
      if (ok === false) {
        showToast("Earbuds did not acknowledge Dual Connect change");
        renderAll();
      }
    });
    document.getElementById("toggleMimi").addEventListener("change", e => controlRpc("setPersonalSoundProfile", { enabled: e.target.checked }));
    document.getElementById("toggleSuperMic").addEventListener("change", e => controlRpc("setSuperMic", { enabled: e.target.checked }));
    document.getElementById("toggleCaseLed").addEventListener("change", e => controlRpc("setCaseLed", { enabled: e.target.checked }));
    document.getElementById("toggleCallTrans").addEventListener("change", e => controlRpc("setCallTransparency", { enabled: e.target.checked }));
    document.getElementById("toggleLongPower").addEventListener("change", e => controlRpc("setLongPower", { enabled: e.target.checked }));

    const triggerRing = async (target, start) => {
      const ok = await controlRpc("ring", { target, start });
      if (ok === false) {
        showToast(isDeveloperMode
          ? "Earbuds did not respond to Ring — take out of case & check Logs (0xF002)"
          : "Earbuds did not respond to Ring — take both earbuds out of the case and try again");
      }
    };
    document.getElementById("ringLeftBtn").addEventListener("click", () => triggerRing("left", !state.isRingingLeft));
    document.getElementById("ringRightBtn").addEventListener("click", () => triggerRing("right", !state.isRingingRight));
    document.getElementById("ringHpBtn").addEventListener("click", () => triggerRing("headphone", !state.isRingingHeadphone));

    ["sliderBass", "sliderMid", "sliderTreble"].forEach(id => {
      document.getElementById(id).addEventListener("input", () => {
        if (!state.isConnected) {
          showToast("No earbuds connected — click Switch to connect");
          renderEqSvg();
          return;
        }
        const b = Number(document.getElementById("sliderBass").value);
        const m = Number(document.getElementById("sliderMid").value);
        const t = Number(document.getElementById("sliderTreble").value);
        const promo = promoteToCustomEqIfNeeded();
        if (!promo.ok) {
          renderEqSvg();
          return;
        }
        state.customBass = b;
        state.customMid = m;
        state.customTreble = t;
        renderEqSvg();
      });
      document.getElementById(id).addEventListener("change", () => {
        if (!state.isConnected) return;
        const promo = promoteToCustomEqIfNeeded();
        if (!promo.ok) {
          renderEqSvg();
          return;
        }
        commitCustomEq(promo.promoted);
      });
    });

    document.getElementById("copyLogsBtn")?.addEventListener("click", () => {
      const text = logs.map(l => `[${l.timestamp}] ${l.direction} ${l.summary} ${l.hex || ""}`).join("\n");
      navigator.clipboard?.writeText(text);
      showToast("Diagnostics Copied");
    });
    document.getElementById("clearLogsBtn")?.addEventListener("click", async () => {
      await safeRpc("clearLogs");
      logs = [];
      renderLogs();
      showToast("Logs Cleared");
    });

    document.getElementById("setThemeLight").addEventListener("change", e => saveSettings({ theme: e.target.checked ? "light" : "dark" }));
    document.getElementById("setAutoConnect").addEventListener("change", e => saveSettings({ autoConnect: e.target.checked }));
    document.getElementById("setStartMinimized").addEventListener("change", e => saveSettings({ startMinimizedToTray: e.target.checked }));
    document.getElementById("setLaunchStartup").addEventListener("change", e => saveSettings({ launchOnStartup: e.target.checked }));
    document.getElementById("setRememberLatency").addEventListener("change", e => saveSettings({ rememberLowLatencyPerDevice: e.target.checked }));

    setupEqPointerDrag();
  }

  async function init() {
    bindEvents();
    renderSettings();
    renderAll();

    try {
      const loadedSettings = await safeRpc("getSettings");
      if (loadedSettings && typeof loadedSettings === "object") settings = loadedSettings;
    } catch { }
    try {
      const loadedState = await safeRpc("getState");
      if (loadedState && typeof loadedState === "object") state = loadedState;
    } catch { }

    renderSettings();
    renderAll();
    if (isDeveloperMode) renderLogs();
    scanDevices();
  }

  init();
})();
