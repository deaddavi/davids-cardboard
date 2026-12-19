/* David's Cardboard — PC Companion dashboard */
(() => {
  'use strict';

  const ACTIONS = [
    { id: 'MoveForward', label: 'Avanti', group: 'Movimento · stick sinistro', target: 'Stick sx ↑' },
    { id: 'MoveBack', label: 'Indietro', group: 'Movimento · stick sinistro', target: 'Stick sx ↓' },
    { id: 'MoveLeft', label: 'Sinistra', group: 'Movimento · stick sinistro', target: 'Stick sx ←' },
    { id: 'MoveRight', label: 'Destra', group: 'Movimento · stick sinistro', target: 'Stick sx →' },
    { id: 'LookUp', label: 'Guarda su', group: 'Visuale · stick destro', target: 'Stick dx ↑' },
    { id: 'LookDown', label: 'Guarda giù', group: 'Visuale · stick destro', target: 'Stick dx ↓' },
    { id: 'LookLeft', label: 'Guarda a sinistra', group: 'Visuale · stick destro', target: 'Stick dx ←' },
    { id: 'LookRight', label: 'Guarda a destra', group: 'Visuale · stick destro', target: 'Stick dx →' },
    { id: 'Jump', label: 'Salto', group: 'Azioni · pulsanti', target: 'A' },
    { id: 'Crouch', label: 'Accovacciati', group: 'Azioni · pulsanti', target: 'B' },
    { id: 'Interact', label: 'Interagisci', group: 'Azioni · pulsanti', target: 'X' },
    { id: 'Reload', label: 'Ricarica', group: 'Azioni · pulsanti', target: 'Y' },
    { id: 'Fire', label: 'Spara', group: 'Azioni · pulsanti', target: 'Grilletto dx · RT' },
    { id: 'Aim', label: 'Mira', group: 'Azioni · pulsanti', target: 'Grilletto sx · LT' },
    { id: 'Sprint', label: 'Corsa', group: 'Azioni · pulsanti', target: 'Spalla sx · LB' },
    { id: 'Pause', label: 'Pausa', group: 'Azioni · pulsanti', target: 'Start' },
  ];

  const ACTION_BY_ID = Object.fromEntries(ACTIONS.map((a) => [a.id, a]));
  const GROUP_ORDER = [...new Set(ACTIONS.map((a) => a.group))];
  const MAX_KEYS_PER_ACTION = 4;
  const LISTEN_TIMEOUT_MS = 14000;

  const KEY_LABELS = buildKeyLabels();
  const KNOWN_KEYS = new Set(Object.keys(KEY_LABELS));

  function buildKeyLabels() {
    const labels = {};
    for (let c = 65; c <= 90; c++) labels[`Key${String.fromCharCode(c)}`] = String.fromCharCode(c);
    for (let d = 0; d <= 9; d++) {
      labels[`Digit${d}`] = String(d);
      labels[`Numpad${d}`] = `Num ${d}`;
    }
    for (let f = 1; f <= 12; f++) labels[`F${f}`] = `F${f}`;
    Object.assign(labels, {
      ArrowUp: '↑', ArrowDown: '↓', ArrowLeft: '←', ArrowRight: '→',
      Space: 'Spazio', Enter: 'Invio', NumpadEnter: 'Invio num.', Escape: 'Esc', Tab: 'Tab',
      Backspace: 'Backspace', CapsLock: 'Bloc Maiusc',
      ShiftLeft: 'Shift sx', ShiftRight: 'Shift dx',
      ControlLeft: 'Ctrl sx', ControlRight: 'Ctrl dx',
      AltLeft: 'Alt sx', AltRight: 'Alt dx',
      Minus: '-', Equal: '=', BracketLeft: '[', BracketRight: ']', Backslash: '\\',
      Semicolon: ';', Quote: "'", Backquote: '`', Comma: ',', Period: '.', Slash: '/',
      Insert: 'Ins', Delete: 'Canc', Home: 'Home', End: 'Fine', PageUp: 'Pag su', PageDown: 'Pag giù',
      NumpadAdd: 'Num +', NumpadSubtract: 'Num -', NumpadMultiply: 'Num *', NumpadDivide: 'Num /', NumpadDecimal: 'Num .',
      // Mouse: pulsanti fisici e rotellina (hook WH_MOUSE_LL del server).
      MouseLeft: 'Mouse sx', MouseRight: 'Mouse dx', MouseMiddle: 'Mouse centrale',
      MouseBack: 'Mouse X1', MouseForward: 'Mouse X2',
      WheelUp: 'Rotellina ↑', WheelDown: 'Rotellina ↓', WheelLeft: 'Rotellina ←', WheelRight: 'Rotellina →',
    });
    return labels;
  }

  const state = { status: null, snapshot: null, profile: null, sbs: null };
  let socket = null;
  let reconnectTimer = null;
  let listening = null; // { action }
  let listenSeq = 0;
  let listenTimer = null;

  const $ = (id) => document.getElementById(id);
  const el = {
    connBadge: $('connBadge'), connText: $('connText'),
    pauseBtn: $('pauseBtn'), pauseBtnIcon: $('pauseBtnIcon'), pauseBtnText: $('pauseBtnText'),
    pauseBanner: $('pauseBanner'),
    chipHook: $('chipHook'), hookText: $('hookText'),
    chipMouse: $('chipMouse'), mouseText: $('mouseText'),
    chipPad: $('chipPad'), padText: $('padText'),
    chipHeadset: $('chipHeadset'), headsetText: $('headsetText'),
    chipStream: $('chipStream'), streamText: $('streamText'),
    chipProfile: $('chipProfile'), profileText: $('profileText'),
    padWarning: $('padWarning'), padBadge: $('padBadge'),
    leftStick: $('leftStick'), rightStick: $('rightStick'),
    leftDot: $('leftDot'), rightDot: $('rightDot'),
    leftCoords: $('leftCoords'), rightCoords: $('rightCoords'),
    ltBar: $('ltBar'), rtBar: $('rtBar'),
    activeActions: $('activeActions'),
    bindingsList: $('bindingsList'),
    listenBar: $('listenBar'), listenText: $('listenText'), listenCancel: $('listenCancel'),
    resetBtn: $('resetBtn'),
    sensRange: $('sensRange'), sensOut: $('sensOut'),
    invertY: $('invertY'), suppressKeys: $('suppressKeys'),
    sbsScaleRange: $('sbsScaleRange'), sbsScaleOut: $('sbsScaleOut'),
    sbsDistanceRange: $('sbsDistanceRange'), sbsDistanceOut: $('sbsDistanceOut'),
    sbsResetBtn: $('sbsResetBtn'),
    streamCodecBadge: $('streamCodecBadge'), codecJpegBtn: $('codecJpegBtn'), codecBmpBtn: $('codecBmpBtn'),
    streamLive: $('streamLive'),
    versionText: $('versionText'), toasts: $('toasts'),
  };

  const CODEC_LABELS = {
    jpeg: 'JPEG (GDI+)',
    bmp: 'BMP non compresso',
  };
  const CODEC_SHORT = { jpeg: 'JPEG', bmp: 'BMP' };

  // ---------- WebSocket ----------

  function connect() {
    clearTimeout(reconnectTimer);
    const proto = location.protocol === 'https:' ? 'wss' : 'ws';
    let ws;
    try {
      ws = new WebSocket(`${proto}://${location.host}/ws?role=monitor`);
    } catch (err) {
      scheduleReconnect();
      return;
    }
    socket = ws;

    ws.onopen = () => {
      setConnection('online', 'Server connesso · live');
    };

    ws.onmessage = (event) => {
      if (typeof event.data !== 'string') return;
      let message;
      try { message = JSON.parse(event.data); } catch (err) { return; }
      if (message.type === 'sbs') {
        const scale = Number(message.scale);
        const distance = Number(message.distance);
        if (Number.isFinite(scale) && Number.isFinite(distance)) {
          state.sbs = { scale, distance };
          renderSbs();
        }
        return;
      }
      if (message.type !== 'state') return;
      state.status = message.status;
      state.snapshot = message.snapshot;
      state.profile = message.profile;
      el.versionText.textContent = `v${message.version}`;
      renderAll();
    };

    ws.onclose = () => {
      if (socket === ws) socket = null;
      setConnection('offline', 'Server non raggiungibile · riconnessione…');
      scheduleReconnect();
    };

    ws.onerror = () => { /* onclose gestisce la riconnessione */ };
  }

  function scheduleReconnect() {
    clearTimeout(reconnectTimer);
    reconnectTimer = setTimeout(connect, 1800);
  }

  function setConnection(kind, text) {
    el.connBadge.className = `conn-badge ${kind}`;
    el.connText.textContent = text;
  }

  // ---------- Rendering ----------

  function renderAll() {
    renderStatus();
    renderGamepad();
    renderProfile();
    renderStream();
  }

  function setChip(chip, textEl, text, tone, title) {
    chip.classList.remove('good', 'bad', 'idle');
    chip.classList.add(tone);
    textEl.textContent = text;
    chip.title = title || '';
  }

  function renderStatus() {
    const s = state.status;
    if (!s) return;

    renderPauseState(s);

    setChip(el.chipHook, el.hookText,
      s.keyboardHookActive ? 'Attivo · globale' : 'Non attivo',
      s.keyboardHookActive ? 'good' : 'bad',
      s.keyboardHookError || (s.keyboardHookActive ? 'Il hook WH_KEYBOARD_LL riceve i tasti anche con il gioco in primo piano.' : 'Hook tastiera non attivo.'));

    setChip(el.chipMouse, el.mouseText,
      s.mouseHookActive ? 'Attivo · globale' : 'Non attivo',
      s.mouseHookActive ? 'good' : 'bad',
      s.mouseHookError || (s.mouseHookActive ? 'Il hook WH_MOUSE_LL riceve pulsanti e rotellina del mouse (i click bindati possono essere soppressi).' : 'Hook mouse non attivo.'));

    setChip(el.chipPad, el.padText,
      s.gamepadAvailable ? 'Xbox 360 · pronto' : 'Non disponibile',
      s.gamepadAvailable ? 'good' : 'bad',
      s.gamepadError || s.gamepadName);
    el.padBadge.textContent = s.gamepadAvailable ? 'Xbox 360 · ViGEmBus' : 'Solo diagnostica';
    el.padBadge.classList.toggle('bad', !s.gamepadAvailable);

    if (!s.gamepadAvailable) {
      el.padWarning.classList.remove('hidden');
      el.padWarning.innerHTML = `<strong>Gamepad virtuale non attivo:</strong> ${escapeHtml(s.gamepadError || 'motivo sconosciuto')} ` +
        'Il binding WASD, la dashboard e il visore funzionano comunque, ma nessun gioco riceverà il pad finché non installi ' +
        '<code>ViGEmBus</code> (oppure disattiva <code>UseVirtualGamepad</code> in <code>appsettings.json</code>).';
    } else {
      el.padWarning.classList.add('hidden');
    }

    setChip(el.chipHeadset, el.headsetText,
      s.clientConnected ? `Collegato${s.streamClientCount > 1 ? ` ×${s.streamClientCount}` : ''}` : 'In attesa',
      s.clientConnected ? 'good' : 'idle',
      'Il visore Android si collega a ws://<ip-pc>:' + (location.port || '8765') + '/ws?role=client');

    let streamText;
    let streamTone = 'idle';
    if (!s.streamingEnabled) {
      streamText = 'Disattivato';
    } else if (!s.clientConnected) {
      streamText = s.frameWidth ? `Pronto · ${s.frameWidth}×${s.frameHeight}` : 'Pronto';
    } else {
      streamText = `${s.streamFps.toFixed(1)} fps · ${s.frameWidth}×${s.frameHeight}`;
      streamTone = s.streamFps > 0 ? 'good' : 'idle';
    }
    const codec = s.streamCodec || 'jpeg';
    const codecLabel = CODEC_LABELS[codec] || codec;
    setChip(el.chipStream, el.streamText, streamText, streamTone,
      `Cattura schermo primario · ${codecLabel} · ${formatBitrate(s.streamBitrateMbps)}`);

    setChip(el.chipProfile, el.profileText, s.profileName, 'idle', 'Profilo salvato in ' + s.profileStoragePath);
  }

  function renderGamepad() {
    const snapshot = state.snapshot;
    if (!snapshot) return;
    const pad = snapshot.gamepad;
    const active = new Set(snapshot.activeActions || []);

    setStick(el.leftStick, el.leftDot, pad.leftStickX, pad.leftStickY);
    setStick(el.rightStick, el.rightDot, pad.rightStickX, pad.rightStickY);
    el.leftCoords.textContent = `${pad.leftStickX.toFixed(2)}, ${pad.leftStickY.toFixed(2)}`;
    el.rightCoords.textContent = `${pad.rightStickX.toFixed(2)}, ${pad.rightStickY.toFixed(2)}`;

    el.ltBar.style.width = `${Math.round(Math.max(0, Math.min(1, pad.leftTrigger)) * 100)}%`;
    el.rtBar.style.width = `${Math.round(Math.max(0, Math.min(1, pad.rightTrigger)) * 100)}%`;

    document.querySelectorAll('[data-btn]').forEach((button) => {
      button.classList.toggle('active', Boolean(pad[button.dataset.btn]));
    });

    const directions = {
      forward: active.has('MoveForward'),
      back: active.has('MoveBack'),
      left: active.has('MoveLeft'),
      right: active.has('MoveRight'),
    };
    document.querySelectorAll('.wasd-mini kbd').forEach((key) => {
      key.classList.toggle('on', Boolean(directions[key.dataset.dir]));
    });

    const chips = ACTIONS.filter((a) => active.has(a.id));
    if (chips.length === 0) {
      el.activeActions.innerHTML = '<span class="empty-chip">Nessuna azione</span>';
    } else {
      el.activeActions.innerHTML = chips
        .map((a) => `<span class="chip-live" title="${a.id} → ${escapeHtml(a.target)}">${escapeHtml(a.label)}</span>`)
        .join('');
    }
  }

  function setStick(well, dot, x, y) {
    well.style.setProperty('--sx', String(x || 0));
    well.style.setProperty('--sy', String(y || 0));
    well.classList.toggle('active', Math.abs(x) > 0.05 || Math.abs(y) > 0.05);
    dot.setAttribute('aria-valuetext', `${x.toFixed(2)}, ${y.toFixed(2)}`);
  }

  function renderProfile() {
    renderBindings();
    renderSettings();
  }

  function renderBindings() {
    const profile = state.profile;
    if (!profile) return;

    let html = '';
    for (const group of GROUP_ORDER) {
      html += `<div class="binding-group"><div class="binding-group-title">${escapeHtml(group)}</div>`;
      for (const action of ACTIONS.filter((a) => a.group === group)) {
        const keys = profile.bindings[action.id] || [];
        const isListening = listening && listening.action === action.id;
        const chips = keys.map((token) => {
          const label = KEY_LABELS[token] || token;
          return `<span class="key-chip" title="${escapeHtml(token)}">${escapeHtml(label)}` +
            `<button type="button" data-remove="${action.id}" data-key="${escapeHtml(token)}" aria-label="Rimuovi ${escapeHtml(label)} da ${escapeHtml(action.label)}">×</button></span>`;
        }).join('');
        const addLabel = isListening ? 'Premi tasto o mouse…' : '+ Tasto';
        html += `<div class="binding-row${isListening ? ' listening' : ''}" data-action="${action.id}">` +
          `<div class="binding-info"><strong>${escapeHtml(action.label)}</strong><span>${escapeHtml(action.target)}</span></div>` +
          `<div class="binding-keys">${chips || '<span class="no-keys">nessun input</span>'}` +
          `<button type="button" class="add-key" data-add="${action.id}">${addLabel}</button></div></div>`;
      }
      html += '</div>';
    }
    el.bindingsList.innerHTML = html;
  }

  function renderSettings() {
    const profile = state.profile;
    if (!profile) return;
    // Non disturbare l'utente mentre sta trascinando lo slider.
    if (document.activeElement !== el.sensRange) {
      const sens = Number(profile.settings.lookSensitivity);
      el.sensRange.value = String(sens);
      el.sensOut.textContent = `${sens.toFixed(1)}×`;
    }
    el.invertY.checked = Boolean(profile.settings.invertY);
    el.suppressKeys.checked = Boolean(profile.settings.suppressBoundKeys);
  }

  // ---------- Layout SBS del visore ----------

  function formatSbsDistance(pct) {
    if (pct > 0) return `+${pct}%`;
    if (pct < 0) return `−${Math.abs(pct)}%`;
    return '0%';
  }

  function renderSbs() {
    const sbs = state.sbs;
    if (!sbs) return;
    const scalePct = Math.round(sbs.scale * 100);
    const distPct = Math.round(sbs.distance * 100);
    // Non disturbare l'utente mentre sta trascinando uno dei due slider.
    if (document.activeElement !== el.sbsScaleRange) el.sbsScaleRange.value = String(scalePct);
    if (document.activeElement !== el.sbsDistanceRange) el.sbsDistanceRange.value = String(distPct);
    el.sbsScaleOut.textContent = `SBS ${scalePct}%`;
    el.sbsDistanceOut.textContent = `DIST ${formatSbsDistance(distPct)}`;
  }

  function previewSbs() {
    const scalePct = Number(el.sbsScaleRange.value);
    const distPct = Number(el.sbsDistanceRange.value);
    el.sbsScaleOut.textContent = `SBS ${scalePct}%`;
    el.sbsDistanceOut.textContent = `DIST ${formatSbsDistance(distPct)}`;
  }

  async function postSbs(patch, notify = false) {
    try {
      const res = await fetch('/api/sbs', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(patch),
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data = await res.json();
      const scale = Number(data.scale);
      const distance = Number(data.distance);
      if (!Number.isFinite(scale) || !Number.isFinite(distance)) throw new Error('risposta non valida');
      state.sbs = { scale, distance };
      renderSbs();
      if (notify) {
        toast(`Layout SBS ripristinato: SBS ${Math.round(scale * 100)}% · DIST ${formatSbsDistance(Math.round(distance * 100))}`, 'info');
      }
      return true;
    } catch (err) {
      toast('Impossibile aggiornare il layout SBS: ' + err.message, 'error');
      return false;
    }
  }

  // Frecce della tastiera: Su/Giù regolano la grandezza, Sinistra/Destra la distanza (5% a
  // pressione), solo mentre la pagina web ha il focus e l'editor non è in ascolto di un tasto.
  const SBS_KEY_STEP = 0.05;
  let sbsQueue = Promise.resolve();

  function isEditableTarget(target) {
    if (!(target instanceof Element)) return false;
    if (target.isContentEditable) return true;
    const tag = target.tagName;
    if (tag === 'TEXTAREA' || tag === 'SELECT') return true;
    if (tag === 'INPUT') {
      const type = (target.getAttribute('type') || 'text').toLowerCase();
      return !['range', 'checkbox', 'radio', 'button', 'submit', 'reset'].includes(type);
    }
    return false;
  }

  function clampSbsScale(value) {
    return Math.min(2, Math.max(0.5, Math.round(value * 100) / 100));
  }

  function clampSbsDistance(value) {
    const snapped = Math.round(value * 100) / 100;
    return Math.min(0.25, Math.max(-0.25, snapped === 0 ? 0 : snapped));
  }

  function adjustSbs(kind, delta) {
    // In coda: pressioni ravvicinate si sommano sempre sull'ultimo valore confermato dal server.
    sbsQueue = sbsQueue.then(async () => {
      const current = state.sbs;
      if (!current || !Number.isFinite(current.scale) || !Number.isFinite(current.distance)) return;
      if (kind === 'scale') {
        const value = clampSbsScale(current.scale + delta);
        if (value !== current.scale) await postSbs({ scale: value });
      } else {
        const value = clampSbsDistance(current.distance + delta);
        if (value !== current.distance) await postSbs({ distance: value });
      }
    });
    return sbsQueue;
  }

  function onSbsKeyDown(event) {
    if (listening) return; // l'editor sta assegnando un tasto a un binding
    if (event.ctrlKey || event.altKey || event.metaKey) return;
    if (isEditableTarget(event.target)) return;
    let kind;
    let delta;
    switch (event.key) {
      case 'ArrowUp': kind = 'scale'; delta = SBS_KEY_STEP; break;
      case 'ArrowDown': kind = 'scale'; delta = -SBS_KEY_STEP; break;
      case 'ArrowLeft': kind = 'distance'; delta = -SBS_KEY_STEP; break;
      case 'ArrowRight': kind = 'distance'; delta = SBS_KEY_STEP; break;
      default: return;
    }
    // Evita che le frecce facciano scorrere la pagina o muovano lo slider che ha il focus.
    event.preventDefault();
    event.stopPropagation();
    adjustSbs(kind, delta);
  }

  // ---------- Compressione streaming ----------

  function formatBitrate(mbps) {
    if (!Number.isFinite(mbps) || mbps <= 0) return '0 Mbps';
    return mbps >= 100 ? `${Math.round(mbps)} Mbps` : `${mbps.toFixed(1)} Mbps`;
  }

  function formatFrameSize(bytes) {
    if (!Number.isFinite(bytes) || bytes <= 0) return '—';
    if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
    return `${Math.round(bytes / 1024)} KB`;
  }

  function renderStream() {
    const s = state.status;
    if (!s) return;
    const codec = s.streamCodec || 'jpeg';
    const buttons = [el.codecJpegBtn, el.codecBmpBtn];
    for (const btn of buttons) {
      const active = btn.dataset.codec === codec;
      btn.classList.toggle('active', active);
      btn.setAttribute('aria-checked', active ? 'true' : 'false');
    }
    el.streamCodecBadge.textContent = CODEC_SHORT[codec] || codec.toUpperCase();
    if (!s.streamingEnabled) {
      el.streamLive.textContent = 'Streaming disattivato dalla configurazione del server.';
      return;
    }
    const parts = [];
    parts.push(`Codec attivo: <strong>${escapeHtml(CODEC_LABELS[codec] || codec)}</strong>`);
    if (s.clientConnected) {
      parts.push(`${Number(s.streamFps || 0).toFixed(1)} fps`);
      parts.push(`frame ${formatFrameSize(s.frameBytes)}`);
      parts.push(`~${formatBitrate(s.streamBitrateMbps)}`);
    } else {
      parts.push('nessun visore collegato');
    }
    if (s.processPriority) parts.push(`priorità server ${escapeHtml(s.processPriority)}`);
    el.streamLive.innerHTML = parts.join(' · ');
  }

  async function selectCodec(codec) {
    if (!CODEC_LABELS[codec]) return;
    if (state.status && state.status.streamCodec === codec) return;
    try {
      const res = await fetch('/api/stream', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ codec }),
      });
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
      if (state.status) state.status.streamCodec = data.codec || codec;
      renderStream();
      renderStatus();
      toast(`Compressione streaming: ${CODEC_LABELS[data.codec || codec] || codec}.`, 'ok');
    } catch (err) {
      toast('Impossibile cambiare il codec di streaming: ' + err.message, 'error');
      renderStream();
    }
  }

  // ---------- Pausa del test dei binding ----------

  function renderPauseState(s) {
    const paused = Boolean(s.paused);
    el.pauseBtn.classList.toggle('paused', paused);
    el.pauseBtn.setAttribute('aria-pressed', paused ? 'true' : 'false');
    el.pauseBtn.title = paused
      ? 'Riprende il test dei binding (scorciatoia globale Ctrl+Alt+P)'
      : 'Mette in pausa il test dei binding: i tasti tornano al PC (scorciatoia globale Ctrl+Alt+P)';
    el.pauseBtnIcon.textContent = paused ? '▶' : '⏸';
    el.pauseBtnText.textContent = paused ? 'Riprendi input' : 'Pausa test binding';

    if (paused) {
      // Se la pausa arriva dal server (es. Ctrl+Alt+P), l'editor esce subito dalla modalità ascolto.
      if (listening) stopListen(false);
      if (el.pauseBanner.dataset.shown !== '1') {
        el.pauseBanner.dataset.shown = '1';
        el.pauseBanner.innerHTML =
          '<strong>Test dei binding in pausa:</strong> tasti e pulsanti del mouse arrivano direttamente al PC, il gamepad virtuale è neutro ' +
          'e l\'head tracking (stick destro) e il mouse look sono sospesi. Premi <button class="btn tiny" id="pauseResumeBtn" type="button">▶ Riprendi input</button> ' +
          'oppure <code>Ctrl+Alt+P</code> per riprendere.';
      }
      el.pauseBanner.classList.remove('hidden');
    } else {
      el.pauseBanner.classList.add('hidden');
      el.pauseBanner.dataset.shown = '0';
    }
  }

  async function setPaused(paused, quiet = false) {
    try {
      const res = await fetch('/api/pause', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ paused: Boolean(paused) }),
      });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      const data = await res.json();
      if (state.status) {
        state.status.paused = Boolean(data.paused);
        renderPauseState(state.status);
      }
      if (data.paused) {
        cancelListen(false);
        if (!quiet) toast('Test dei binding in pausa: il PC è di nuovo utilizzabile normalmente.', 'info');
      } else if (!quiet) {
        toast('Test dei binding ripreso.', 'info');
      }
      return true;
    } catch (err) {
      toast('Impossibile cambiare la pausa del test binding: ' + err.message, 'error');
      return false;
    }
  }

  // ---------- Listen mode ----------

  async function startListen(actionId) {
    if (!ACTION_BY_ID[actionId]) return;
    // Se il test è in pausa, chiedere di modificare un binding equivale a volerlo riprendere:
    // lo riattiviamo subito così la modalità ascolto può partire.
    if (state.status && state.status.paused) {
      const resumed = await setPaused(false, true);
      if (!resumed || (state.status && state.status.paused)) return;
      toast('Test dei binding ripreso per la modifica.', 'info');
    }
    if (listening && listening.action === actionId) {
      cancelListen(true);
      return;
    }
    if (listening) {
      await stopListen();
    }

    listening = { action: actionId };
    listenSeq++;
    el.listenBar.classList.remove('hidden');
    el.listenText.textContent = `In ascolto per «${ACTION_BY_ID[actionId].label}»: premi un tasto fisico o un pulsante del mouse (rotellina inclusa)…`;
    renderBindings();

    try {
      await fetch('/api/capture', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ active: true }),
      });
    } catch (err) {
      // Se il server non risponde, il PUT successivo segnalerà l'errore.
    }

    clearTimeout(listenTimer);
    listenTimer = setTimeout(() => {
      if (listening && listening.action === actionId) {
        cancelListen(false);
        toast('Tempo scaduto: binding annullato.', 'info');
      }
    }, LISTEN_TIMEOUT_MS);
  }

  async function stopListen(notifyServer = true) {
    if (!listening) return;
    listenSeq++;
    listening = null;
    clearTimeout(listenTimer);
    el.listenBar.classList.add('hidden');
    renderBindings();
    if (notifyServer) {
      try {
        await fetch('/api/capture', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ active: false }),
        });
      } catch (err) { /* ignorato */ }
    }
  }

  function cancelListen(showToast) {
    const wasListening = Boolean(listening);
    stopListen(true);
    if (wasListening && showToast) toast('Binding annullato.', 'info');
  }

  function resolveKeyCode(event) {
    const code = event.code || '';
    if (KNOWN_KEYS.has(code)) return code;

    // Fallback per browser/automazione che non valorizzano KeyboardEvent.code.
    const key = event.key || '';
    if (KNOWN_KEYS.has(key)) return key;
    if (key.length === 1) {
      const upper = key.toUpperCase();
      if (upper >= 'A' && upper <= 'Z') return `Key${upper}`;
      if (upper >= '0' && upper <= '9') return `Digit${upper}`;
    }
    const aliases = {
      ' ': 'Space', Esc: 'Escape', Del: 'Delete',
      Left: 'ArrowLeft', Right: 'ArrowRight', Up: 'ArrowUp', Down: 'ArrowDown',
    };
    return aliases[key] || null;
  }

  async function onCaptureKeyDown(event) {
    if (!listening) return;
    event.preventDefault();
    event.stopPropagation();

    // Ctrl+Alt+P è la scorciatoia di pausa: ferma l'ascolto e mette in pausa il test dei binding.
    if (event.ctrlKey && event.altKey && resolveKeyCode(event) === 'KeyP') {
      cancelListen(false);
      setPaused(true);
      return;
    }

    if (event.repeat) return;

    const actionId = listening.action;
    const rawCode = event.code || event.key || '?';
    const code = resolveKeyCode(event);
    if (!code) {
      toast(`Tasto non supportato dal catalogo (${rawCode}). Prova con un altro tasto.`, 'error');
      return;
    }

    // Uscita immediata dalla modalità ascolto, poi salvataggio.
    await finishCapture(actionId, code);
  }

  async function finishCapture(actionId, token) {
    listenSeq++;
    listening = null;
    clearTimeout(listenTimer);
    el.listenBar.classList.add('hidden');
    renderBindings();

    const ok = await assignBinding(actionId, token);
    try {
      await fetch('/api/capture', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ active: false }),
      });
    } catch (err) { /* ignorato */ }
    if (!ok) renderBindings();
  }

  // ---------- Listen mode: mouse ----------

  const MOUSE_BUTTON_TOKENS = {
    0: 'MouseLeft',
    1: 'MouseMiddle',
    2: 'MouseRight',
    3: 'MouseBack',
    4: 'MouseForward',
  };
  // Dopo aver catturato un click inghiottiamo gli eventi residui (mouseup/click/contextmenu/auxclick)
  // per evitare menu contestuali o la navigazione indietro/avanti del browser (pulsanti X1/X2).
  // Il rilascio del pulsante catturato viene sempre inghiottito; subito dopo restano coperti
  // per 150 ms click/auxclick/contextmenu, senza bloccare i click successivi dell'utente.
  const CAPTURE_FALLBACK_MS = 2000;
  const CAPTURE_SETTLE_MS = 150;
  let capturedButton = null;
  let swallowUntil = 0;

  function mouseTarget(event) {
    return event.target instanceof Element ? event.target : null;
  }

  function isDashboardControl(event) {
    const target = mouseTarget(event);
    return Boolean(target && target.closest('#listenCancel, #pauseBtn, #pauseResumeBtn'));
  }

  function onCaptureMouseDown(event) {
    if (!listening) return;
    const target = mouseTarget(event);
    if (target && target.closest('#listenCancel')) return; // lascia cliccare «Annulla»
    if (target && (target.closest('#pauseBtn') || target.closest('#pauseResumeBtn'))) {
      // Lascia arrivare il click al pulsante di pausa, ma annulla prima l'ascolto.
      cancelListen(false);
      return;
    }

    event.preventDefault();
    event.stopPropagation();

    const token = MOUSE_BUTTON_TOKENS[event.button];
    if (!token) {
      toast(`Pulsante del mouse non supportato (${event.button}). Prova con un altro pulsante.`, 'error');
      return;
    }

    capturedButton = event.button;
    swallowUntil = performance.now() + CAPTURE_FALLBACK_MS;
    const actionId = listening.action;
    finishCapture(actionId, token);
  }

  function onCaptureWheel(event) {
    if (!listening) return;
    event.preventDefault();
    event.stopPropagation();

    const dx = event.deltaX || 0;
    const dy = event.deltaY || 0;
    let token = null;
    if (dy !== 0 && Math.abs(dy) >= Math.abs(dx)) {
      token = dy < 0 ? 'WheelUp' : 'WheelDown';
    } else if (dx !== 0) {
      token = dx > 0 ? 'WheelRight' : 'WheelLeft';
    }
    if (!token) return;

    const actionId = listening.action;
    finishCapture(actionId, token);
  }

  function onMouseAfterCapture(event) {
    if (isDashboardControl(event)) return;
    const now = performance.now();
    if (event.type === 'mouseup' && capturedButton !== null) {
      capturedButton = null;
      swallowUntil = now + CAPTURE_SETTLE_MS;
      event.preventDefault();
      event.stopPropagation();
      return;
    }
    if (!listening && now > swallowUntil) return;
    event.preventDefault();
    event.stopPropagation();
  }

  // ---------- Profile mutations ----------

  async function putProfile(candidate, successMessage) {
    try {
      const res = await fetch('/api/profile', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(candidate),
      });
      let data = {};
      try { data = await res.json(); } catch (err) { /* corpo non JSON */ }
      if (!res.ok) {
        toast(data.error || `Salvataggio non riuscito (HTTP ${res.status}).`, 'error');
        return false;
      }
      state.profile = data;
      renderProfile();
      if (successMessage) toast(successMessage, 'ok');
      return true;
    } catch (err) {
      toast('Server non raggiungibile: modifica non salvata.', 'error');
      return false;
    }
  }

  async function assignBinding(actionId, token) {
    if (!state.profile) return false;
    const action = ACTION_BY_ID[actionId];
    const profile = structuredClone(state.profile);
    profile.bindings[actionId] = profile.bindings[actionId] || [];

    if (profile.bindings[actionId].includes(token)) {
      toast(`${KEY_LABELS[token] || token} è già assegnato a «${action.label}».`, 'info');
      return false;
    }
    if (profile.bindings[actionId].length >= MAX_KEYS_PER_ACTION) {
      toast(`«${action.label}» ha già ${MAX_KEYS_PER_ACTION} tasti: rimuovine uno prima.`, 'error');
      return false;
    }

    let movedFrom = null;
    for (const [otherId, keys] of Object.entries(profile.bindings)) {
      if (otherId === actionId) continue;
      const index = keys.indexOf(token);
      if (index >= 0) {
        keys.splice(index, 1);
        movedFrom = otherId;
      }
    }
    profile.bindings[actionId].push(token);

    const keyLabel = KEY_LABELS[token] || token;
    const message = movedFrom
      ? `${keyLabel} spostato da «${ACTION_BY_ID[movedFrom]?.label || movedFrom}» a «${action.label}».`
      : `${keyLabel} assegnato a «${action.label}».`;
    return putProfile(profile, message);
  }

  async function removeBinding(actionId, token) {
    if (!state.profile) return;
    const action = ACTION_BY_ID[actionId];
    const profile = structuredClone(state.profile);
    const keys = profile.bindings[actionId] || [];
    profile.bindings[actionId] = keys.filter((k) => k !== token);
    await putProfile(profile, `${KEY_LABELS[token] || token} rimosso da «${action.label}».`);
  }

  async function updateSettings(patch) {
    if (!state.profile) return;
    const profile = structuredClone(state.profile);
    Object.assign(profile.settings, patch);
    const ok = await putProfile(profile, 'Impostazioni salvate.');
    if (!ok) renderSettings();
  }

  async function resetProfile() {
    if (!window.confirm('Ripristinare il profilo «WASD Classico» predefinito? Le modifiche attuali andranno perse.')) return;
    cancelListen(false);
    try {
      const res = await fetch('/api/profile/reset', { method: 'POST' });
      if (!res.ok) throw new Error(`HTTP ${res.status}`);
      state.profile = await res.json();
      renderProfile();
      toast('Profilo predefinito WASD Classico ripristinato.', 'ok');
    } catch (err) {
      toast('Ripristino non riuscito: server non raggiungibile.', 'error');
    }
  }

  // ---------- Utilities ----------

  function escapeHtml(value) {
    return String(value)
      .replaceAll('&', '&amp;')
      .replaceAll('<', '&lt;')
      .replaceAll('>', '&gt;')
      .replaceAll('"', '&quot;')
      .replaceAll("'", '&#39;');
  }

  function toast(message, kind = 'info') {
    const node = document.createElement('div');
    node.className = `toast ${kind}`;
    node.textContent = message;
    el.toasts.appendChild(node);
    while (el.toasts.children.length > 4) {
      el.toasts.removeChild(el.toasts.firstElementChild);
    }
    setTimeout(() => {
      node.style.opacity = '0';
      node.style.transform = 'translateY(6px)';
      node.style.transition = 'all 180ms ease';
      setTimeout(() => node.remove(), 200);
    }, 3800);
  }

  // ---------- Event bindings ----------

  el.bindingsList.addEventListener('click', (event) => {
    const addButton = event.target.closest('[data-add]');
    if (addButton) {
      startListen(addButton.dataset.add);
      return;
    }
    const removeButton = event.target.closest('[data-remove]');
    if (removeButton) {
      const actionId = removeButton.dataset.remove;
      if (listening && listening.action === actionId) cancelListen(false);
      removeBinding(actionId, removeButton.dataset.key);
    }
  });

  el.listenCancel.addEventListener('click', () => cancelListen(true));
  el.resetBtn.addEventListener('click', resetProfile);
  el.pauseBtn.addEventListener('click', () => {
    setPaused(!(state.status && state.status.paused));
  });
  el.pauseBanner.addEventListener('click', (event) => {
    if (event.target.closest('#pauseResumeBtn')) setPaused(false);
  });

  el.sensRange.addEventListener('input', () => {
    el.sensOut.textContent = `${Number(el.sensRange.value).toFixed(1)}×`;
  });
  el.sensRange.addEventListener('change', () => updateSettings({ lookSensitivity: Number(el.sensRange.value) }));
  el.invertY.addEventListener('change', () => updateSettings({ invertY: el.invertY.checked }));
  el.suppressKeys.addEventListener('change', () => updateSettings({ suppressBoundKeys: el.suppressKeys.checked }));
  el.sbsScaleRange.addEventListener('input', previewSbs);
  el.sbsScaleRange.addEventListener('change', () => postSbs({ scale: Number(el.sbsScaleRange.value) / 100 }));
  el.sbsDistanceRange.addEventListener('input', previewSbs);
  el.sbsDistanceRange.addEventListener('change', () => postSbs({ distance: Number(el.sbsDistanceRange.value) / 100 }));
  el.sbsResetBtn.addEventListener('click', () => postSbs({ scale: 1, distance: 0 }, true));
  el.codecJpegBtn.addEventListener('click', () => selectCodec('jpeg'));
  el.codecBmpBtn.addEventListener('click', () => selectCodec('bmp'));

  window.addEventListener('keydown', onSbsKeyDown);
  window.addEventListener('keydown', onCaptureKeyDown, true);
  window.addEventListener('keyup', (event) => {
    if (!listening) return;
    event.preventDefault();
    event.stopPropagation();
  }, true);

  window.addEventListener('mousedown', onCaptureMouseDown, true);
  window.addEventListener('wheel', onCaptureWheel, { capture: true, passive: false });
  for (const type of ['click', 'auxclick', 'contextmenu', 'mouseup', 'dblclick']) {
    window.addEventListener(type, onMouseAfterCapture, true);
  }

  // Se l'utente cambia scheda mentre è in ascolto, annulliamo per non lasciare la cattura sospesa.
  document.addEventListener('visibilitychange', () => {
    if (document.hidden && listening) cancelListen(false);
  });

  window.addEventListener('beforeunload', () => {
    if (listening) {
      try {
        navigator.sendBeacon('/api/capture', new Blob([JSON.stringify({ active: false })], { type: 'application/json' }));
      } catch (err) { /* ignorato */ }
    }
  });

  // Stato live (fps, frame, banda, priorità) aggiornato ogni secondo anche senza input.
  let statusRefreshing = false;
  async function refreshStatus() {
    if (statusRefreshing || document.hidden) return;
    statusRefreshing = true;
    try {
      const res = await fetch('/api/status');
      if (res.ok) {
        const status = await res.json();
        state.status = status;
        renderStatus();
        renderStream();
      }
    } catch (err) {
      // Il WebSocket gestisce la riconnessione; il prossimo secondo riprova.
    } finally {
      statusRefreshing = false;
    }
  }
  setInterval(refreshStatus, 1000);

  connect();
})();
