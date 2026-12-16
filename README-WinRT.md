# QcyWinRT — Windows RT 8.1 Store Client

> [!WARNING]
> **Status: Does not work on stock or jailbroken Windows RT 8.1 hardware (archived for reference).**
>
> - The app compiles cleanly in Visual Studio, packages for `ARM`, and sideloads onto a jailbroken Surface RT, and Classic Bluetooth audio (`BTHENUM`) works normally.
> - However, Windows 8.1's `Windows.Devices.Bluetooth.GenericAttributeProfile` stack requires OS-level BLE SMP pairing (creating a `BTHLE` device node in Device Manager) before `GattDeviceService` can enumerate or access service `A001` — Windows 8.1 has no unbonded BLE GATT API and no `BluetoothLEAdvertisementWatcher`.
> - Because **QCY MeloBuds Pro** only pair over Classic Bluetooth (`BR/EDR`) and expect unbonded BLE connections for GATT service `A001`, the BLE side appears as `"Unknown"` and fails to pair on Windows RT 8.1.
> - **Possible path forward:** With some adaptation (converting the app to UWP using `BluetoothLEAdvertisementWatcher` + `BluetoothLEDevice.FromBluetoothAddressAsync`), the protocol and UI code could potentially be made to work on a Surface RT running **Windows 10 build 15035** (`ARM32`).

