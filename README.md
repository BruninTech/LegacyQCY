# LegacyQCY Web

**This branch (`web`) is the standalone static Web Bluetooth client** (`LegacyQCY Web`): an unofficial, zero-backend, zero-build companion web app for **QCY MeloBuds Pro**, built in pure static HTML, CSS, and vanilla ES6+ JavaScript (`index.html`, `styles.css`, `protocol.js`, `app.js`).

> **Disclaimer:** This is an unofficial, experimental proof of concept. It is **not** affiliated with, endorsed by, or supported by QCY. It sends raw Bluetooth Low Energy (BLE) commands directly to your earbuds — **use at your own risk**.

---

## Other Branches

- [`main`](https://github.com/BruninTech/LegacyQCY/tree/main): **iOS 7 client** (`QCY Buds` — Objective-C / CoreBluetooth for jailbroken iPhone 4s on iOS 7.1.2).
- [`rt81`](https://github.com/BruninTech/LegacyQCY/tree/rt81): **Windows RT 8.1 client** (`QcyWinRT` — archived; blocked by Windows 8.1 BLE SMP pairing requirement).

---

## Browser & Platform Compatibility

Web Bluetooth (`navigator.bluetooth`) requires a **secure context (HTTPS)** (or `http://localhost` for local testing):

- **Desktop (Windows / macOS / Linux / ChromeOS):** Google Chrome, Microsoft Edge, Brave, Opera
- **Android:** Chrome, Edge, Brave, Opera
- **iOS / iPadOS:** [Bluefy](https://apps.apple.com/app/bluefy-web-ble-browser/id1492822055) (Safari and standard iOS browsers do not expose `navigator.bluetooth`)
- **Unsupported:** Firefox, desktop/iOS Safari (the page detects missing `navigator.bluetooth` or non-HTTPS contexts on load and displays a compatibility notice)

---

## Hosting & Local Usage

There is **no npm, bundler, or build step**. Any static HTTPS host (such as `brunintech.qzz.io` or GitHub Pages) can serve the files directly from the root of this `web` branch:

- `index.html`
- `styles.css`
- `protocol.js`
- `app.js`

To test locally over `http://localhost` (treated as a secure context by Chromium):

```bash
python3 -m http.server 8000
# Open http://localhost:8000 in Chrome / Edge / Brave / Opera
```

---

## Features & Safety Invariants

- **Device Picker (`navigator.bluetooth.requestDevice`)**: Defaults to filtering by **Manufacturer Data** company ID `0x521C` (alternate `0x522C`) or service `0xA001` (with `optionalServices: [0xa001, 0x7033, 0xa002]`). Fallback picker options support `namePrefix: 'QCY'` (for older browsers/Bluefy lacking `manufacturerData` filter support) and `acceptAllDevices: true`. If a selected device lacks `0xA001`, the client logs its accessible GATT services via `getPrimaryServices()` and shows targeted troubleshooting guidance.
- **Battery (`0xA001 / 0x0008`)**: Reads and subscribes to live notifications for `[L, R, Case]` (`bit 7` = charging flag, `0x00` = `—`).
- **Firmware Version (`0xA001 / 0x0007`)**: Reads and formats left/right firmware versions (`major.minor.patch`).
- **Noise Control (`0x17` / `0x28` via `0x1001` & `0x1002`)**: Reads initial active mode from `0x1002` on connect and switches between **ANC (Adaptive)** (`FF 05 17 03 01 05 00`), **Transparency (Vocal)** (`FF 05 17 03 03 02 00`), and **Off (Normal)** (`FF 05 17 03 02 00 00`). Only updates the active UI state after receiving `0x28 = 0x01` on `0x1002`, with a 10s watchdog that re-reads `0x1002` on echo-only timeouts.
- **EQ Presets (`0x22` via `0x1001`)**: Sends all 7 exact 142-byte preset tables unsplit as 147-byte `0xFF`-framed packets (`Default`, `Popular`, `Bass Boost`, `Rock`, `Soft`, `Classic`, `Spatial Audio`, IDs `0x01`–`0x06`, `0x0A`) and persists the `"last sent"` selection in `localStorage`.
- **Backup-Before-Write Guard**: Automatically reads and saves initial `0x000B` (EQ baseline, 11B) and `0x000D` (touch table, 20B) to `localStorage` before enabling any EQ or Touch writes, with **Download Backup (.json)** and **Download Backup (.txt)** buttons.
- **Touch Controls (`0xA001 / 0x000D`)**: Strictly restricts remapping to music-mode slots `0x01`–`0x06` across actions `0x00`–`0x06` (explicitly omitting `0x07`, `0x0B`, and unmapped slots `0x07`–`0x08`). Sends bare 2-byte `[slot, action]` writes via `writeValueWithoutResponse`, waits ~300ms, reads back the 20-byte table to verify, and provides **Restore Backup** (6 sequential 2-byte writes spaced ~250ms apart + final read-back verification).
- **Live BLE / Protocol Log**: Collapsible timestamped log viewer with **Copy** and **Clear** controls.
- **Out of scope**: OTA firmware updates, factory reset, custom parametric EQ writes to `0x000B`, call-mode touch gestures, and unverified opcodes are intentionally omitted.

---

## Known Quirks

- **Linux/BlueZ dual-mode merged device (`- Paired` with 0 GATT services)**: On Linux/BlueZ, QCY MeloBuds Pro's Classic BR/EDR and BLE endpoints share the same MAC address and are merged into a single `Device1` object — so under the `0x521C` filter, the earbuds still show up as `QCY MeloBuds Pro - Paired` (when paired) rather than a separate `Unknown or Unsupported Device (MAC)` (which only appears when unpaired). When already connected over Classic audio (A2DP/HFP), BlueZ can report 0 BLE GATT services to Chrome/Brave (`No Services matching UUID 0000a001-...`). Disconnect the earbuds from Linux Bluetooth audio (or temporarily `bluetoothctl remove` / unpair), keep them out of the case with no phone/QCY app holding BLE, and reconnect so BlueZ opens a fresh BLE GATT link. You can inspect exposed GATT services at `chrome://bluetooth-internals/#devices` or `brave://bluetooth-internals/#devices` (or test on Android, macOS, or Windows).
- **`0x00` battery bytes**: `A001/0008` reports `0x00` for an unavailable slot (`—`) rather than `0%`.
- **`A001/000B` does not track active EQ preset**: Reading `000B` returns the same 11-byte baseline before and after `0x22` writes, so the web client stores `"last sent"` in `localStorage`.
- **`0x22` EQ writes produce no reply**: The 147-byte unsplit write changes the audio profile without emitting a notification on `0x1002`.
- **ANC Adaptive confirmation latency**: `0x28 = 0x01` after ANC Adaptive takes ~6s in hardware testing (the 10s watchdog handles echo-only timeouts cleanly).

---

## References and Credits

- [`allansomensi/qcyx`](https://github.com/allansomensi/qcyx) — **MIT License** (`Copyright (c) 2026 Allan Somensi`). Source of protocol documentation and the seven 142-byte EQ preset tables in [protocol.js](protocol.js). See [THIRD_PARTY_NOTICES](THIRD_PARTY_NOTICES).
- [`hui1601/QuickyAndroid`](https://github.com/hui1601/QuickyAndroid) — **WTFPL**. Protocol reference (GATT UUIDs, battery/firmware/key-function formats).
- [`sekullar/QCUi`](https://github.com/sekullar/QCUi) — **No license**. Used strictly for cross-checking protocol notes and MeloBuds Pro (`19786`) gesture layout; no code was copied.
