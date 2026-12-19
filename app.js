(function () {
  'use strict';

  const P = window.QCYProtocol;
  if (!P) {
    throw new Error('QCYProtocol must be loaded before app.js');
  }

  const {
    CONSTANTS,
    PICKER_MODE,
    buildRequestDeviceOptions,
    toUint8Array,
    hexByte,
    bytesToHex,
    formatUUID,
    uuidMatchesShortCode,
    formatCharProperties,
    FrameCodec,
    Models,
    EQPresets,
    TouchControls,
    BackupStore,
    LastSentEQStore,
  } = P;

  const THEME_STORAGE_KEY = 'legacyqcy.web.theme.v1';
  const MAX_LOG_LINES = 2000;

  const TouchStage = Object.freeze({
    IDLE: 'idle',
    WAITING_SINGLE_READ_BACK: 'waiting-single-read-back',
    RESTORING_BACKUP: 'restoring-backup',
    WAITING_RESTORE_READ_BACK: 'waiting-restore-read-back',
  });

  function sleep(ms) {
    return new Promise((resolve) => setTimeout(resolve, ms));
  }

  function formatTimestamp(date) {
    const h = String(date.getHours()).padStart(2, '0');
    const m = String(date.getMinutes()).padStart(2, '0');
    const s = String(date.getSeconds()).padStart(2, '0');
    const ms = String(date.getMilliseconds()).padStart(3, '0');
    return `${h}:${m}:${s}.${ms}`;
  }

  function arrayEquals(a, b) {
    if (!a || !b || a.length !== b.length) {
      return false;
    }
    for (let i = 0; i < a.length; i += 1) {
      if (a[i] !== b[i]) {
        return false;
      }
    }
    return true;
  }

  class LegacyQCYWebApp {
    constructor() {
      this.backupStore = new BackupStore(window.localStorage);
      this.lastSentEQStore = new LastSentEQStore(window.localStorage);

      this.isSupported = false;
      this.supportReason = '';

      this.device = null;
      this.server = null;
      this.isGATTReady = false;
      this.isConnecting = false;
      this.userInitiatedDisconnect = false;
      this.connectSessionToken = 0;

      this.chars = {
        command: null,
        notify: null,
        version: null,
        battery: null,
        eq: null,
        keyFunc: null,
      };

      this.gattQueue = Promise.resolve();
      this.handledReadBuffers = new WeakSet();
      this.batteryReadInFlight = 0;
      this.notifyReadInFlight = 0;

      this.batteryStatus = null;
      this.firmwareVersion = null;
      this.ancState = null;
      this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
      this.pendingANCEchoedState = null;
      this.ancConfirmToken = 0;
      this.ancWatchdogTimer = null;
      this.ancStatusText = '--';

      this.lastSentEQKey = this.lastSentEQStore.load();
      this.isEQWriteInProgress = false;
      this.eqStatusText = this._buildEQStatusText();

      this.touchControlMap = null;
      this.lastTouchTableHex = null;
      this.touchStage = TouchStage.IDLE;
      this.isTouchWriteInProgress = false;
      this.touchOperationToken = 0;
      this.touchReadBackTimer = null;
      this.pendingTouchSlot = 0;
      this.pendingTouchAction = 0;
      this.touchStatusText = '--';

      this.connectionStatusText = 'Disconnected';
      this.logLines = [];

      this._boundOnDisconnected = this._onDisconnected.bind(this);
      this._boundOnBatteryNotify = (event) => this._onCharacteristicChanged('battery', event);
      this._boundOnControlNotify = (event) => this._onCharacteristicChanged('notify', event);

      this.dom = {};
    }

    init() {
      this._cacheDom();
      this._initTheme();
      this._checkBrowserSupport();
      this._renderEQButtons();
      this._renderTouchRows();
      this._bindEvents();

      this.appendLog('LegacyQCY Web initialized (standalone Web Bluetooth client)');
      if (this.backupStore.hasCompleteBackup) {
        this.appendLog(
          `Existing initial backup loaded from localStorage (000B=${this.backupStore.savedEQData.length}B, 000D=${this.backupStore.savedTouchData.length}B)`
        );
      }
      if (!this.isSupported) {
        this.appendLog(`Web Bluetooth unavailable: ${this.supportReason}`);
      }
      this._renderAll();
    }

    _cacheDom() {
      const ids = [
        'compat-banner',
        'compat-message',
        'theme-toggle-btn',
        'connect-btn',
        'disconnect-btn',
        'refresh-btn',
        'picker-mode',
        'connect-hint',
        'connection-badge',
        'device-name',
        'connection-status',
        'battery-left',
        'battery-right',
        'battery-case',
        'battery-left-bar',
        'battery-right-bar',
        'battery-case-bar',
        'fw-left',
        'fw-right',
        'backup-badge',
        'backup-summary',
        'download-backup-json-btn',
        'download-backup-txt-btn',
        'anc-status',
        'anc-buttons',
        'eq-status',
        'eq-guard-hint',
        'eq-presets-grid',
        'touch-status',
        'touch-guard-hint',
        'touch-rows',
        'touch-raw-hex',
        'restore-backup-btn',
        'log-details',
        'log-count-badge',
        'copy-log-btn',
        'clear-log-btn',
        'log-output',
      ];
      for (const id of ids) {
        this.dom[id] = document.getElementById(id);
      }
    }

    _initTheme() {
      let saved = 'auto';
      try {
        saved = window.localStorage.getItem(THEME_STORAGE_KEY) || 'auto';
      } catch (_) {
        saved = 'auto';
      }
      if (saved !== 'light' && saved !== 'dark' && saved !== 'auto') {
        saved = 'auto';
      }
      this.themeMode = saved;
      this._applyTheme();
    }

    _applyTheme() {
      const rootEl = document.documentElement;
      if (this.themeMode === 'auto') {
        rootEl.removeAttribute('data-theme');
      } else {
        rootEl.setAttribute('data-theme', this.themeMode);
      }
      if (this.dom['theme-toggle-btn']) {
        const labelMap = {
          auto: 'Theme: Auto',
          light: 'Theme: Light',
          dark: 'Theme: Dark',
        };
        this.dom['theme-toggle-btn'].textContent = labelMap[this.themeMode];
      }
    }

    _cycleTheme() {
      const order = ['auto', 'light', 'dark'];
      const next = order[(order.indexOf(this.themeMode) + 1) % order.length];
      this.themeMode = next;
      try {
        window.localStorage.setItem(THEME_STORAGE_KEY, next);
      } catch (_) {
        // Ignore storage errors.
      }
      this._applyTheme();
    }

    _checkBrowserSupport() {
      const hasBluetooth = typeof navigator !== 'undefined' && 'bluetooth' in navigator;
      const isSecure = typeof window !== 'undefined' && window.isSecureContext === true;

      if (!isSecure) {
        this.isSupported = false;
        this.supportReason =
          'Web Bluetooth requires a secure HTTPS context (or http://localhost for local testing).';
      } else if (!hasBluetooth) {
        this.isSupported = false;
        this.supportReason =
          'This browser does not support navigator.bluetooth. Use Chrome, Edge, Brave, or Opera over HTTPS on desktop/Android, or Bluefy on iOS (Firefox and Safari do not support Web Bluetooth).';
      } else {
        this.isSupported = true;
        this.supportReason = '';
      }

      if (this.dom['compat-banner'] && this.dom['compat-message']) {
        this.dom['compat-banner'].hidden = this.isSupported;
        this.dom['compat-message'].textContent = this.supportReason;
      }
    }

    _bindEvents() {
      this.dom['theme-toggle-btn'].addEventListener('click', () => this._cycleTheme());
      this.dom['connect-btn'].addEventListener('click', () => this.connect());
      this.dom['disconnect-btn'].addEventListener('click', () => this.disconnect());
      this.dom['refresh-btn'].addEventListener('click', () => this.refreshAllState());
      this.dom['download-backup-json-btn'].addEventListener('click', () =>
        this._downloadBackup('json')
      );
      this.dom['download-backup-txt-btn'].addEventListener('click', () =>
        this._downloadBackup('txt')
      );
      this.dom['restore-backup-btn'].addEventListener('click', () => this.restoreTouchBackup());

      this.dom['anc-buttons'].addEventListener('click', (event) => {
        const btn = event.target.closest('button[data-anc-mode]');
        if (!btn) return;
        this.setANCMode(btn.getAttribute('data-anc-mode'));
      });

      this.dom['eq-presets-grid'].addEventListener('click', (event) => {
        const btn = event.target.closest('button[data-eq-key]');
        if (!btn) return;
        this.sendEQPreset(btn.getAttribute('data-eq-key'));
      });

      this.dom['touch-rows'].addEventListener('change', (event) => {
        const select = event.target.closest('select[data-touch-slot]');
        if (!select) return;
        const slot = parseInt(select.getAttribute('data-touch-slot'), 10);
        const action = parseInt(select.value, 10);
        this.setTouchSlot(slot, action);
      });

      this.dom['copy-log-btn'].addEventListener('click', (event) => {
        event.preventDefault();
        this._copyLog();
      });
      this.dom['clear-log-btn'].addEventListener('click', (event) => {
        event.preventDefault();
        this.clearLog();
      });
    }

    _renderEQButtons() {
      const container = this.dom['eq-presets-grid'];
      container.innerHTML = '';
      for (const preset of EQPresets.LIST) {
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'preset-btn';
        btn.setAttribute('data-eq-key', preset.key);

        const title = document.createElement('span');
        title.className = 'preset-name';
        title.textContent = preset.name;

        const meta = document.createElement('span');
        meta.className = 'preset-meta';
        meta.textContent = `0x${hexByte(preset.id)}`;

        btn.appendChild(title);
        btn.appendChild(meta);
        container.appendChild(btn);
      }
    }

    _renderTouchRows() {
      const container = this.dom['touch-rows'];
      container.innerHTML = '';
      for (const entry of TouchControls.WRITABLE_SLOTS) {
        const row = document.createElement('div');
        row.className = 'touch-row';

        const labelWrap = document.createElement('div');
        labelWrap.className = 'touch-label-wrap';

        const label = document.createElement('label');
        label.className = 'touch-slot-name';
        label.setAttribute('for', `touch-select-${entry.slot}`);
        label.textContent = entry.name;

        const sub = document.createElement('span');
        sub.className = 'touch-slot-code';
        sub.textContent = `Slot 0x${hexByte(entry.slot)} (${entry.shortLabel})`;

        labelWrap.appendChild(label);
        labelWrap.appendChild(sub);

        const select = document.createElement('select');
        select.id = `touch-select-${entry.slot}`;
        select.className = 'touch-select';
        select.setAttribute('data-touch-slot', String(entry.slot));

        const placeholder = document.createElement('option');
        placeholder.value = '';
        placeholder.textContent = '--';
        placeholder.disabled = true;
        placeholder.selected = true;
        select.appendChild(placeholder);

        for (const act of TouchControls.PICKER_ACTIONS) {
          const opt = document.createElement('option');
          opt.value = String(act.action);
          opt.textContent = `${act.name} (0x${hexByte(act.action)})`;
          select.appendChild(opt);
        }

        row.appendChild(labelWrap);
        row.appendChild(select);
        container.appendChild(row);
      }
    }

    appendLog(message) {
      const line = `[${formatTimestamp(new Date())}] ${message}`;
      this.logLines.push(line);
      if (this.logLines.length > MAX_LOG_LINES) {
        this.logLines.splice(0, this.logLines.length - MAX_LOG_LINES);
      }

      if (this.dom['log-output']) {
        const el = this.dom['log-output'];
        const nearBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 36;
        el.textContent = this.logLines.join('\n');
        if (nearBottom) {
          el.scrollTop = el.scrollHeight;
        }
      }
      if (this.dom['log-count-badge']) {
        this.dom['log-count-badge'].textContent = String(this.logLines.length);
      }
    }

    clearLog() {
      this.logLines = [];
      this.appendLog('Log cleared');
    }

    async _copyLog() {
      const text = this.logLines.join('\n');
      try {
        if (navigator.clipboard && navigator.clipboard.writeText) {
          await navigator.clipboard.writeText(text);
        } else {
          const ta = document.createElement('textarea');
          ta.value = text;
          ta.style.position = 'fixed';
          ta.style.opacity = '0';
          document.body.appendChild(ta);
          ta.select();
          document.execCommand('copy');
          document.body.removeChild(ta);
        }
        const btn = this.dom['copy-log-btn'];
        const orig = btn.textContent;
        btn.textContent = 'Copied';
        setTimeout(() => {
          btn.textContent = orig;
        }, 1200);
      } catch (err) {
        this.appendLog(`Copy log failed: ${err.message || err}`);
      }
    }

    _enqueueGatt(task) {
      const run = this.gattQueue.then(() => task());
      this.gattQueue = run.catch(() => {});
      return run;
    }

    _buildEQStatusText() {
      if (this.lastSentEQKey && EQPresets.getPreset(this.lastSentEQKey)) {
        return `${EQPresets.displayNameForPreset(this.lastSentEQKey)} (last sent)`;
      }
      return this.backupStore.hasCompleteBackup ? 'Ready (backup saved)' : 'Waiting for backup';
    }

    _clearWatchdogs() {
      if (this.ancWatchdogTimer !== null) {
        clearTimeout(this.ancWatchdogTimer);
        this.ancWatchdogTimer = null;
      }
      if (this.touchReadBackTimer !== null) {
        clearTimeout(this.touchReadBackTimer);
        this.touchReadBackTimer = null;
      }
    }

    _clearSessionState() {
      this._clearWatchdogs();
      this.isGATTReady = false;
      this.chars = {
        command: null,
        notify: null,
        version: null,
        battery: null,
        eq: null,
        keyFunc: null,
      };
      this.gattQueue = Promise.resolve();
      this.batteryReadInFlight = 0;
      this.notifyReadInFlight = 0;

      this.batteryStatus = null;
      this.firmwareVersion = null;
      this.ancState = null;
      this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
      this.pendingANCEchoedState = null;
      this.ancConfirmToken += 1;
      this.ancStatusText = '--';

      this.isEQWriteInProgress = false;
      this.eqStatusText = this._buildEQStatusText();

      this.touchControlMap = null;
      this.lastTouchTableHex = null;
      this.touchStage = TouchStage.IDLE;
      this.isTouchWriteInProgress = false;
      this.touchOperationToken += 1;
      this.touchStatusText = '--';
    }

    _detachDeviceListeners() {
      if (this.chars.battery) {
        try {
          this.chars.battery.removeEventListener('characteristicvaluechanged', this._boundOnBatteryNotify);
        } catch (_) {}
      }
      if (this.chars.notify) {
        try {
          this.chars.notify.removeEventListener('characteristicvaluechanged', this._boundOnControlNotify);
        } catch (_) {}
      }
      if (this.device) {
        try {
          this.device.removeEventListener('gattserverdisconnected', this._boundOnDisconnected);
        } catch (_) {}
      }
    }

    _clearConnectHint() {
      const el = this.dom['connect-hint'];
      if (!el) return;
      el.hidden = true;
      el.textContent = '';
    }

    _showConnectHint(heading, bullets) {
      const el = this.dom['connect-hint'];
      if (!el) return;
      el.textContent = '';
      const strong = document.createElement('strong');
      strong.textContent = heading;
      el.appendChild(strong);
      if (Array.isArray(bullets) && bullets.length > 0) {
        const ul = document.createElement('ul');
        for (const text of bullets) {
          const li = document.createElement('li');
          li.textContent = text;
          ul.appendChild(li);
        }
        el.appendChild(ul);
      }
      el.hidden = false;
    }

    _describePickerMode(mode) {
      if (mode === PICKER_MODE.NAME_PREFIX) {
        return 'namePrefix="QCY", optionalServices=[A001, 7033, A002]';
      }
      if (mode === PICKER_MODE.ALL_DEVICES) {
        return 'acceptAllDevices=true, optionalServices=[A001, 7033, A002]';
      }
      return 'manufacturerData=[0x521C, 0x522C] or service=[A001], optionalServices=[A001, 7033, A002]';
    }

    async connect() {
      if (!this.isSupported || this.isConnecting) {
        return;
      }

      const pickerMode = (this.dom['picker-mode'] && this.dom['picker-mode'].value) || PICKER_MODE.QCY_BLE;
      const requestOptions = buildRequestDeviceOptions(pickerMode);

      this.appendLog(`Opening BLE device picker (${this._describePickerMode(pickerMode)})`);

      let selectedDevice;
      try {
        selectedDevice = await navigator.bluetooth.requestDevice(requestOptions);
      } catch (err) {
        if (err && err.name === 'NotFoundError') {
          this.appendLog('Device picker cancelled by user');
          return;
        }
        const errMsg = err && err.message ? err.message : String(err);
        this.appendLog(`Device picker error: ${errMsg}`);
        if (pickerMode === PICKER_MODE.QCY_BLE && err && err.name === 'TypeError') {
          if (this.dom['picker-mode']) {
            this.dom['picker-mode'].value = PICKER_MODE.NAME_PREFIX;
          }
          this.connectionStatusText = 'Filter unsupported — fallback selected';
          this._showConnectHint('Browser does not support manufacturerData filter:', [
            'Switched Device picker filter to Name starts with "QCY" automatically.',
            'Click "Connect QCY Earbuds" again to retry with the fallback filter.',
          ]);
          this._renderAll();
          return;
        }
        this.connectionStatusText = 'Picker failed';
        this._renderAll();
        return;
      }

      this._clearConnectHint();

      if (this.device && this.device !== selectedDevice && this.device.gatt && this.device.gatt.connected) {
        this.userInitiatedDisconnect = true;
        this._detachDeviceListeners();
        try {
          this.device.gatt.disconnect();
        } catch (_) {}
      }

      this._detachDeviceListeners();
      this.device = selectedDevice;
      this.device.addEventListener('gattserverdisconnected', this._boundOnDisconnected);

      this.userInitiatedDisconnect = false;
      this.isConnecting = true;
      this.connectSessionToken += 1;
      const sessionToken = this.connectSessionToken;
      this._clearSessionState();
      this._renderAll();

      let maxAttempts = CONSTANTS.CONNECT_MAX_RETRIES + 1;
      for (let attempt = 0; attempt < maxAttempts; attempt += 1) {
        if (this.userInitiatedDisconnect || this.connectSessionToken !== sessionToken) {
          this.isConnecting = false;
          this.connectionStatusText = 'Disconnected';
          this._renderAll();
          return;
        }

        this.connectionStatusText =
          attempt === 0
            ? 'Connecting...'
            : `Retrying (${attempt}/${Math.max(1, maxAttempts - 1)})...`;
        this._renderAll();

        this.appendLog(
          `Connecting to "${this.device.name || '<Unnamed>'}" (id=${this.device.id}, attempt ${attempt + 1}/${maxAttempts})...`
        );

        let missingA001WithNoServices = false;
        let missingA001 = false;

        try {
          this.server = await this.device.gatt.connect();
          if (this.userInitiatedDisconnect || this.connectSessionToken !== sessionToken) {
            return;
          }

          this.connectionStatusText = 'Discovering A001...';
          this._renderAll();

          const service = await this.server.getPrimaryService(CONSTANTS.SERVICE_PRIMARY);
          this.appendLog(`Found Service A001 (${formatUUID(service.uuid)}). Discovering characteristics...`);

          const characteristics = await service.getCharacteristics();
          this.appendLog(`Service A001 -> ${characteristics.length} characteristic(s):`);

          this.chars = {
            command: null,
            notify: null,
            version: null,
            battery: null,
            eq: null,
            keyFunc: null,
          };

          for (const ch of characteristics) {
            this.appendLog(
              `  Char ${formatUUID(ch.uuid)} | props: ${formatCharProperties(ch.properties)}`
            );
            if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_COMMAND)) {
              this.chars.command = ch;
            } else if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_NOTIFY)) {
              this.chars.notify = ch;
            } else if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_VERSION)) {
              this.chars.version = ch;
            } else if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_BATTERY)) {
              this.chars.battery = ch;
            } else if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_EQ)) {
              this.chars.eq = ch;
            } else if (uuidMatchesShortCode(ch.uuid, CONSTANTS.CHAR_KEY_FUNC)) {
              this.chars.keyFunc = ch;
            }
          }

          this._clearConnectHint();
          this.isConnecting = false;
          this.isGATTReady = true;
          this.connectionStatusText = 'Connected';
          this.ancStatusText = 'Reading active mode...';
          this.eqStatusText = this.backupStore.hasCompleteBackup
            ? this._buildEQStatusText()
            : 'Backing up 000B/000D...';
          this.touchStatusText = 'Reading 000D...';
          this._renderAll();

          await this._setupNotifications();
          await this.refreshAllState();
          return;
        } catch (err) {
          const msg = err && err.message ? err.message : String(err);
          this.appendLog(`Connect/GATT attempt ${attempt + 1} failed: ${msg}`);

          if ((err && err.name === 'NotFoundError') || /No Services/i.test(msg)) {
            missingA001 = true;
            if (this.server && this.server.connected) {
              try {
                const services = await this.server.getPrimaryServices();
                if (services.length === 0) {
                  this.appendLog('Diagnostic: Device exposes 0 accessible GATT services (likely Classic BR/EDR Paired entry).');
                  missingA001WithNoServices = true;
                } else {
                  const list = services.map((s) => formatUUID(s.uuid)).join(', ');
                  this.appendLog(`Diagnostic: Accessible GATT services on device (${services.length}): [${list}]`);
                }
              } catch (diagErr) {
                const diagMsg = diagErr && diagErr.message ? diagErr.message : String(diagErr);
                this.appendLog(`Diagnostic: getPrimaryServices() returned: ${diagMsg}`);
                if (/No Services/i.test(diagMsg)) {
                  missingA001WithNoServices = true;
                }
              }
            }
            if (missingA001WithNoServices && maxAttempts > 2) {
              maxAttempts = 2;
            }
          }

          if (this.device && this.device.gatt && this.device.gatt.connected) {
            try {
              this.device.gatt.disconnect();
            } catch (_) {}
          }

          if (attempt < maxAttempts - 1 && !this.userInitiatedDisconnect) {
            const delayMs = CONSTANTS.CONNECT_RETRY_DELAYS_MS[attempt] || 2000;
            this.appendLog(
              `Scheduling retry ${attempt + 1}/${maxAttempts - 1} in ${(delayMs / 1000).toFixed(1)}s`
            );
            await sleep(delayMs);
          } else {
            this.isConnecting = false;
            this.isGATTReady = false;
            this.connectionStatusText = missingA001
              ? 'Service A001 Not Found'
              : 'Connection Failed';
            this.appendLog(
              missingA001WithNoServices
                ? 'Stopped retrying: selected device exposes 0 GATT services.'
                : `Exhausted ${Math.max(1, maxAttempts - 1)} retry attempt(s)`
            );
            if (missingA001) {
              this._showConnectHint('Selected device does not expose GATT service 0xA001:', [
                'On Linux/BlueZ, a "- Paired" entry already connected for Classic audio (A2DP/HFP) often returns 0 BLE GATT services in Chrome/Brave.',
                'Disconnect QCY MeloBuds Pro from Linux Bluetooth audio (or temporarily remove/unpair in Bluetooth settings / bluetoothctl), keep earbuds out of the case, and click Connect again so BlueZ opens a fresh BLE GATT link.',
                'Ensure no phone or QCY mobile app is actively holding the BLE connection.',
                'You can verify what BlueZ exposes to the browser at chrome://bluetooth-internals/#devices (or brave://bluetooth-internals/#devices), or test from Chrome/Brave on Android, macOS, or Windows.',
              ]);
            }
            this._renderAll();
            return;
          }
        }
      }
    }

    async _setupNotifications() {
      if (this.chars.battery && this.chars.battery.properties.notify) {
        await this._enqueueGatt(async () => {
          this.chars.battery.removeEventListener('characteristicvaluechanged', this._boundOnBatteryNotify);
          this.chars.battery.addEventListener('characteristicvaluechanged', this._boundOnBatteryNotify);
          this.appendLog('Subscribing to notifications on A001/0008 (Battery)');
          await this.chars.battery.startNotifications();
          this.appendLog('Notify state for A001/0008: ON');
        }).catch((err) => {
          this.appendLog(`Notify subscription failed for A001/0008: ${err.message || err}`);
        });
      }

      if (this.chars.notify && this.chars.notify.properties.notify) {
        await this._enqueueGatt(async () => {
          this.chars.notify.removeEventListener('characteristicvaluechanged', this._boundOnControlNotify);
          this.chars.notify.addEventListener('characteristicvaluechanged', this._boundOnControlNotify);
          this.appendLog('Subscribing to notifications on A001/1002 (Notify)');
          await this.chars.notify.startNotifications();
          this.appendLog('Notify state for A001/1002: ON');
        }).catch((err) => {
          this.appendLog(`Notify subscription failed for A001/1002: ${err.message || err}`);
        });
      }
    }

    disconnect() {
      if (!this.device) {
        return;
      }
      this.userInitiatedDisconnect = true;
      this.connectSessionToken += 1;
      this.isConnecting = false;
      this.connectionStatusText = 'Disconnected';

      this.appendLog(`Disconnecting from "${this.device.name || '<Unnamed>'}"...`);
      if (this.device.gatt && this.device.gatt.connected) {
        try {
          this.device.gatt.disconnect();
        } catch (_) {}
      }
      this._clearSessionState();
      this._renderAll();
    }

    _onDisconnected() {
      const name = this.device ? this.device.name || '<Unnamed>' : '<Unknown>';
      this._clearSessionState();
      if (!this.isConnecting) {
        this.connectionStatusText = 'Disconnected';
      }
      this.appendLog(
        this.userInitiatedDisconnect
          ? `Disconnected cleanly from "${name}"`
          : `Disconnected from "${name}"`
      );
      this._renderAll();
    }

    _isConnectedReady() {
      return Boolean(this.device && this.device.gatt && this.device.gatt.connected && this.isGATTReady);
    }

    async refreshAllState() {
      if (!this._isConnectedReady()) {
        this.appendLog('Cannot refresh state: A001 is not ready');
        return;
      }

      this.appendLog('Reading 0008 (battery), 0007 (firmware), 1002 (state), 000B (EQ), 000D (touch)...');

      await this._readCharacteristic('battery', this.chars.battery, 'A001/0008 (Battery)');
      await this._readCharacteristic('version', this.chars.version, 'A001/0007 (Version)');
      await this._readCharacteristic('notify', this.chars.notify, 'A001/1002 (Notify/State)');
      await this._readCharacteristic('eq', this.chars.eq, 'A001/000B (EQ)');
      await this._readCharacteristic('keyFunc', this.chars.keyFunc, 'A001/000D (Touch)');
    }

    async _readCharacteristic(kind, char, label) {
      if (!char) {
        this.appendLog(`  [WARN] Characteristic ${label} not found`);
        return;
      }
      if (!char.properties.read) {
        this.appendLog(`  [WARN] Characteristic ${label} not readable`);
        return;
      }

      try {
        await this._enqueueGatt(async () => {
          if (!this._isConnectedReady()) return;
          if (kind === 'battery') this.batteryReadInFlight += 1;
          if (kind === 'notify') this.notifyReadInFlight += 1;

          let dv;
          try {
            dv = await char.readValue();
          } finally {
            if (kind === 'battery' && this.batteryReadInFlight > 0) this.batteryReadInFlight -= 1;
            if (kind === 'notify' && this.notifyReadInFlight > 0) this.notifyReadInFlight -= 1;
          }

          if (!dv) return;
          if (dv.buffer && this.handledReadBuffers.has(dv.buffer)) {
            return;
          }
          if (dv.buffer) {
            this.handledReadBuffers.add(dv.buffer);
          }
          this._dispatchValue(kind, dv, true);
        });
      } catch (err) {
        this.appendLog(`Read error on ${label}: ${err && err.message ? err.message : err}`);
        if (kind === 'keyFunc' && this.isTouchWriteInProgress) {
          this.touchOperationToken += 1;
          this.isTouchWriteInProgress = false;
          this.touchStage = TouchStage.IDLE;
          this.touchStatusText = 'Read-back error';
          this._renderAll();
        }
      }
    }

    _onCharacteristicChanged(kind, event) {
      const dv = event && event.target ? event.target.value : null;
      if (!dv) return;

      let isReadReply = false;
      if (kind === 'battery' && this.batteryReadInFlight > 0) {
        isReadReply = true;
      } else if (kind === 'notify' && this.notifyReadInFlight > 0) {
        isReadReply = true;
      }

      if (dv.buffer) {
        this.handledReadBuffers.add(dv.buffer);
      }
      this._dispatchValue(kind, dv, isReadReply);
    }

    _dispatchValue(kind, dataView, isReadReply) {
      const bytes = toUint8Array(dataView);
      if (kind === 'battery') {
        const status = Models.parseBatteryStatus(bytes);
        this.batteryStatus = status;
        this.appendLog(`Battery [A001/0008 ${isReadReply ? 'read' : 'notify'}] ${status.logSummary}`);
        this._renderAll();
      } else if (kind === 'version') {
        const version = Models.parseFirmwareVersion(bytes);
        this.firmwareVersion = version;
        this.appendLog(`Firmware [A001/0007] ${version.logSummary}`);
        this._renderAll();
      } else if (kind === 'notify') {
        this._handleNotifyValue(bytes, isReadReply);
      } else if (kind === 'eq') {
        this._handleEQValue(bytes);
      } else if (kind === 'keyFunc') {
        this._handleTouchValue(bytes);
      }
    }

    _handleNotifyValue(bytes, isReadReply) {
      const source = isReadReply ? 'read' : 'notify';
      this.appendLog(`Reply [A001/1002 ${source}] raw=[${bytesToHex(bytes)}] (${bytes.length} bytes)`);

      const parsed = FrameCodec.parseFrame(bytes);
      if (!parsed.ok) {
        this.appendLog(`  [A001/1002 parse error] ${parsed.error}`);
        return;
      }

      for (const block of parsed.blocks) {
        this.appendLog(
          `  TLV op=0x${hexByte(block.opcode)} len=${block.params.length} data=[${bytesToHex(block.params)}]`
        );

        if (block.opcode === CONSTANTS.OPCODE_ANC_SETTING && block.params.length >= 3) {
          const decoded = Models.parseANCState(block.params[0], block.params[1], block.params[2]);
          if (isReadReply || this.pendingANCMode === Models.ANC_MODE.UNKNOWN) {
            this.ancState = decoded;
            this.ancStatusText = decoded.sceneDescription;
            this.appendLog(`  Active ANC [0x17]: ${decoded.sceneDescription} [${decoded.tripletHex}]`);
          } else {
            this.pendingANCEchoedState = decoded;
            this.ancStatusText = `Echoed ${decoded.sceneDescription}, waiting confirm...`;
            this.appendLog(
              `  ANC echo [0x17]: ${decoded.sceneDescription} [${decoded.tripletHex}] (waiting for 0x28)`
            );
          }
        } else if (block.opcode === CONSTANTS.OPCODE_ANC_RESULT && block.params.length >= 1) {
          const applied = block.params[0];
          this.appendLog(
            `  ANC result [0x28]: 0x${hexByte(applied)} (${applied === 0x01 ? 'APPLIED' : 'NOT APPLIED'})`
          );

          this.ancConfirmToken += 1;
          if (this.ancWatchdogTimer !== null) {
            clearTimeout(this.ancWatchdogTimer);
            this.ancWatchdogTimer = null;
          }

          if (applied === 0x01) {
            const confirmed =
              this.pendingANCEchoedState ||
              (this.pendingANCMode !== Models.ANC_MODE.UNKNOWN
                ? Models.defaultStateForTopLevelMode(this.pendingANCMode)
                : null);
            if (confirmed) {
              this.ancState = confirmed;
            }
            this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
            this.pendingANCEchoedState = null;
            this.ancStatusText = this.ancState
              ? `Applied: ${this.ancState.sceneDescription}`
              : 'Applied';
          } else {
            this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
            this.pendingANCEchoedState = null;
            this.ancStatusText = `Rejected (0x${hexByte(applied)})`;
          }
        }
      }

      this._renderAll();
    }

    _handleEQValue(bytes) {
      const meta = this.device
        ? { id: this.device.id, name: this.device.name || '<Unnamed>' }
        : null;
      const newlySaved = this.backupStore.saveInitialEQDataIfNeeded(bytes, meta);
      if (newlySaved) {
        this.appendLog(
          `Backup SAVED initial A001/000B (${bytes.length} bytes) to localStorage`
        );
      }
      this.appendLog(`EQ [A001/000B read] raw=[${bytesToHex(bytes)}] (${bytes.length} bytes)`);
      if (this.backupStore.hasCompleteBackup) {
        this.eqStatusText = this._buildEQStatusText();
      }
      this._renderAll();
    }

    _handleTouchValue(bytes) {
      const map = TouchControls.parseTouchControlMap(bytes);
      this.touchControlMap = map;
      this.lastTouchTableHex = bytesToHex(bytes);

      const meta = this.device
        ? { id: this.device.id, name: this.device.name || '<Unnamed>' }
        : null;
      const newlySaved = this.backupStore.saveInitialTouchDataIfNeeded(bytes, meta);
      if (newlySaved) {
        this.appendLog(
          `Backup SAVED initial A001/000D (${bytes.length} bytes) to localStorage`
        );
      }

      if (this.backupStore.hasCompleteBackup) {
        this.eqStatusText = this._buildEQStatusText();
      }

      if (this.touchReadBackTimer !== null) {
        clearTimeout(this.touchReadBackTimer);
        this.touchReadBackTimer = null;
      }

      if (this.touchStage === TouchStage.WAITING_SINGLE_READ_BACK) {
        this.touchOperationToken += 1;
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;

        this.appendLog(
          `Touch [A001/000D read-back after write] raw=[${this.lastTouchTableHex}] (${bytes.length} bytes)`
        );
        this.appendLog(`  Decoded: ${map.decodedLogSummary}`);

        const verified =
          map.hasActionForSlot(this.pendingTouchSlot) &&
          map.actionByteForSlot(this.pendingTouchSlot) === this.pendingTouchAction;
        const slotName = TouchControls.displayNameForSlot(this.pendingTouchSlot);
        const actionName = TouchControls.displayNameForActionByte(this.pendingTouchAction);
        this.touchStatusText = verified
          ? `Verified: ${slotName} -> ${actionName}`
          : 'Read-back mismatch (check log)';
      } else if (this.touchStage === TouchStage.WAITING_RESTORE_READ_BACK) {
        this.touchOperationToken += 1;
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;

        this.appendLog(
          `Touch [A001/000D read-back after restore] raw=[${this.lastTouchTableHex}] (${bytes.length} bytes)`
        );
        this.appendLog(`  Decoded: ${map.decodedLogSummary}`);

        const backupMap = TouchControls.parseTouchControlMap(this.backupStore.savedTouchData);
        let slotsMatch = true;
        for (const entry of TouchControls.WRITABLE_SLOTS) {
          if (
            !backupMap.hasActionForSlot(entry.slot) ||
            !map.hasActionForSlot(entry.slot) ||
            backupMap.actionByteForSlot(entry.slot) !== map.actionByteForSlot(entry.slot)
          ) {
            slotsMatch = false;
            break;
          }
        }
        const full20Match = arrayEquals(bytes, this.backupStore.savedTouchData);
        this.appendLog(
          `  Restore verify: slots01-06=${slotsMatch ? 'MATCH' : 'DIFF'} full20B=${full20Match ? 'MATCH' : 'DIFF'}`
        );
        this.touchStatusText = slotsMatch
          ? 'Backup restored & verified'
          : 'Restore differs (check log)';
      } else {
        this.appendLog(
          `Touch [A001/000D read] raw=[${this.lastTouchTableHex}] (${bytes.length} bytes)`
        );
        this.appendLog(`  Decoded: ${map.decodedLogSummary}`);
        if (!this.isTouchWriteInProgress) {
          this.touchStatusText = 'Synced';
        }
      }

      this._renderAll();
    }

    async setANCMode(mode) {
      if (!this._isConnectedReady()) {
        this.appendLog('Cannot set ANC mode: A001 is not ready');
        return;
      }
      if (!this.chars.command) {
        this.appendLog('Cannot set ANC mode: A001/1001 (Command) not found');
        return;
      }

      const frame = Models.writeFrameForTopLevelMode(mode);
      if (!frame) return;

      const modeName = Models.displayNameForTopLevelMode(mode);
      this.pendingANCMode = mode;
      this.pendingANCEchoedState = null;
      this.ancStatusText = `Sending ${modeName}...`;

      this.ancConfirmToken += 1;
      const token = this.ancConfirmToken;
      if (this.ancWatchdogTimer !== null) {
        clearTimeout(this.ancWatchdogTimer);
      }

      this.appendLog(`Write [A001/1001] ${modeName} -> raw=[${bytesToHex(frame)}]`);
      this._renderAll();

      try {
        await this._enqueueGatt(async () => {
          if (!this._isConnectedReady()) return;
          if (this.chars.command.properties.writeWithoutResponse) {
            await this.chars.command.writeValueWithoutResponse(frame);
          } else {
            await this.chars.command.writeValueWithResponse(frame);
          }
        });
      } catch (err) {
        this.appendLog(`Write error on A001/1001: ${err && err.message ? err.message : err}`);
        this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
        this.pendingANCEchoedState = null;
        this.ancStatusText = 'Write failed';
        this._renderAll();
        return;
      }

      this.ancWatchdogTimer = setTimeout(() => {
        this.ancWatchdogTimer = null;
        if (this.ancConfirmToken !== token || !this._isConnectedReady()) {
          return;
        }
        if (this.pendingANCMode === Models.ANC_MODE.UNKNOWN) {
          return;
        }

        if (this.pendingANCEchoedState) {
          this.appendLog(
            `ANC confirm timeout (10s): echo received [${this.pendingANCEchoedState.tripletHex}], no 0x28 result; re-reading A001/1002`
          );
          this.ancStatusText = 'Echoed only (syncing state...)';
          this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
          this.pendingANCEchoedState = null;
          this._renderAll();
          this._readCharacteristic('notify', this.chars.notify, 'A001/1002 (Notify/State)');
        } else {
          this.appendLog('ANC confirm timeout (10s): no echo or 0x28 result received');
          this.ancStatusText = 'No response (timeout)';
          this.pendingANCMode = Models.ANC_MODE.UNKNOWN;
          this._renderAll();
        }
      }, CONSTANTS.ANC_CONFIRM_TIMEOUT_MS);
    }

    async sendEQPreset(presetKey) {
      if (this.isEQWriteInProgress) {
        return;
      }
      if (!this._isConnectedReady()) {
        this.appendLog('Cannot send EQ preset: A001 is not ready');
        return;
      }
      if (!this.backupStore.hasCompleteBackup) {
        this.appendLog('Refusing EQ write: initial 000B/000D backup not yet saved');
        this.eqStatusText = 'Waiting for 000B/000D backup';
        this._renderAll();
        return;
      }
      if (!this.chars.command) {
        this.appendLog('Cannot send EQ preset: A001/1001 (Command) not found');
        this.eqStatusText = 'Missing A001/1001';
        this._renderAll();
        return;
      }
      if (!this.chars.command.properties.writeWithoutResponse) {
        this.appendLog('Refusing EQ write: A001/1001 does not advertise WriteWithoutResponse');
        this.eqStatusText = 'Unsupported write type';
        this._renderAll();
        return;
      }

      const frame = EQPresets.writeFrameForPreset(presetKey);
      if (!frame || frame.length !== CONSTANTS.EQ_FRAME_LENGTH) {
        this.appendLog(
          `Refusing EQ write: frame validation failed (len=${frame ? frame.length : 0}, expected ${CONSTANTS.EQ_FRAME_LENGTH})`
        );
        this.eqStatusText = 'Invalid 0x22 frame';
        this._renderAll();
        return;
      }

      const name = EQPresets.displayNameForPreset(presetKey);
      const id = EQPresets.presetIDForPreset(presetKey);
      this.isEQWriteInProgress = true;
      this.eqStatusText = `Sending ${name}...`;
      this._renderAll();

      this.appendLog(
        `Write [A001/1001] EQ ${name} (id=0x${hexByte(id)}, 147 bytes, unsplit) -> raw=[${bytesToHex(frame)}]`
      );

      try {
        await this._enqueueGatt(async () => {
          if (!this._isConnectedReady()) {
            throw new Error('Disconnected before EQ write');
          }
          await this.chars.command.writeValueWithoutResponse(frame);
        });
        this.lastSentEQKey = presetKey;
        this.lastSentEQStore.save(presetKey);
        this.eqStatusText = this._buildEQStatusText();
      } catch (err) {
        this.appendLog(`EQ write error: ${err && err.message ? err.message : err}`);
        this.eqStatusText = 'EQ write failed';
      } finally {
        this.isEQWriteInProgress = false;
        this._renderAll();
      }
    }

    _armTouchReadBackTimeout(token, context) {
      if (this.touchReadBackTimer !== null) {
        clearTimeout(this.touchReadBackTimer);
      }
      this.touchReadBackTimer = setTimeout(() => {
        this.touchReadBackTimer = null;
        if (this.touchOperationToken !== token || !this.isTouchWriteInProgress) {
          return;
        }
        this.appendLog(`Touch [${context}] read-back timed out (3s)`);
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;
        this.touchStatusText = 'Read-back timeout (click Refresh)';
        this._renderAll();
      }, CONSTANTS.TOUCH_READ_TIMEOUT_MS);
    }

    async setTouchSlot(slot, action) {
      if (!this._isConnectedReady()) {
        this.appendLog('Cannot set touch control: A001 is not ready');
        return;
      }
      if (!this.backupStore.hasCompleteBackup) {
        this.appendLog('Refusing touch write: initial 000B/000D backup not yet saved');
        this.touchStatusText = 'Waiting for 000B/000D backup';
        this._renderAll();
        return;
      }
      if (this.isTouchWriteInProgress) {
        this.appendLog('Touch write already in progress; ignoring change');
        this._renderAll();
        return;
      }
      if (!TouchControls.isWritableSlot(slot)) {
        this.appendLog(
          `Refusing touch write: slot 0x${hexByte(slot)} is outside writable range 0x01..0x06`
        );
        this._renderAll();
        return;
      }
      if (!TouchControls.isAllowedPickerAction(action)) {
        this.appendLog(
          `Refusing touch write: action 0x${hexByte(action)} is outside allowed range 0x00..0x06`
        );
        this._renderAll();
        return;
      }
      if (
        !this.chars.keyFunc ||
        !this.chars.keyFunc.properties.writeWithoutResponse ||
        !this.chars.keyFunc.properties.read
      ) {
        this.appendLog('Refusing touch write: A001/000D missing Read/WriteWithoutResponse');
        this.touchStatusText = 'A001/000D unavailable';
        this._renderAll();
        return;
      }

      const payload = TouchControls.writePayloadForSlot(slot, action);
      if (!payload || payload.length !== 2) {
        this.appendLog('Refusing touch write: invalid 2-byte payload');
        return;
      }

      const slotName = TouchControls.displayNameForSlot(slot);
      const actionName = TouchControls.displayNameForActionByte(action);

      this.isTouchWriteInProgress = true;
      this.touchStage = TouchStage.WAITING_SINGLE_READ_BACK;
      this.pendingTouchSlot = slot;
      this.pendingTouchAction = action;
      this.touchOperationToken += 1;
      const token = this.touchOperationToken;
      this.touchStatusText = `Writing ${slotName}...`;
      this._renderAll();

      this.appendLog(
        `Write [A001/000D] ${slotName} (0x${hexByte(slot)}) -> ${actionName} (0x${hexByte(action)}) | raw=[${bytesToHex(payload)}] (2 bytes, no frame)`
      );

      try {
        await this._enqueueGatt(async () => {
          if (!this._isConnectedReady()) {
            throw new Error('Disconnected before touch write');
          }
          await this.chars.keyFunc.writeValueWithoutResponse(payload);
        });
      } catch (err) {
        this.appendLog(`Touch write error: ${err && err.message ? err.message : err}`);
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;
        this.touchStatusText = 'Touch write failed';
        this._renderAll();
        return;
      }

      await sleep(CONSTANTS.TOUCH_POST_WRITE_READ_DELAY_MS);
      if (this.touchOperationToken !== token || this.touchStage !== TouchStage.WAITING_SINGLE_READ_BACK) {
        return;
      }
      if (!this._isConnectedReady()) {
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;
        this.touchStatusText = 'Disconnected before read-back';
        this._renderAll();
        return;
      }

      this.appendLog('Touch [A001/000D] reading 20-byte table back after write...');
      this._armTouchReadBackTimeout(token, 'single write');
      await this._readCharacteristic('keyFunc', this.chars.keyFunc, 'A001/000D (Touch)');
    }

    async restoreTouchBackup() {
      if (!this._isConnectedReady()) {
        this.appendLog('Cannot restore touch backup: A001 is not ready');
        return;
      }
      if (!this.backupStore.savedTouchData) {
        this.appendLog('Cannot restore touch backup: no saved 000D backup found');
        this.touchStatusText = 'No saved 000D backup';
        this._renderAll();
        return;
      }
      if (this.isTouchWriteInProgress) {
        this.appendLog('Touch write already in progress; ignoring restore');
        return;
      }
      if (
        !this.chars.keyFunc ||
        !this.chars.keyFunc.properties.writeWithoutResponse ||
        !this.chars.keyFunc.properties.read
      ) {
        this.appendLog('Cannot restore touch backup: A001/000D missing Read/WriteWithoutResponse');
        this.touchStatusText = 'A001/000D unavailable';
        this._renderAll();
        return;
      }

      const payloads = TouchControls.restorePayloadsFromBackupData(this.backupStore.savedTouchData);
      if (payloads.length !== 6) {
        this.appendLog(
          `Refusing touch restore: expected 6 slots (0x01..0x06) in backup, found ${payloads.length}`
        );
        this.touchStatusText = 'Invalid 000D backup';
        this._renderAll();
        return;
      }

      this.isTouchWriteInProgress = true;
      this.touchStage = TouchStage.RESTORING_BACKUP;
      this.touchOperationToken += 1;
      const token = this.touchOperationToken;

      this.appendLog(
        `Touch Restore Backup: writing 6 slots (0x01..0x06 only) from saved backup [${bytesToHex(this.backupStore.savedTouchData)}]`
      );

      for (let idx = 0; idx < payloads.length; idx += 1) {
        if (this.touchOperationToken !== token || !this._isConnectedReady()) {
          this.appendLog(`Touch Restore Backup aborted at ${idx + 1}/${payloads.length}: disconnected`);
          this.isTouchWriteInProgress = false;
          this.touchStage = TouchStage.IDLE;
          this.touchStatusText = 'Restore aborted (disconnected)';
          this._renderAll();
          return;
        }

        const payload = payloads[idx];
        const slot = payload[0];
        const action = payload[1];
        const slotName = TouchControls.displayNameForSlot(slot);
        const actionName = TouchControls.displayNameForActionByte(action);

        this.touchStatusText = `Restoring backup (${idx + 1}/${payloads.length})...`;
        this._renderAll();

        this.appendLog(
          `Write [A001/000D] Restore ${idx + 1}/${payloads.length} ${slotName} (0x${hexByte(slot)}) -> ${actionName} (0x${hexByte(action)}) | raw=[${bytesToHex(payload)}]`
        );

        try {
          await this._enqueueGatt(async () => {
            if (!this._isConnectedReady()) {
              throw new Error('Disconnected during restore');
            }
            await this.chars.keyFunc.writeValueWithoutResponse(payload);
          });
        } catch (err) {
          this.appendLog(`Restore step ${idx + 1} failed: ${err && err.message ? err.message : err}`);
          this.isTouchWriteInProgress = false;
          this.touchStage = TouchStage.IDLE;
          this.touchStatusText = 'Restore write failed';
          this._renderAll();
          return;
        }

        if (idx < payloads.length - 1) {
          await sleep(CONSTANTS.TOUCH_RESTORE_STEP_DELAY_MS);
        }
      }

      await sleep(CONSTANTS.TOUCH_RESTORE_POST_DELAY_MS);
      if (this.touchOperationToken !== token || !this._isConnectedReady()) {
        this.isTouchWriteInProgress = false;
        this.touchStage = TouchStage.IDLE;
        this.touchStatusText = 'Restore read-back disconnected';
        this._renderAll();
        return;
      }

      this.touchStage = TouchStage.WAITING_RESTORE_READ_BACK;
      this.touchStatusText = 'Reading back 000D...';
      this._renderAll();

      this.appendLog('Touch Restore Backup: reading 20-byte A001/000D table back...');
      this._armTouchReadBackTimeout(token, 'restore backup');
      await this._readCharacteristic('keyFunc', this.chars.keyFunc, 'A001/000D (Touch)');
    }

    _downloadBackup(format) {
      const isJson = format === 'json';
      const content = isJson ? this.backupStore.exportJSON() : this.backupStore.exportText();
      const mime = isJson ? 'application/json;charset=utf-8' : 'text/plain;charset=utf-8';
      const filename = isJson ? 'qcy-backup.json' : 'qcy-backup.txt';

      const blob = new Blob([content], { type: mime });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = filename;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      setTimeout(() => URL.revokeObjectURL(url), 1000);
      this.appendLog(`Downloaded initial backup file: ${filename}`);
    }

    _renderBatteryTile(valueEl, barEl, slot, isValid) {
      if (!isValid || !slot) {
        valueEl.textContent = '--';
        barEl.style.width = '0%';
        barEl.classList.remove('is-charging');
        return;
      }
      if (slot.unavailable) {
        valueEl.textContent = '\u2014';
        barEl.style.width = '0%';
        barEl.classList.remove('is-charging');
        return;
      }
      const clamped = Math.max(0, Math.min(100, slot.percent));
      valueEl.textContent = slot.charging ? `${slot.percent}% \u26A1` : `${slot.percent}%`;
      barEl.style.width = `${clamped}%`;
      barEl.classList.toggle('is-charging', slot.charging);
    }

    _renderAll() {
      const ready = this._isConnectedReady();
      const hasBackup = this.backupStore.hasCompleteBackup;

      // Connection & controls
      this.dom['connect-btn'].disabled = !this.isSupported || this.isConnecting;
      this.dom['disconnect-btn'].disabled = !this.device || (!this.isConnecting && !ready);
      this.dom['refresh-btn'].disabled = !ready;

      const badge = this.dom['connection-badge'];
      badge.className = 'badge';
      if (ready) {
        badge.textContent = 'Connected';
        badge.classList.add('badge-ok');
      } else if (this.isConnecting) {
        badge.textContent = 'Connecting';
        badge.classList.add('badge-warn');
      } else {
        badge.textContent = 'Disconnected';
        badge.classList.add('badge-muted');
      }

      this.dom['device-name'].textContent = this.device
        ? this.device.name || 'Unnamed BLE Device'
        : 'No device connected';
      this.dom['connection-status'].textContent = this.connectionStatusText;

      // Battery
      const bs = this.batteryStatus;
      this._renderBatteryTile(
        this.dom['battery-left'],
        this.dom['battery-left-bar'],
        bs ? bs.left : null,
        Boolean(bs && bs.isValid)
      );
      this._renderBatteryTile(
        this.dom['battery-right'],
        this.dom['battery-right-bar'],
        bs ? bs.right : null,
        Boolean(bs && bs.isValid)
      );
      this._renderBatteryTile(
        this.dom['battery-case'],
        this.dom['battery-case-bar'],
        bs ? bs.case : null,
        Boolean(bs && bs.isValid)
      );

      // Firmware
      const fw = this.firmwareVersion;
      this.dom['fw-left'].textContent = fw && fw.isValid ? fw.leftVersion : '--';
      this.dom['fw-right'].textContent =
        fw && fw.isValid ? (fw.hasRightVersion ? fw.rightVersion : 'N/A') : '--';

      // Backup guard
      const backupBadge = this.dom['backup-badge'];
      backupBadge.className = 'badge';
      if (hasBackup) {
        backupBadge.textContent = 'Backup Saved';
        backupBadge.classList.add('badge-ok');
        this.dom['backup-summary'].textContent = `000B (${this.backupStore.savedEQData.length}B) & 000D (${this.backupStore.savedTouchData.length}B) saved in localStorage.`;
      } else {
        backupBadge.textContent = 'Backup Pending';
        backupBadge.classList.add('badge-warn');
        this.dom['backup-summary'].textContent =
          'Connect to read and lock initial 000B + 000D baseline before enabling EQ/Touch writes.';
      }
      this.dom['download-backup-json-btn'].disabled = !hasBackup;
      this.dom['download-backup-txt-btn'].disabled = !hasBackup;

      // Noise Control
      this.dom['anc-status'].textContent = this.ancStatusText;
      const ancBtns = this.dom['anc-buttons'].querySelectorAll('button[data-anc-mode]');
      for (const btn of ancBtns) {
        const mode = btn.getAttribute('data-anc-mode');
        const isActive = Boolean(this.ancState && this.ancState.topLevelMode === mode);
        const isPending = this.pendingANCMode === mode;
        btn.disabled = !ready || !this.chars.command;
        btn.classList.toggle('is-active', isActive);
        btn.classList.toggle('is-pending', isPending);
        btn.setAttribute('aria-pressed', isActive ? 'true' : 'false');
      }

      // EQ Presets
      this.dom['eq-status'].textContent = this.eqStatusText;
      const eqReady =
        ready &&
        hasBackup &&
        !this.isEQWriteInProgress &&
        Boolean(this.chars.command && this.chars.command.properties.writeWithoutResponse);
      this.dom['eq-guard-hint'].hidden = hasBackup;
      const eqBtns = this.dom['eq-presets-grid'].querySelectorAll('button[data-eq-key]');
      for (const btn of eqBtns) {
        const key = btn.getAttribute('data-eq-key');
        const isSelected = this.lastSentEQKey === key;
        btn.disabled = !eqReady;
        btn.classList.toggle('is-active', isSelected);
      }

      // Touch Controls
      this.dom['touch-status'].textContent = this.touchStatusText;
      this.dom['touch-guard-hint'].hidden = hasBackup;
      this.dom['touch-raw-hex'].textContent = this.lastTouchTableHex || '--';

      const touchWritable =
        ready &&
        hasBackup &&
        !this.isTouchWriteInProgress &&
        Boolean(
          this.chars.keyFunc &&
            this.chars.keyFunc.properties.writeWithoutResponse &&
            this.chars.keyFunc.properties.read
        );

      const selects = this.dom['touch-rows'].querySelectorAll('select[data-touch-slot]');
      for (const select of selects) {
        const slot = parseInt(select.getAttribute('data-touch-slot'), 10);
        // Remove any previous temporary non-picker option.
        const tempOpts = select.querySelectorAll('option[data-readonly-extra="true"]');
        for (const temp of tempOpts) {
          temp.remove();
        }

        if (this.touchControlMap && this.touchControlMap.hasActionForSlot(slot)) {
          const action = this.touchControlMap.actionByteForSlot(slot);
          if (TouchControls.isAllowedPickerAction(action)) {
            select.value = String(action);
          } else {
            const extraOpt = document.createElement('option');
            extraOpt.value = String(action);
            extraOpt.textContent = `${TouchControls.displayNameForActionByte(action)} [read-only]`;
            extraOpt.disabled = true;
            extraOpt.setAttribute('data-readonly-extra', 'true');
            select.appendChild(extraOpt);
            select.value = String(action);
          }
        } else {
          select.value = '';
        }

        select.disabled = !touchWritable;
      }

      this.dom['restore-backup-btn'].disabled =
        !touchWritable || !this.backupStore.savedTouchData;
    }
  }

  document.addEventListener('DOMContentLoaded', () => {
    const app = new LegacyQCYWebApp();
    app.init();
    window.legacyQCYApp = app;
  });
})();