**QcyWinRT** is the Windows RT 8.1 Store (`ARM` / `x86` / `AnyCPU`, C# 5.0 + XAML) port of [LegacyQCY](README.md), an unofficial experimental companion app for **QCY MeloBuds Pro (`HT08`)** targeting a **jailbroken Microsoft Surface RT** running **Windows RT 8.1**.

> **Disclaimer:** This is an unofficial, experimental proof of concept. It is **not** affiliated with, endorsed by, or supported by QCY or Microsoft. It sends raw Bluetooth Low Energy (BLE) GATT commands directly to your earbuds — **use at your own risk**.

---

## Key Differences from the iOS 7 Client (`LegacyQCY`)

| Area | iOS 7 (`LegacyQCY`) | Windows RT 8.1 (`QcyWinRT`) |
|---|---|---|
| Runtime / UI | Objective-C (`UIKit` + `CoreBluetooth`) | Windows 8.1 Store WinRT (`C# 5.0` + `XAML`, `Windows.Devices.Bluetooth.GenericAttributeProfile`) |
| BLE Discovery | `retrieveConnectedPeripheralsWithServices:` + active unpaired scan & manufacturer data filter (`0x521C` / `0x522C`) | **Paired devices only** via `DeviceInformation.FindAllAsync(GattDeviceService.GetDeviceSelectorFromUuid(A001))` (Windows 8.1 has no `BluetoothLEAdvertisementWatcher`) |
| Characteristic Lookup | `discoverCharacteristics:` | `service.GetCharacteristics(uuid)` per known UUID (`1001`, `1002`, `0007`, `0008`, `000B`, `000D`) with `BluetoothCacheMode.Uncached` reads |
| Backup Storage | `Documents/qcy-backup.plist` & `qcy-backup.txt` | `ApplicationData.Current.LocalFolder`: `qcy-backup.json` & `qcy-backup.txt` |
| EQ Last-Sent Persistence | `NSUserDefaults` | `ApplicationData.Current.LocalSettings.Values["LastSentEqPreset"]` |
| Log Persistence | `Documents/ble-scan-log.txt` | `LocalFolder\ble-scan-log.txt` |

---

## Ported Protocol & Safety Invariants

All protocol logic in [QcyWinRT/QcyWinRT/Protocol/](QcyWinRT/QcyWinRT/Protocol/) faithfully preserves the invariants from `Sources/Protocol/`:

1. **`0xFF` TLV Codec (`QcyFrameCodec`):** Encodes `FF <len> <opcode> <dlen> <params...>` where `<len> = total_bytes - 2` and parses concatenated TLV blocks from `A001/1002`.
2. **Noise Control (`0x17` / `0x28`):** Reads initial active mode from `A001/1002` on connect. Sends ANC Adaptive (`FF 05 17 03 01 05 00`), Transparency (`FF 05 17 03 03 02 00`), and Off (`FF 05 17 03 02 00 00`). Only marks the mode applied in UI after receiving `0x28 = 0x01` on `1002`, with a 10-second watchdog that re-reads `1002` on echo-only timeout.
3. **EQ Presets (`0x22`):** Ports all 7 exact 142-byte tables (`Default`, `Popular`, `Bass Boost`, `Rock`, `Soft`, `Classic`, `Spatial Audio`, IDs `0x01`–`0x06`, `0x0A`), sends the 147-byte frame unsplit via `GattWriteOption.WriteWithoutResponse` on `A001/1001`, persists `"last sent"` in `LocalSettings`, and surfaces/logs a clear ATT MTU error if Windows RT 8.1 rejects the 147-byte write.
4. **Backup-Before-Write Guard (`QcyBackupStore`):** Automatically reads and saves initial `A001/000B` and `A001/000D` to `LocalFolder\qcy-backup.json` and `LocalFolder\qcy-backup.txt` before enabling EQ or Touch writes.
5. **Touch Controls (`A001/000D`):** Restricts remapping strictly to music-mode slots `0x01`–`0x06` across actions `0x00`–`0x06` (omitting `0x07`, `0x0B`, and slots `0x07`–`0x08`). Waits ~300ms after each bare 2-byte write and reads back the 20-byte table to verify. Includes **Restore backup** (sequential 2-byte writes spaced ~250ms apart + final read-back).
6. **Out of Scope:** OTA firmware updates, factory reset, custom EQ (`0x000B` writes), and unverified opcodes are intentionally omitted.

---

## Prerequisites for Building the `.appx`

- **Build PC:** Windows 8.1 / 10 / 11 x64 PC with:
  - **Visual Studio 2013 Update 5** (or **Visual Studio 2015** with Windows 8.1 Tools & Windows 8.1 SDK installed)
  - Note: Do **not** upgrade the project to Windows 10 UWP — Surface RT runs Windows RT 8.1 (`OSMinVersion 6.3.0`) and cannot install UWP (`Windows.Universal`) packages.
- **Target Device:** Microsoft Surface RT running **Windows RT 8.1**, jailbroken / sideload-enabled (e.g. RT Jailbreak / test-signing or developer license enabled so self-signed `.appx` packages can be installed).

---

## How to Build the `ARM` `.appx` Package

### Option A: Visual Studio 2013 / 2015 GUI (Recommended)

1. Copy the `QcyWinRT/` folder to your Windows build PC and open `QcyWinRT\QcyWinRT.sln`.
2. In the toolbar, set Configuration to **Release** and Platform to **ARM**.
3. Open **Project -> Store -> Create App Packages...**
4. When asked *"Do you want to build packages to upload to the Windows Store?"*, choose **No** and click **Next**.
5. On the **Select and Configure Packages** screen:
   - Check **ARM** (and optionally **x86** if you want a desktop test build).
   - Set **Generate app bundle** to **Never**.
   - Click **Create**.
6. Visual Studio outputs the sideload folder under:
   ```text
   QcyWinRT\QcyWinRT\AppPackages\QcyWinRT_0.6.0.0_ARM_Test\
   ```
   Containing `QcyWinRT_0.6.0.0_ARM.appx`, `QcyWinRT_0.6.0.0_ARM.cer`, and `Add-AppDevPackage.ps1`.

### Option B: MSBuild Command Line

From a **Developer Command Prompt for VS2013 / VS2015** in the `QcyWinRT\` directory:

1. Create or ensure a test signing certificate matching `Publisher="CN=brunintech"` in `Package.appxmanifest` (or configure signing in Visual Studio Project Properties -> Signing):
   ```bat
   makecert -r -h 0 -n "CN=brunintech" -eku 1.3.6.1.5.5.7.3.3 -pe -sv QcyWinRT_TestKey.pvk QcyWinRT_TestKey.cer
   pvk2pfx -pvk QcyWinRT_TestKey.pvk -spc QcyWinRT_TestKey.cer -pfx QcyWinRT_TestKey.pfx
   ```
2. Build the `ARM` `.appx` package:
   ```bat
   msbuild QcyWinRT.sln /p:Configuration=Release /p:Platform=ARM /p:AppxBundle=Never /p:UapAppxPackageBuildMode=StoreUpload
   ```
   *(In VS 2013/2015, `/p:PackageCertificateKeyFile=QcyWinRT_TestKey.pfx` signs the generated `.appx`.)*

---

## How to Sideload onto a Jailbroken Surface RT

Copy the `QcyWinRT_0.6.0.0_ARM_Test\` directory (or the `.appx` and `.cer` files) to the Surface RT (USB drive, network share, or `scp`).

### Method 1: Using `Add-AppDevPackage.ps1` (if generated by Visual Studio)

Open an **elevated PowerShell** window (**Run as Administrator**) on the Surface RT and run:

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass
cd C:\Path\To\QcyWinRT_0.6.0.0_ARM_Test
.\Add-AppDevPackage.ps1
```

### Method 2: Direct `Import-Certificate` + `Add-AppxPackage`

Open an **elevated PowerShell** window (**Run as Administrator**) on the Surface RT:

1. Trust the signing certificate in the machine root store (only needed once per certificate):
   ```powershell
   Import-Certificate -FilePath .\QcyWinRT_0.6.0.0_ARM.cer -CertStoreLocation Cert:\LocalMachine\Root
   ```
2. Install the `ARM` `.appx` package:
   ```powershell
   Add-AppxPackage -Path .\QcyWinRT_0.6.0.0_ARM.appx
   ```
3. Launch **QCY Buds** from the Windows 8.1 Start screen.

*(If upgrading an existing install with the same version number, remove the old build first with `Get-AppxPackage com.brunintech.qcywinrt | Remove-AppxPackage` or pass `-ForceApplicationShutdown`.)*

---

## First-Run Pairing & Usage Workflow

1. **Pair first in Windows RT 8.1:**
   - Open **PC Settings -> PC and devices -> Bluetooth** on the Surface RT.
   - Put your QCY MeloBuds Pro in pairing mode (or take them out of the case) and pair them so Windows registers their BLE GATT profile.
2. **Select the device in QCY Buds:**
   - Open **QCY Buds** and tap **Refresh** if needed. Paired devices exposing GATT service `A001` appear in the list.
   - Tap your earbuds. On first access, Windows 8.1 may display a system consent prompt asking to allow the app to use Bluetooth GATT — tap **Allow**.
3. **Automatic initial read & backup:**
   - The app subscribes to `A001/0008` (Battery) and `A001/1002` (Notify/State) and reads `0008`, `0007`, `1002`, `000B`, and `000D` (`BluetoothCacheMode.Uncached`).
   - Once `000B` and `000D` are saved to `LocalFolder` (`qcy-backup.json` and `qcy-backup.txt`), EQ and Touch Controls unlock.

---

## Known Windows RT 8.1 Caveats & File Locations

- **No unpaired BLE scan:** Windows 8.1 lacks `BluetoothLEAdvertisementWatcher`; earbuds must be paired in PC Settings before `DeviceInformation.FindAllAsync` can see service `A001`.
- **147-byte `WriteWithoutResponse` ATT MTU limit:** EQ presets send an unsplit 147-byte `0x22` frame on `A001/1001`. Windows 8.1 / Surface RT's Bluetooth stack may reject writes larger than the negotiated ATT MTU (default 23 bytes unless MTU exchange succeeds at the driver/OS level). If Windows RT rejects the write, `QcyBleManager` catches the failure/non-`Success` status, displays the exact `HRESULT` and explanation banner in the EQ section, logs it to `ble-scan-log.txt`, and does **not** mark the preset as `"last sent"`.
- **Local app data (`LocalFolder`):** Logs and backups are stored under:
  ```text
  %LOCALAPPDATA%\Packages\com.brunintech.qcywinrt_<PublisherHash>\LocalState\
  ```
  - `ble-scan-log.txt` — timestamped BLE & protocol trace
  - `qcy-backup.json` — immutable initial `000B` + `000D` backup (JSON)
  - `qcy-backup.txt` — human-readable initial `000B` + `000D` backup

---

## Running Unit Tests & EQ Table Verification (Linux / Cross-Platform)

The protocol layer (`QcyWinRT/QcyWinRT/Protocol/*.cs`) has zero Windows dependencies and compiles strictly under `<LangVersion>5</LangVersion>`.

1. **Run the C# unit tests** (verifies `QcyFrameCodec`, `QcyModels`, `QcyTouchControls`, `QcyBackupSnapshot`, and compares every byte of all 7 EQ preset tables against `Sources/Protocol/QCYEQPresets.m`):
   ```bash
   dotnet run --project QcyWinRT/QcyProtocol.Tests/QcyProtocol.Tests.csproj
   ```
2. **Run the Python EQ table verifier:**
   ```bash
   python3 QcyWinRT/tools/verify_eq_tables_cs.py \
     --objc Sources/Protocol/QCYEQPresets.m \
     --cs QcyWinRT/QcyWinRT/Protocol/QcyEqPresets.cs
   ```
