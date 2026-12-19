# LegacyQCY

**This branch (`main`) is the iOS 7 client** (`QCY Buds`): an unofficial proof-of-concept companion app for **QCY MeloBuds Pro**, built for a jailbroken iPhone 4s running iOS 7.1.2 in Objective-C using only `UIKit`, `Foundation`, `CoreGraphics`, and `CoreBluetooth` (no Swift, no third-party libraries).

> **Disclaimer:** This is an unofficial, experimental proof of concept. It is **not** affiliated with, endorsed by, or supported by QCY. It sends raw Bluetooth Low Energy (BLE) commands directly to your earbuds — **use at your own risk**.

---

## Clients

- `main` (this branch): **iOS 7 client** (`QCY Buds` — QCY MeloBuds Pro, jailbroken iPhone 4s on iOS 7.1.2).
- [`rt81`](https://github.com/BruninTech/LegacyQCY/tree/rt81): **Windows RT 8.1 client** (`QcyWinRT` — Surface RT `ARM`) — **⚠️ Does not work on hardware.** Windows 8.1 requires OS-level BLE SMP pairing (`BTHLE`) and cannot connect to `A001` unbonded, whereas MeloBuds Pro only pair over Classic BR/EDR (`BTHENUM`). Archived for reference; could potentially be adapted to UWP (`BluetoothLEAdvertisementWatcher` + `BluetoothLEDevice.FromBluetoothAddressAsync`) for **Windows 10 build 15035** (`ARM32`) on Surface RT.
- [`web`](https://github.com/BruninTech/LegacyQCY/tree/web): **Web Bluetooth client** (`LegacyQCY Web` — standalone static HTML/CSS/ES6+ JS with zero backend or build step; works in Chrome/Edge/Brave/Opera over HTTPS on desktop/Android and Bluefy on iOS). Live release: [https://brunintech.qzz.io/qcy/](https://brunintech.qzz.io/qcy/).
- Other platforms: **planned** (will live on their own branches).

---

## What Works

- **BLE discovery & connection**: Filters for QCY devices (`retrieveConnectedPeripheralsWithServices` + active scan), logs GATT services/characteristics, and retries failed initial links automatically.
- **Battery levels (`A001/0008`)**: Reads and subscribes to live notifications for left earbud, right earbud, and case.
- **Firmware version (`A001/0007`)**: Reads and formats left/right firmware versions (`major.minor.patch`).
- **Noise control switching (`0x17` / `0x28`)**: Reads current active mode on connect and switches between **ANC (Adaptive)**, **Transparency (Vocal)**, and **Off (Normal)**, updating the UI only after confirmation (`0x28 = 0x01`).
- **EQ presets (`0x22`)**: Sends all 7 built-in 142-byte preset tables unsplit (`Default`, `Popular`, `Bass Boost`, `Rock`, `Soft`, `Classic`, `Spatial Audio`) and persists the `"last sent"` selection locally.
- **Touch control mapping (`A001/000D`)**: Reads and decodes music-mode touch slots `0x01`–`0x06`, backs up initial `000B` and `000D` values to `Documents/qcy-backup.plist` / `Documents/qcy-backup.txt` before any write, remaps slots `0x01`–`0x06` across actions `0x00`–`0x06`, displays the 20-byte read-back table, and includes **Restore backup**.

---

## Tested Hardware & Untested Scope

**Tested only on:**
- **Earbuds**: QCY MeloBuds Pro (`HT08`, vendor ID `0x4D4A`, firmware `2.0.6`)
- **Phone**: Jailbroken iPhone 4s running `iOS 7.1.2` (`armv7`)
- **Host**: Linux cross-compiled with Theos (`iPhoneOS11.4.sdk`, targeting `iOS 7.0`)

**Plainly untested / out of scope:**
- **Other QCY models and other chipsets** (including JieLi-based models using `0x05D6` / `A002`)
- **Other iOS versions** (iOS 8+, 64-bit / `arm64`, or non-jailbroken builds)
- **EQ custom mode** (custom parametric bands or writes to `A001/000B`)
- **Touch call-mode gestures** (fixed on MeloBuds Pro; never remapped)
- **Touch actions `0x0B` and `0x07`** (`0x0B` is ANC mode in `qcyx`/`QCUi` but `FUN_REDIAL` in `QuickyAndroid`; both `0x0B` and `0x07` Game mode are intentionally omitted from the picker)
- **Unmapped `000D` slots `0x07` and `0x08`** (never written)
- **Live `A001/000D` writes, 20-byte post-write read-backs, `Restore backup`, and `0.6.0` `"last sent"` EQ persistence on hardware** (`0.6.0` builds, launches on iOS 7.1.2, and reads/decodes `000D`, while live `000D` writes from `0.6.0` await hardware testing)
- **ANC sub-scenes** (Indoor, Commute, Noisy, Wind, Ambient transparency levels), **non-zero case battery**, and the **`0x80` charging flag**
- **OTA firmware updates, factory reset, and unverified opcodes** (intentionally omitted)

---

## How to Build & Install

### Prerequisites
- Linux host with **Theos** installed at `$HOME/theos`
- Cross-toolchain (`clang`, `ld64`, `ldid` supporting `-Hsha1`) in `$THEOS/toolchain/linux/iphone/bin`
- `iPhoneOS11.4.sdk` (or compatible SDK targeting `7.0`) in `$THEOS/sdks`
- Jailbroken iPhone 4s on iOS 7 with OpenSSH and **usbmuxd** (`iproxy`)

The [Makefile](Makefile) targets `TARGET := iphone:clang:latest:7.0` with `ARCHS = armv7`, `THEOS_PLATFORM_DEB_COMPRESSION_TYPE = gzip` (required by iOS 7 `dpkg`), and `TARGET_CODESIGN_FLAGS = -Hsha1 -S` (iOS 7 requires a SHA-1 `CodeDirectory`).

### Build & Verify

```bash
make clean && make package THEOS=$HOME/theos
```

Optional verification checks before installing:

```bash
$HOME/theos/toolchain/linux/iphone/bin/ldid -h .theos/_/Applications/QCYOS7.app/QCYOS7
$HOME/theos/toolchain/linux/iphone/bin/otool -hv .theos/_/Applications/QCYOS7.app/QCYOS7
curl -fsSL https://raw.githubusercontent.com/allansomensi/qcyx/main/crates/core/src/eq.rs -o /tmp/qcyx_eq.rs
python3 tools/verify_eq_tables.py --ref /tmp/qcyx_eq.rs --source Sources/Protocol/QCYEQPresets.m --binary .theos/_/Applications/QCYOS7.app/QCYOS7
```

### Install over USB SSH (`iproxy`)

Start USB port forwarding in one terminal:

```bash
iproxy 2222 22
```

Then copy the `.deb`, install it, and refresh SpringBoard's icon cache:

```bash
scp -P 2222 packages/com.brunintech.qcyos7_0.6.0-1+debug_iphoneos-arm.deb root@localhost:/tmp/qcyos7.deb
ssh -p 2222 root@localhost "killall QCYOS7 2>/dev/null || true; dpkg -i /tmp/qcyos7.deb && rm -f /tmp/qcyos7.deb && su mobile -c uicache"
```

Optional remote launch via the `qcyos7://` URL scheme:

```bash
ssh -p 2222 root@localhost "su mobile -c 'uiopen qcyos7://launch'"
```

Logs and initial backups are written under the app's `Documents/` folder (`ble-scan-log.txt`, `startup-trace.log`, `qcy-backup.plist`, `qcy-backup.txt`).

---

## Protocol Summary

Framed commands use QCY's `0xFF`-prefixed TLV packet: `FF <len> <opcode> <dlen> <params...>` where `<len> = total_bytes - 2`.

| Feature | Characteristic | Opcode | Frame / Payload | Source | Status |
|---|---|---|---|---|---|
| Manufacturer / Model match | BLE Adv | — | Company `0x521C`, Vendor `0x4D4A` (BE bytes 2..3) | `qcyx`, `QuickyAndroid`, `QCUi` | **Confirmed on my device** |
| Alt company ID / extra services | BLE Adv / GATT | — | Company `0x522C`; `retrieveConnected` `7033`, `A002` | `QCUi`, `QuickyAndroid` | **From references only** |
| Battery (L / R / Case) | `A001/0008` (Read, Notify) | Raw | `[L, R, Case]` (bit 7 = charging, bits 0..6 = %, `0x00` = `—`) | `qcyx`, `QuickyAndroid`, `QCUi` | **Confirmed on my device** (`0x80` bit & non-zero Case untested) |
| Firmware version | `A001/0007` (Read) | Raw | `[L.maj, L.min, L.patch, R.maj, R.min, R.patch]` | `qcyx`, `QuickyAndroid`, `QCUi` | **Confirmed on my device** (`2.0.6` / `2.0.6`) |
| State sync read | `A001/1002` (Read, Notify) | TLV `0xFF` | Concatenated TLV blocks (`FF 30 2C ...`) | `qcyx` | **Confirmed on my device** |
| ANC (Adaptive) | `A001/1001` (WriteNoResp) | `0x17` | `FF 05 17 03 01 05 00` | `qcyx` | **Confirmed on my device** |
| Transparency (Vocal) | `A001/1001` (WriteNoResp) | `0x17` | `FF 05 17 03 03 02 00` | `qcyx` | **Confirmed on my device** |
| Noise control Off (Normal) | `A001/1001` (WriteNoResp) | `0x17` | `FF 05 17 03 02 00 00` | `qcyx` | **Confirmed on my device** |
| ANC applied result | `A001/1002` (Notify) | `0x28` | `FF 03 28 01 01` (`0x01` = applied) | `qcyx` | **Confirmed on my device** |
| EQ presets (7 presets) | `A001/1001` (WriteNoResp) | `0x22` | `FF 91 22 8F <id> <142B table>` (147B unsplit; IDs `0x01`–`0x06`, `0x0A`) | `qcyx` | **Confirmed on my device** (audibly; no reply) |
| EQ baseline read | `A001/000B` (Read) | Raw | 11 bytes (`01 00 ... 00`) read once for backup | `QCUi`, `QuickyAndroid` | **Confirmed on my device** (does not track preset) |
| Touch map read | `A001/000D` (Read) | Raw | 20-byte `[slot, action]` table (`01 00 02 00 03 01 04 01 05 02 06 03 ...`) | `qcyx`, `QCUi`, `QuickyAndroid` | **Confirmed on my device** |
| Touch slot remap (`0x01`–`0x06`) | `A001/000D` (WriteNoResp) | Raw | Bare 2 bytes `[slot, action]` (no `0xFF` frame; actions `0x00`–`0x06`) | `qcyx`, `QCUi`, `QuickyAndroid` | **From references only** |
| Touch restore backup | `A001/000D` (WriteNoResp) | Raw | Six bare 2-byte `[slot, action]` writes for slots `0x01`–`0x06` | `qcyx`, `QCUi` | **From references only** |

---

## Known Quirks

- **`0x00` battery bytes**: `A001/0008` reports `0x00` for an unavailable slot rather than 0%. On MeloBuds Pro, the case byte consistently reads `0x00` (`—`), and an earbud sitting in the case can also report `0x00` until removed/woken.
- **`A001/000B` does not show the active EQ preset**: Reading `000B` before and after `0x22` writes returned the exact same 11 bytes (`01 00 00 00 00 00 00 00 00 00 00`), so the app remembers the last sent preset locally as `"last sent"`.
- **`0x22` EQ writes produce no reply**: The 147-byte unsplit write on `A001/1001` changes the audio profile but elicits no notification on `A001/1002`.
- **ANC Adaptive confirmation latency**: Sending ANC Adaptive (`FF 05 17 03 01 05 00`) receives the `0x17` echo in ~0.4s, whereas the `0x28 = 0x01` applied notification takes ~6 seconds (compared to ~2–2.6s for Transparency and Off).
- **Initial CoreBluetooth connect drops**: Connecting to a peripheral idle in another context occasionally fails immediately on attempt 1, so the manager retries automatically up to 3 times.

---

## References and Credits

- [`allansomensi/qcyx`](https://github.com/allansomensi/qcyx) — **MIT License** (`Copyright (c) 2026 Allan Somensi`). Source of protocol documentation and the seven 142-byte EQ preset tables copied into [Sources/Protocol/QCYEQPresets.m](Sources/Protocol/QCYEQPresets.m). See [THIRD_PARTY_NOTICES](THIRD_PARTY_NOTICES).
- [`hui1601/QuickyAndroid`](https://github.com/hui1601/QuickyAndroid) — **WTFPL**. Used as a protocol reference (GATT UUIDs, battery/firmware/key-function formats).
- [`sekullar/QCUi`](https://github.com/sekullar/QCUi) — **No license**. Used strictly for cross-checking protocol notes and MeloBuds Pro (`19786`) gesture layout; no code was copied.
- Build and debugging tools: [Theos](https://github.com/theos/theos), [L1ghtmann LLVM iOS toolchain](https://github.com/L1ghtmann/llvm-project), [theos/sdks](https://github.com/theos/sdks), and [libusbmuxd](https://github.com/libimobiledevice/libusbmuxd) (`iproxy`).
