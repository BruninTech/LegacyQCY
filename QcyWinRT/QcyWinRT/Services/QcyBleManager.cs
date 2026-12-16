using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QcyWinRT.Protocol;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Security.Cryptography;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI.Core;

namespace QcyWinRT.Services
{
    public sealed class QcyBleManager
    {
        public const string LogFileName = "ble-scan-log.txt";
        private const string LastSentEqPresetSettingsKey = "LastSentEqPreset";

        private const int MaxConnectRetries = 3;
        private const int AncConfirmTimeoutMs = 10000;
        private const int TouchPostWriteReadDelayMs = 300;
        private const int TouchRestoreStepDelayMs = 250;

        private enum TouchStage
        {
            Idle = 0,
            WaitingSingleReadBack,
            RestoringBackup,
            WaitingRestoreReadBack
        }

        private readonly CoreDispatcher dispatcher;
        private readonly QcyBackupStore backupStore = new QcyBackupStore();
        private readonly List<QcyPairedDevice> pairedDevices = new List<QcyPairedDevice>();
        private readonly List<QcyCharacteristicInfo> a001Characteristics = new List<QcyCharacteristicInfo>();
        private readonly StringBuilder logBuffer = new StringBuilder();
        private readonly SemaphoreSlim logWriteLock = new SemaphoreSlim(1, 1);

        private GattDeviceService activeService;
        private GattCharacteristic commandCharacteristic;
        private GattCharacteristic notifyCharacteristic;
        private GattCharacteristic versionCharacteristic;
        private GattCharacteristic batteryCharacteristic;
        private GattCharacteristic eqCharacteristic;
        private GattCharacteristic keyFuncCharacteristic;

        private bool isInitialized;
        private bool userInitiatedDisconnect;
        private int connectAttemptToken;
        private int ancConfirmToken;
        private QcyAncState pendingAncEchoedState;

        private TouchStage touchStage = TouchStage.Idle;
        private int touchOperationToken;
        private QcyTouchSlot pendingTouchSlot;
        private QcyTouchAction pendingTouchAction;

        public event EventHandler PairedDevicesChanged;
        public event EventHandler ActiveDeviceChanged;
        public event EventHandler StatusChanged;
        public event EventHandler LogUpdated;

        public QcyBleManager(CoreDispatcher uiDispatcher)
        {
            if (uiDispatcher == null)
            {
                throw new ArgumentNullException("uiDispatcher");
            }
            dispatcher = uiDispatcher;
            ConnectionStatusText = "Disconnected";
            AncStatusText = "--";
            TouchStatusText = "--";

            LoadSavedEqPresetSetting();
            EqStatusText = BuildLastSentEqStatusText();
        }

        public QcyBackupStore BackupStore
        {
            get { return backupStore; }
        }

        public string LogFilePath
        {
            get { return Path.Combine(ApplicationData.Current.LocalFolder.Path, LogFileName); }
        }

        public bool IsRefreshingDevices { get; private set; }
        public QcyPairedDevice ActiveDevice { get; private set; }
        public bool IsConnecting { get; private set; }
        public bool IsDiscoveringGatt { get; private set; }
        public bool IsGattReady { get; private set; }
        public bool IsRetryingConnection { get; private set; }
        public int ConnectRetryCount { get; private set; }
        public string ConnectionStatusText { get; private set; }

        public IReadOnlyList<QcyPairedDevice> PairedDevices
        {
            get { return new ReadOnlyCollection<QcyPairedDevice>(pairedDevices); }
        }

        public IReadOnlyList<QcyCharacteristicInfo> A001Characteristics
        {
            get { return new ReadOnlyCollection<QcyCharacteristicInfo>(a001Characteristics); }
        }

        public QcyBatteryStatus BatteryStatus { get; private set; }
        public QcyFirmwareVersion FirmwareVersion { get; private set; }
        public QcyAncState AncState { get; private set; }
        public QcyAncMode PendingAncMode { get; private set; }
        public string AncStatusText { get; private set; }

        public byte[] CurrentEq000BData { get; private set; }
        public byte[] CurrentTouch000DData { get; private set; }
        public bool IsEqWriteInProgress { get; private set; }
        public bool HasSentEqPreset { get; private set; }
        public QcyEqPreset LastSentEqPreset { get; private set; }
        public string EqStatusText { get; private set; }
        public string EqErrorText { get; private set; }

        public QcyTouchControlMap TouchControlMap { get; private set; }
        public bool IsTouchWriteInProgress { get; private set; }
        public string TouchStatusText { get; private set; }
        public string LastTouchTableHex { get; private set; }

        public string LogText
        {
            get { return logBuffer.ToString(); }
        }

        public async Task InitializeAsync()
        {
            if (isInitialized)
            {
                return;
            }
            isInitialized = true;

            await backupStore.LoadAsync();
            EqStatusText = BuildLastSentEqStatusText();

            AppendLog("QcyBleManager initialized (Windows RT 8.1 Store GATT, paired-only discovery)");
            if (backupStore.HasCompleteBackup)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Existing initial backup loaded from {0} (000B={1}B, 000D={2}B)",
                    backupStore.TextFilePath,
                    backupStore.SavedEqData.Length,
                    backupStore.SavedTouchData.Length));
            }

            NotifyStatusChanged();
            await RefreshPairedDevicesAsync();
        }

        public async Task RefreshPairedDevicesAsync()
        {
            if (IsRefreshingDevices)
            {
                return;
            }

            IsRefreshingDevices = true;
            NotifyPairedDevicesChanged();

            try
            {
                pairedDevices.Clear();
                AppendLog("Querying Windows paired BLE GATT services (A001 primary; checking 7033/A002 for diagnostics)...");

                string a001Selector = GattDeviceService.GetDeviceSelectorFromUuid(QcyProtocolConstants.ServiceUuidPrimary);
                DeviceInformationCollection a001Infos = await DeviceInformation.FindAllAsync(a001Selector);
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "FindAllAsync(A001) returned {0} paired service entry/entries",
                    a001Infos.Count));

                for (int i = 0; i < a001Infos.Count; i++)
                {
                    DeviceInformation info = a001Infos[i];
                    QcyPairedDevice item = new QcyPairedDevice(
                        info.Id,
                        info.Name,
                        QcyProtocolConstants.ServiceShortPrimary,
                        true);
                    pairedDevices.Add(item);
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "  [Paired A001] name=\"{0}\" id={1}",
                        item.Name,
                        item.Id));
                }

                // Diagnostic check for secondary 7033 / JL A002 services (do not add as primary targets)
                await LogSecondaryPairedServicesAsync(QcyProtocolConstants.ServiceUuidSecondary, QcyProtocolConstants.ServiceShortSecondary);
                await LogSecondaryPairedServicesAsync(QcyProtocolConstants.ServiceUuidJL, QcyProtocolConstants.ServiceShortJL);

                if (pairedDevices.Count == 0)
                {
                    AppendLog("No paired QCY A001 devices found. Pair your QCY MeloBuds Pro in PC Settings -> PC and devices -> Bluetooth first.");
                }
            }
            catch (Exception ex)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Paired device query failed (0x{0:X8}): {1}",
                    ex.HResult,
                    ex.Message));
            }
            finally
            {
                IsRefreshingDevices = false;
                NotifyPairedDevicesChanged();
            }
        }

        private async Task LogSecondaryPairedServicesAsync(Guid serviceUuid, string shortCode)
        {
            Exception capturedError = null;
            DeviceInformationCollection infos = null;
            try
            {
                string selector = GattDeviceService.GetDeviceSelectorFromUuid(serviceUuid);
                infos = await DeviceInformation.FindAllAsync(selector);
            }
            catch (Exception ex)
            {
                capturedError = ex;
            }

            if (capturedError != null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "FindAllAsync({0}) error (0x{1:X8}): {2}",
                    shortCode,
                    capturedError.HResult,
                    capturedError.Message));
                return;
            }

            if (infos != null && infos.Count > 0)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "FindAllAsync({0}) found {1} paired entry/entries (diagnostic only; primary service is A001)",
                    shortCode,
                    infos.Count));
            }
        }

        public async Task ConnectToDeviceAsync(QcyPairedDevice device)
        {
            if (device == null)
            {
                return;
            }

            if (!device.IsPrimaryA001)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Refusing connection to non-A001 service entry \"{0}\"",
                    device.Name));
                return;
            }

            await backupStore.LoadAsync();

            userInitiatedDisconnect = false;
            connectAttemptToken += 1;
            int sessionToken = connectAttemptToken;

            await CloseActiveServiceAsync(false);

            ActiveDevice = device;
            ConnectRetryCount = 0;
            IsRetryingConnection = false;
            ClearSessionState();

            await PerformConnectWithRetriesAsync(device, sessionToken);
        }

        private async Task PerformConnectWithRetriesAsync(QcyPairedDevice device, int sessionToken)
        {
            int[] retryDelaysMs = new int[] { 600, 1200, 2000 };

            while (true)
            {
                if (userInitiatedDisconnect || connectAttemptToken != sessionToken || ActiveDevice != device)
                {
                    return;
                }

                IsConnecting = true;
                IsDiscoveringGatt = true;
                IsGattReady = false;
                ConnectionStatusText = (ConnectRetryCount == 0)
                    ? "Connecting..."
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Retrying ({0}/{1})...",
                        ConnectRetryCount,
                        MaxConnectRetries);

                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Opening GattDeviceService A001 for \"{0}\" (attempt {1}/{2})...",
                    device.Name,
                    ConnectRetryCount + 1,
                    MaxConnectRetries + 1));
                NotifyActiveDeviceChanged();

                Exception openError = null;
                GattDeviceService service = null;
                try
                {
                    service = await GattDeviceService.FromIdAsync(device.Id);
                }
                catch (Exception ex)
                {
                    openError = ex;
                }

                if (userInitiatedDisconnect || connectAttemptToken != sessionToken || ActiveDevice != device)
                {
                    if (service != null)
                    {
                        service.Dispose();
                    }
                    return;
                }

                if (service == null || openError != null)
                {
                    string reason = openError != null
                        ? string.Format(CultureInfo.InvariantCulture, "FromIdAsync failed (0x{0:X8}): {1}", openError.HResult, openError.Message)
                        : "GattDeviceService.FromIdAsync returned null (check Bluetooth pairing/access consent)";
                    AppendLog(reason);

                    if (ConnectRetryCount < MaxConnectRetries)
                    {
                        ConnectRetryCount += 1;
                        IsRetryingConnection = true;
                        IsConnecting = false;
                        IsDiscoveringGatt = false;
                        int delayMs = retryDelaysMs[Math.Min(ConnectRetryCount - 1, retryDelaysMs.Length - 1)];
                        ConnectionStatusText = string.Format(
                            CultureInfo.InvariantCulture,
                            "Retrying ({0}/{1})...",
                            ConnectRetryCount,
                            MaxConnectRetries);
                        AppendLog(string.Format(
                            CultureInfo.InvariantCulture,
                            "Scheduling retry {0}/{1} in {2:F1}s",
                            ConnectRetryCount,
                            MaxConnectRetries,
                            delayMs / 1000.0));
                        NotifyActiveDeviceChanged();
                        await Task.Delay(delayMs);
                        continue;
                    }

                    IsConnecting = false;
                    IsDiscoveringGatt = false;
                    IsRetryingConnection = false;
                    ConnectionStatusText = "Connection Failed";
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Exhausted {0} retry attempts for \"{1}\"",
                        MaxConnectRetries,
                        device.Name));
                    NotifyActiveDeviceChanged();
                    return;
                }

                activeService = service;
                await SetupServiceCharacteristicsAsync(service, device);
                return;
            }
        }

        private async Task SetupServiceCharacteristicsAsync(GattDeviceService service, QcyPairedDevice device)
        {
            a001Characteristics.Clear();

            // Windows 8.1 Store SDK requires service.GetCharacteristics(Guid) for each known UUID
            KeyValuePair<Guid, string>[] known = QcyProtocolConstants.KnownA001Characteristics();
            for (int i = 0; i < known.Length; i++)
            {
                Guid charUuid = known[i].Key;
                string roleLabel = known[i].Value;
                IReadOnlyList<GattCharacteristic> found = null;
                Exception lookupError = null;
                try
                {
                    found = service.GetCharacteristics(charUuid);
                }
                catch (Exception ex)
                {
                    lookupError = ex;
                }

                if (lookupError != null)
                {
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "  GetCharacteristics({0}) failed (0x{1:X8}): {2}",
                        QcyProtocolConstants.FormatGuid(charUuid),
                        lookupError.HResult,
                        lookupError.Message));
                    continue;
                }

                if (found == null || found.Count == 0)
                {
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "  [WARN] Characteristic A001/{0} ({1}) not found",
                        QcyProtocolConstants.FormatGuid(charUuid),
                        roleLabel));
                    continue;
                }

                for (int c = 0; c < found.Count; c++)
                {
                    GattCharacteristic ch = found[c];
                    string shortHex = QcyProtocolConstants.FormatGuid(ch.Uuid);
                    string propsText = QcyCharacteristicInfo.FormatProperties(ch.CharacteristicProperties);
                    a001Characteristics.Add(new QcyCharacteristicInfo(shortHex, propsText, roleLabel));
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "  Char {0} ({1}) | props: {2}",
                        shortHex,
                        roleLabel,
                        propsText));

                    if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortCommand))
                    {
                        commandCharacteristic = ch;
                    }
                    else if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortNotify))
                    {
                        notifyCharacteristic = ch;
                    }
                    else if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortVersion))
                    {
                        versionCharacteristic = ch;
                    }
                    else if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortBattery))
                    {
                        batteryCharacteristic = ch;
                    }
                    else if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortEq))
                    {
                        eqCharacteristic = ch;
                    }
                    else if (QcyProtocolConstants.GuidMatchesShortCode(ch.Uuid, QcyProtocolConstants.CharShortKeyFunc))
                    {
                        keyFuncCharacteristic = ch;
                    }
                }
            }

            if (commandCharacteristic == null && notifyCharacteristic == null)
            {
                IsConnecting = false;
                IsDiscoveringGatt = false;
                IsGattReady = false;
                ConnectionStatusText = "A001 characteristics unavailable";
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Connected to \"{0}\" but required A001 characteristics (1001/1002) were not found.",
                    device.Name));
                NotifyActiveDeviceChanged();
                return;
            }

            IsConnecting = false;
            IsDiscoveringGatt = false;
            IsRetryingConnection = false;
            ConnectRetryCount = 0;
            IsGattReady = true;
            ConnectionStatusText = "Connected";
            AncStatusText = "Reading active mode...";
            EqStatusText = !HasSentEqPreset
                ? (backupStore.HasCompleteBackup ? "Reading 000B/000D..." : "Backing up 000B/000D...")
                : BuildLastSentEqStatusText();
            TouchStatusText = "Reading 000D...";

            await SubscribeCharacteristicNotificationsAsync(batteryCharacteristic, "0008", "Battery");
            await SubscribeCharacteristicNotificationsAsync(notifyCharacteristic, "1002", "Notify");

            NotifyActiveDeviceChanged();
            await RefreshAllStateAsync();
        }

        private async Task SubscribeCharacteristicNotificationsAsync(
            GattCharacteristic characteristic,
            string charShortCode,
            string label)
        {
            if (characteristic == null)
            {
                return;
            }
            if ((characteristic.CharacteristicProperties & GattCharacteristicProperties.Notify) == 0)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "  [WARN] A001/{0} ({1}) does not advertise Notify property",
                    charShortCode,
                    label));
                return;
            }

            characteristic.ValueChanged += OnCharacteristicValueChanged;

            GattCommunicationStatus status = GattCommunicationStatus.Unreachable;
            Exception cccdError = null;
            try
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Subscribing to notifications (CCCD=Notify) on A001/{0} ({1})",
                    charShortCode,
                    label));
                status = await characteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.Notify);
            }
            catch (Exception ex)
            {
                cccdError = ex;
            }

            if (cccdError != null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Notify subscription failed for A001/{0} (0x{1:X8}): {2}",
                    charShortCode,
                    cccdError.HResult,
                    cccdError.Message));
            }
            else
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Notify state for A001/{0}: {1}",
                    charShortCode,
                    status == GattCommunicationStatus.Success ? "ON" : status.ToString()));
            }
        }

        public async Task DisconnectActiveDeviceAsync()
        {
            if (ActiveDevice == null && activeService == null)
            {
                return;
            }

            userInitiatedDisconnect = true;
            connectAttemptToken += 1;
            IsConnecting = false;
            IsRetryingConnection = false;
            ConnectRetryCount = 0;
            ConnectionStatusText = "Disconnected";

            if (ActiveDevice != null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Disconnecting from \"{0}\"...",
                    ActiveDevice.Name));
            }

            await CloseActiveServiceAsync(true);
            ClearSessionState();
            NotifyActiveDeviceChanged();
            NotifyStatusChanged();
        }

        private async Task CloseActiveServiceAsync(bool clearCccd)
        {
            if (batteryCharacteristic != null)
            {
                batteryCharacteristic.ValueChanged -= OnCharacteristicValueChanged;
                if (clearCccd && (batteryCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Notify) != 0)
                {
                    try
                    {
                        await batteryCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                            GattClientCharacteristicConfigurationDescriptorValue.None);
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            if (notifyCharacteristic != null)
            {
                notifyCharacteristic.ValueChanged -= OnCharacteristicValueChanged;
                if (clearCccd && (notifyCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Notify) != 0)
                {
                    try
                    {
                        await notifyCharacteristic.WriteClientCharacteristicConfigurationDescriptorAsync(
                            GattClientCharacteristicConfigurationDescriptorValue.None);
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            if (activeService != null)
            {
                activeService.Dispose();
                activeService = null;
            }
        }

        public async Task RefreshAllStateAsync()
        {
            if (!IsGattReady || activeService == null)
            {
                AppendLog("Cannot refresh state: A001 is not ready");
                return;
            }

            AppendLog("Reading 0008 (battery), 0007 (firmware), 1002 (state), 000B (EQ), 000D (touch) [Uncached]...");

            await ReadBatteryAsync();
            await ReadVersionAsync();
            await ReadNotifyStateAsync();
            await ReadEqBaselineAsync();
            await ReadTouchTableAsync(TouchStage.Idle);
        }

        private async Task ReadBatteryAsync()
        {
            if (batteryCharacteristic == null ||
                (batteryCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("  [WARN] Characteristic A001/0008 (Battery) not readable");
                return;
            }

            byte[] data = await ReadCharacteristicBytesAsync(batteryCharacteristic, "0008");
            if (data != null)
            {
                QcyBatteryStatus status = QcyBatteryStatus.FromData(data);
                BatteryStatus = status;
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Battery [A001/0008 read] {0}",
                    status.LogSummary()));
                NotifyStatusChanged();
            }
        }

        private async Task ReadVersionAsync()
        {
            if (versionCharacteristic == null ||
                (versionCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("  [WARN] Characteristic A001/0007 (Version) not readable");
                return;
            }

            byte[] data = await ReadCharacteristicBytesAsync(versionCharacteristic, "0007");
            if (data != null)
            {
                QcyFirmwareVersion version = QcyFirmwareVersion.FromData(data);
                FirmwareVersion = version;
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Firmware [A001/0007] {0}",
                    version.LogSummary()));
                NotifyStatusChanged();
            }
        }

        private async Task ReadNotifyStateAsync()
        {
            if (notifyCharacteristic == null ||
                (notifyCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("  [WARN] Characteristic A001/1002 (Notify/State) not readable");
                return;
            }

            byte[] data = await ReadCharacteristicBytesAsync(notifyCharacteristic, "1002");
            if (data != null)
            {
                HandleNotifyCharacteristicValue(data, true);
            }
        }

        private async Task ReadEqBaselineAsync()
        {
            if (eqCharacteristic == null ||
                (eqCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("  [WARN] Characteristic A001/000B (EQ) not readable");
                return;
            }

            byte[] data = await ReadCharacteristicBytesAsync(eqCharacteristic, "000B");
            if (data != null)
            {
                await HandleEqCharacteristicValueAsync(data);
            }
        }

        private async Task<bool> ReadTouchTableAsync(TouchStage stageForLog)
        {
            if (keyFuncCharacteristic == null ||
                (keyFuncCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("  [WARN] Characteristic A001/000D (Touch) not readable");
                return false;
            }

            byte[] data = await ReadCharacteristicBytesAsync(keyFuncCharacteristic, "000D");
            if (data == null)
            {
                return false;
            }

            await HandleTouchCharacteristicValueAsync(data, stageForLog);
            return true;
        }

        private async Task<byte[]> ReadCharacteristicBytesAsync(GattCharacteristic characteristic, string charShortCode)
        {
            GattReadResult result = null;
            Exception readError = null;
            try
            {
                result = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached);
            }
            catch (Exception ex)
            {
                readError = ex;
            }

            if (readError != null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Read error on A001/{0} (0x{1:X8}): {2}",
                    charShortCode,
                    readError.HResult,
                    readError.Message));
                return null;
            }

            if (result == null || result.Status != GattCommunicationStatus.Success)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Read failed on A001/{0}: status={1}",
                    charShortCode,
                    result != null ? result.Status.ToString() : "<null>"));
                return null;
            }

            return BufferToBytes(result.Value);
        }

        public async Task SetAncModeAsync(QcyAncMode mode)
        {
            if (mode == QcyAncMode.Unknown)
            {
                return;
            }
            if (!IsGattReady || activeService == null)
            {
                AppendLog("Cannot set ANC mode: A001 is not ready");
                return;
            }
            if (commandCharacteristic == null)
            {
                AppendLog("Cannot set ANC mode: A001/1001 (Command) not found");
                return;
            }

            byte[] frame = QcyAncState.WriteFrameForTopLevelMode(mode);
            if (frame == null)
            {
                return;
            }

            string modeName = QcyAncState.DisplayNameForTopLevelMode(mode);
            PendingAncMode = mode;
            pendingAncEchoedState = null;
            AncStatusText = string.Format(CultureInfo.InvariantCulture, "Sending {0}...", modeName);

            ancConfirmToken += 1;
            int token = ancConfirmToken;

            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "Write [A001/1001] {0} -> raw=[{1}]",
                modeName,
                QcyProtocolConstants.ToHexString(frame)));

            GattWriteOption writeOption =
                ((commandCharacteristic.CharacteristicProperties & GattCharacteristicProperties.WriteWithoutResponse) != 0)
                    ? GattWriteOption.WriteWithoutResponse
                    : GattWriteOption.WriteWithResponse;

            GattCommunicationStatus status = GattCommunicationStatus.Unreachable;
            Exception writeError = null;
            try
            {
                IBuffer buffer = CryptographicBuffer.CreateFromByteArray(frame);
                status = await commandCharacteristic.WriteValueAsync(buffer, writeOption);
            }
            catch (Exception ex)
            {
                writeError = ex;
            }

            if (writeError != null || status != GattCommunicationStatus.Success)
            {
                PendingAncMode = QcyAncMode.Unknown;
                pendingAncEchoedState = null;
                AncStatusText = writeError != null
                    ? string.Format(CultureInfo.InvariantCulture, "Write failed (0x{0:X8})", writeError.HResult)
                    : string.Format(CultureInfo.InvariantCulture, "Write failed ({0})", status);
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Write [A001/1001] ANC failed: {0}",
                    writeError != null ? writeError.Message : status.ToString()));
                NotifyStatusChanged();
                return;
            }

            NotifyStatusChanged();
            StartAncWatchdog(token);
        }

        private async void StartAncWatchdog(int token)
        {
            await Task.Delay(AncConfirmTimeoutMs);
            if (ancConfirmToken != token || !IsGattReady || PendingAncMode == QcyAncMode.Unknown)
            {
                return;
            }

            if (pendingAncEchoedState != null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "ANC confirm timeout ({0}s): echo received [{1}], no 0x28 result; re-reading A001/1002",
                    AncConfirmTimeoutMs / 1000,
                    pendingAncEchoedState.TripletHex));
                AncStatusText = "Echoed only (syncing state...)";
                PendingAncMode = QcyAncMode.Unknown;
                pendingAncEchoedState = null;
                NotifyStatusChanged();
                await ReadNotifyStateAsync();
            }
            else
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "ANC confirm timeout ({0}s): no echo or 0x28 result received",
                    AncConfirmTimeoutMs / 1000));
                AncStatusText = "No response (timeout)";
                PendingAncMode = QcyAncMode.Unknown;
                NotifyStatusChanged();
            }
        }

        public async Task SendEqPresetAsync(QcyEqPreset preset)
        {
            EqErrorText = null;

            if (!IsGattReady || activeService == null)
            {
                AppendLog("Cannot send EQ preset: A001 is not ready");
                EqErrorText = "A001 service is not connected.";
                NotifyStatusChanged();
                return;
            }

            if (!backupStore.HasCompleteBackup)
            {
                AppendLog("Refusing EQ write: initial 000B/000D backup not yet saved");
                EqStatusText = "Waiting for 000B/000D backup";
                EqErrorText = "Initial 000B and 000D backup must be saved before sending EQ.";
                NotifyStatusChanged();
                return;
            }

            if (commandCharacteristic == null)
            {
                AppendLog("Cannot send EQ preset: A001/1001 (Command) not found");
                EqStatusText = "Missing A001/1001";
                EqErrorText = "Characteristic A001/1001 (Command) was not found.";
                NotifyStatusChanged();
                return;
            }

            byte[] frame = QcyEqPresets.WriteFrameForPreset(preset);
            if (frame == null || frame.Length != QcyEqPresets.EqFrameLength)
            {
                int len = frame != null ? frame.Length : 0;
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Refusing EQ write: frame validation failed (len={0}, expected 147)",
                    len));
                EqStatusText = "Invalid 0x22 frame";
                EqErrorText = "Generated 0x22 EQ frame did not validate as 147 bytes.";
                NotifyStatusChanged();
                return;
            }

            if ((commandCharacteristic.CharacteristicProperties & GattCharacteristicProperties.WriteWithoutResponse) == 0)
            {
                AppendLog("Refusing EQ write: A001/1001 does not advertise WriteWithoutResponse");
                EqStatusText = "Unsupported write type";
                EqErrorText = "Characteristic A001/1001 does not advertise WriteWithoutResponse.";
                NotifyStatusChanged();
                return;
            }

            string name = QcyEqPresets.DisplayNameForPreset(preset);
            byte presetId = QcyEqPresets.PresetIdForPreset(preset);

            IsEqWriteInProgress = true;
            EqStatusText = string.Format(CultureInfo.InvariantCulture, "Sending {0} (147B)...", name);
            NotifyStatusChanged();

            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "Write [A001/1001] EQ {0} (id=0x{1:X2}, 147 bytes, unsplit) -> raw=[{2}]",
                name,
                presetId,
                QcyProtocolConstants.ToHexString(frame)));

            GattCommunicationStatus status = GattCommunicationStatus.Unreachable;
            Exception writeException = null;
            try
            {
                IBuffer buffer = CryptographicBuffer.CreateFromByteArray(frame);
                status = await commandCharacteristic.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
            }
            catch (Exception ex)
            {
                writeException = ex;
            }
            finally
            {
                IsEqWriteInProgress = false;
            }

            if (writeException != null)
            {
                string errMsg = string.Format(
                    CultureInfo.InvariantCulture,
                    "Windows RT rejected the 147-byte WriteWithoutResponse EQ frame (likely ATT MTU limit): 0x{0:X8} - {1}",
                    writeException.HResult,
                    writeException.Message);
                AppendLog("EQ write FAILED: " + errMsg);
                EqErrorText = errMsg;
                EqStatusText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Failed (0x{0:X8}): ATT MTU / write error",
                    writeException.HResult);
                NotifyStatusChanged();
                return;
            }

            if (status != GattCommunicationStatus.Success)
            {
                string errMsg = string.Format(
                    CultureInfo.InvariantCulture,
                    "147-byte EQ WriteWithoutResponse returned status '{0}' (possible Windows RT ATT MTU limit or link drop).",
                    status);
                AppendLog("EQ write FAILED: " + errMsg);
                EqErrorText = errMsg;
                EqStatusText = string.Format(CultureInfo.InvariantCulture, "Write failed ({0})", status);
                NotifyStatusChanged();
                return;
            }

            HasSentEqPreset = true;
            LastSentEqPreset = preset;
            ApplicationData.Current.LocalSettings.Values[LastSentEqPresetSettingsKey] = (int)preset;

            EqErrorText = null;
            EqStatusText = BuildLastSentEqStatusText();
            NotifyStatusChanged();
        }

        public async Task SetTouchSlotAsync(QcyTouchSlot slot, QcyTouchAction action)
        {
            if (!IsGattReady || activeService == null)
            {
                AppendLog("Cannot set touch control: A001 is not ready");
                return;
            }

            if (!backupStore.HasCompleteBackup)
            {
                AppendLog("Refusing touch write: initial 000B/000D backup not yet saved");
                TouchStatusText = "Waiting for 000B/000D backup";
                NotifyStatusChanged();
                return;
            }

            if (IsTouchWriteInProgress)
            {
                AppendLog("Touch write already in progress; ignoring tap");
                return;
            }

            if (!QcyTouchControls.IsWritableSlot((byte)slot))
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Refusing touch write: slot 0x{0:X2} is outside writable range 0x01..0x06",
                    (byte)slot));
                return;
            }

            if (!QcyTouchControls.IsAllowedPickerAction((byte)action))
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Refusing touch write: action 0x{0:X2} is outside allowed range 0x00..0x06",
                    (byte)action));
                return;
            }

            if (keyFuncCharacteristic == null ||
                (keyFuncCharacteristic.CharacteristicProperties & GattCharacteristicProperties.WriteWithoutResponse) == 0 ||
                (keyFuncCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("Refusing touch write: A001/000D missing Read/WriteWithoutResponse");
                TouchStatusText = "A001/000D unavailable";
                NotifyStatusChanged();
                return;
            }

            byte[] payload = QcyTouchControls.WritePayloadForSlot((byte)slot, (byte)action);
            if (payload == null || payload.Length != 2)
            {
                AppendLog("Refusing touch write: invalid 2-byte payload");
                return;
            }

            string slotName = QcyTouchControls.DisplayNameForSlot(slot);
            string actionName = QcyTouchControls.DisplayNameForActionByte((byte)action);

            IsTouchWriteInProgress = true;
            touchStage = TouchStage.WaitingSingleReadBack;
            pendingTouchSlot = slot;
            pendingTouchAction = action;
            touchOperationToken += 1;
            int token = touchOperationToken;
            TouchStatusText = string.Format(CultureInfo.InvariantCulture, "Writing {0}...", slotName);
            NotifyStatusChanged();

            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "Write [A001/000D] {0} (0x{1:X2}) -> {2} (0x{3:X2}) | raw=[{4}] (2 bytes, no frame)",
                slotName,
                (byte)slot,
                actionName,
                (byte)action,
                QcyProtocolConstants.ToHexString(payload)));

            GattCommunicationStatus status = GattCommunicationStatus.Unreachable;
            Exception writeError = null;
            try
            {
                IBuffer buffer = CryptographicBuffer.CreateFromByteArray(payload);
                status = await keyFuncCharacteristic.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
            }
            catch (Exception ex)
            {
                writeError = ex;
            }

            if (writeError != null || status != GattCommunicationStatus.Success)
            {
                if (touchOperationToken == token)
                {
                    IsTouchWriteInProgress = false;
                    touchStage = TouchStage.Idle;
                    TouchStatusText = writeError != null
                        ? string.Format(CultureInfo.InvariantCulture, "Write failed: {0}", writeError.Message)
                        : string.Format(CultureInfo.InvariantCulture, "Write failed ({0})", status);
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Write error on A001/000D: {0}",
                        writeError != null ? writeError.Message : status.ToString()));
                    NotifyStatusChanged();
                }
                return;
            }

            await Task.Delay(TouchPostWriteReadDelayMs);

            if (touchOperationToken != token || touchStage != TouchStage.WaitingSingleReadBack)
            {
                return;
            }

            if (!IsGattReady || keyFuncCharacteristic == null)
            {
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;
                TouchStatusText = "Disconnected before read-back";
                NotifyStatusChanged();
                return;
            }

            AppendLog("Touch [A001/000D] reading 20-byte table back after write...");
            bool readOk = await ReadTouchTableAsync(TouchStage.WaitingSingleReadBack);
            if (!readOk && touchOperationToken == token)
            {
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;
                TouchStatusText = "Read-back error (tap Refresh)";
                NotifyStatusChanged();
            }
        }

        public async Task RestoreTouchBackupAsync()
        {
            if (!IsGattReady || activeService == null)
            {
                AppendLog("Cannot restore touch backup: A001 is not ready");
                return;
            }

            if (backupStore.SavedTouchData == null)
            {
                AppendLog("Cannot restore touch backup: no saved 000D backup found");
                TouchStatusText = "No saved 000D backup";
                NotifyStatusChanged();
                return;
            }

            if (IsTouchWriteInProgress)
            {
                AppendLog("Touch write already in progress; ignoring restore");
                return;
            }

            if (keyFuncCharacteristic == null ||
                (keyFuncCharacteristic.CharacteristicProperties & GattCharacteristicProperties.WriteWithoutResponse) == 0 ||
                (keyFuncCharacteristic.CharacteristicProperties & GattCharacteristicProperties.Read) == 0)
            {
                AppendLog("Cannot restore touch backup: A001/000D missing Read/WriteWithoutResponse");
                TouchStatusText = "A001/000D unavailable";
                NotifyStatusChanged();
                return;
            }

            IList<byte[]> payloads = QcyTouchControls.RestorePayloadsFromBackupData(backupStore.SavedTouchData);
            if (payloads.Count != 6)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Refusing touch restore: expected 6 slots (0x01..0x06) in backup, found {0}",
                    payloads.Count));
                TouchStatusText = "Invalid 000D backup";
                NotifyStatusChanged();
                return;
            }

            IsTouchWriteInProgress = true;
            touchStage = TouchStage.RestoringBackup;
            touchOperationToken += 1;
            int token = touchOperationToken;

            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "Touch Restore Backup: writing 6 slots (0x01..0x06 only) from saved backup [{0}]",
                QcyProtocolConstants.ToHexString(backupStore.SavedTouchData)));

            for (int idx = 0; idx < payloads.Count; idx++)
            {
                if (touchOperationToken != token || touchStage != TouchStage.RestoringBackup)
                {
                    return;
                }

                if (!IsGattReady || keyFuncCharacteristic == null)
                {
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Touch Restore Backup aborted at {0}/{1}: peripheral disconnected",
                        idx + 1,
                        payloads.Count));
                    IsTouchWriteInProgress = false;
                    touchStage = TouchStage.Idle;
                    TouchStatusText = "Restore aborted (disconnected)";
                    NotifyStatusChanged();
                    return;
                }

                byte[] payload = payloads[idx];
                byte slotByte = payload[0];
                byte actionByte = payload[1];
                string slotName = QcyTouchControls.DisplayNameForSlot((QcyTouchSlot)slotByte);
                string actionName = QcyTouchControls.DisplayNameForActionByte(actionByte);

                TouchStatusText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Restoring backup ({0}/{1})...",
                    idx + 1,
                    payloads.Count);
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Write [A001/000D] Restore {0}/{1} {2} (0x{3:X2}) -> {4} (0x{5:X2}) | raw=[{6}]",
                    idx + 1,
                    payloads.Count,
                    slotName,
                    slotByte,
                    actionName,
                    actionByte,
                    QcyProtocolConstants.ToHexString(payload)));
                NotifyStatusChanged();

                GattCommunicationStatus status = GattCommunicationStatus.Unreachable;
                Exception writeError = null;
                try
                {
                    IBuffer buffer = CryptographicBuffer.CreateFromByteArray(payload);
                    status = await keyFuncCharacteristic.WriteValueAsync(buffer, GattWriteOption.WriteWithoutResponse);
                }
                catch (Exception ex)
                {
                    writeError = ex;
                }

                if (writeError != null || status != GattCommunicationStatus.Success)
                {
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Touch Restore Backup failed at {0}/{1}: {2}",
                        idx + 1,
                        payloads.Count,
                        writeError != null ? writeError.Message : status.ToString()));
                    IsTouchWriteInProgress = false;
                    touchStage = TouchStage.Idle;
                    TouchStatusText = "Restore write failed";
                    NotifyStatusChanged();
                    return;
                }

                if (idx < payloads.Count - 1)
                {
                    await Task.Delay(TouchRestoreStepDelayMs);
                }
            }

            await Task.Delay(TouchRestoreStepDelayMs + 100);

            if (touchOperationToken != token || touchStage != TouchStage.RestoringBackup)
            {
                return;
            }

            if (!IsGattReady || keyFuncCharacteristic == null)
            {
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;
                TouchStatusText = "Restore read-back disconnected";
                NotifyStatusChanged();
                return;
            }

            touchStage = TouchStage.WaitingRestoreReadBack;
            TouchStatusText = "Reading back 000D...";
            AppendLog("Touch Restore Backup: reading 20-byte A001/000D table back...");
            NotifyStatusChanged();

            bool readOk = await ReadTouchTableAsync(TouchStage.WaitingRestoreReadBack);
            if (!readOk && touchOperationToken == token)
            {
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;
                TouchStatusText = "Restore read-back error (tap Refresh)";
                NotifyStatusChanged();
            }
        }

        public void ClearLog()
        {
            logBuffer.Clear();
            AppendLog("Log cleared");
        }

        private async void OnCharacteristicValueChanged(
            GattCharacteristic sender,
            GattValueChangedEventArgs args)
        {
            byte[] data = BufferToBytes(args.CharacteristicValue);
            Guid charUuid = sender.Uuid;

            await dispatcher.RunAsync(CoreDispatcherPriority.Normal, delegate
            {
                if (QcyProtocolConstants.GuidMatchesShortCode(charUuid, QcyProtocolConstants.CharShortBattery))
                {
                    QcyBatteryStatus status = QcyBatteryStatus.FromData(data);
                    BatteryStatus = status;
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Battery [A001/0008 notify] {0}",
                        status.LogSummary()));
                    NotifyStatusChanged();
                }
                else if (QcyProtocolConstants.GuidMatchesShortCode(charUuid, QcyProtocolConstants.CharShortNotify))
                {
                    HandleNotifyCharacteristicValue(data, false);
                }
                else
                {
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "Notify [A001/{0}] raw=[{1}] ({2} bytes)",
                        QcyProtocolConstants.FormatGuid(charUuid),
                        QcyProtocolConstants.ToHexString(data),
                        data.Length));
                }
            });
        }

        private void HandleNotifyCharacteristicValue(byte[] value, bool isReadReply)
        {
            string source = isReadReply ? "read" : "notify";
            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "Reply [A001/1002 {0}] raw=[{1}] ({2} bytes)",
                source,
                QcyProtocolConstants.ToHexString(value),
                value.Length));

            string parseError;
            IList<QcyFrameBlock> blocks = QcyFrameCodec.ParseFrame(value, out parseError);
            if (blocks == null)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "  [A001/1002 parse error] {0}",
                    !string.IsNullOrEmpty(parseError) ? parseError : "unknown"));
                return;
            }

            for (int i = 0; i < blocks.Count; i++)
            {
                QcyFrameBlock block = blocks[i];
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "  TLV op=0x{0:X2} len={1} data=[{2}]",
                    block.Opcode,
                    block.Params.Length,
                    QcyProtocolConstants.ToHexString(block.Params)));

                if (block.Opcode == QcyProtocolConstants.OpcodeAncSetting && block.Params.Length >= 3)
                {
                    QcyAncState decoded = QcyAncState.FromTriplet(
                        block.Params[0],
                        block.Params[1],
                        block.Params[2]);

                    if (isReadReply || PendingAncMode == QcyAncMode.Unknown)
                    {
                        AncState = decoded;
                        AncStatusText = decoded.SceneDescription;
                        AppendLog(string.Format(
                            CultureInfo.InvariantCulture,
                            "  Active ANC [0x17]: {0} [{1}]",
                            decoded.SceneDescription,
                            decoded.TripletHex));
                    }
                    else
                    {
                        pendingAncEchoedState = decoded;
                        AncStatusText = string.Format(
                            CultureInfo.InvariantCulture,
                            "Echoed {0}, waiting confirm...",
                            decoded.SceneDescription);
                        AppendLog(string.Format(
                            CultureInfo.InvariantCulture,
                            "  ANC echo [0x17]: {0} [{1}] (waiting for 0x28)",
                            decoded.SceneDescription,
                            decoded.TripletHex));
                    }
                }
                else if (block.Opcode == QcyProtocolConstants.OpcodeAncResult && block.Params.Length >= 1)
                {
                    byte applied = block.Params[0];
                    AppendLog(string.Format(
                        CultureInfo.InvariantCulture,
                        "  ANC result [0x28]: 0x{0:X2} ({1})",
                        applied,
                        applied == 0x01 ? "APPLIED" : "NOT APPLIED"));

                    ancConfirmToken += 1;
                    if (applied == 0x01)
                    {
                        QcyAncState confirmed = pendingAncEchoedState;
                        if (confirmed == null && PendingAncMode != QcyAncMode.Unknown)
                        {
                            confirmed = QcyAncState.DefaultStateForTopLevelMode(PendingAncMode);
                        }
                        if (confirmed != null)
                        {
                            AncState = confirmed;
                        }
                        PendingAncMode = QcyAncMode.Unknown;
                        pendingAncEchoedState = null;
                        AncStatusText = (AncState != null)
                            ? string.Format(CultureInfo.InvariantCulture, "Applied: {0}", AncState.SceneDescription)
                            : "Applied";
                    }
                    else
                    {
                        PendingAncMode = QcyAncMode.Unknown;
                        pendingAncEchoedState = null;
                        AncStatusText = string.Format(
                            CultureInfo.InvariantCulture,
                            "Rejected (0x{0:X2})",
                            applied);
                    }
                }
            }

            NotifyStatusChanged();
        }

        private async Task HandleEqCharacteristicValueAsync(byte[] value)
        {
            CurrentEq000BData = value;

            string deviceId = ActiveDevice != null ? ActiveDevice.Id : string.Empty;
            bool newlySaved = await backupStore.SaveInitialEqDataIfNeededAsync(value, deviceId);
            if (newlySaved)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Backup SAVED initial A001/000B ({0} bytes) to {1}",
                    value.Length,
                    backupStore.JsonFilePath));
            }

            AppendLog(string.Format(
                CultureInfo.InvariantCulture,
                "EQ [A001/000B read] raw=[{0}] ({1} bytes)",
                QcyProtocolConstants.ToHexString(value),
                value.Length));

            if (backupStore.HasCompleteBackup)
            {
                EqStatusText = BuildLastSentEqStatusText();
            }
            NotifyStatusChanged();
        }

        private async Task HandleTouchCharacteristicValueAsync(byte[] value, TouchStage stage)
        {
            CurrentTouch000DData = value;
            TouchControlMap = QcyTouchControlMap.FromData(value);
            LastTouchTableHex = QcyProtocolConstants.ToHexString(value);

            string deviceId = ActiveDevice != null ? ActiveDevice.Id : string.Empty;
            bool newlySaved = await backupStore.SaveInitialTouchDataIfNeededAsync(value, deviceId);
            if (newlySaved)
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Backup SAVED initial A001/000D ({0} bytes) to {1}",
                    value.Length,
                    backupStore.JsonFilePath));
            }

            if (backupStore.HasCompleteBackup)
            {
                EqStatusText = BuildLastSentEqStatusText();
            }

            if (stage == TouchStage.WaitingSingleReadBack)
            {
                touchOperationToken += 1;
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;

                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Touch [A001/000D read-back after write] raw=[{0}] ({1} bytes)",
                    LastTouchTableHex,
                    value.Length));
                AppendLog("  Decoded: " + TouchControlMap.DecodedLogSummary());

                bool verified = TouchControlMap.HasActionForSlot(pendingTouchSlot) &&
                                TouchControlMap.ActionByteForSlot(pendingTouchSlot) == (byte)pendingTouchAction;
                string slotName = QcyTouchControls.DisplayNameForSlot(pendingTouchSlot);
                string actionName = QcyTouchControls.DisplayNameForActionByte((byte)pendingTouchAction);
                TouchStatusText = verified
                    ? string.Format(CultureInfo.InvariantCulture, "Verified: {0} -> {1}", slotName, actionName)
                    : "Read-back mismatch (check log)";
            }
            else if (stage == TouchStage.WaitingRestoreReadBack)
            {
                touchOperationToken += 1;
                IsTouchWriteInProgress = false;
                touchStage = TouchStage.Idle;

                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Touch [A001/000D read-back after restore] raw=[{0}] ({1} bytes)",
                    LastTouchTableHex,
                    value.Length));
                AppendLog("  Decoded: " + TouchControlMap.DecodedLogSummary());

                QcyTouchControlMap backupMap = QcyTouchControlMap.FromData(backupStore.SavedTouchData);
                bool slotsMatch = true;
                QcyTouchSlot[] slots = QcyTouchControls.AllWritableSlots();
                for (int i = 0; i < slots.Length; i++)
                {
                    QcyTouchSlot slot = slots[i];
                    if (!backupMap.HasActionForSlot(slot) ||
                        !TouchControlMap.HasActionForSlot(slot) ||
                        backupMap.ActionByteForSlot(slot) != TouchControlMap.ActionByteForSlot(slot))
                    {
                        slotsMatch = false;
                        break;
                    }
                }

                bool full20Match = ByteArraysEqual(value, backupStore.SavedTouchData);
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "  Restore verify: slots01-06={0} full20B={1}",
                    slotsMatch ? "MATCH" : "DIFF",
                    full20Match ? "MATCH" : "DIFF"));
                TouchStatusText = slotsMatch ? "Backup restored & verified" : "Restore differs (check log)";
            }
            else
            {
                AppendLog(string.Format(
                    CultureInfo.InvariantCulture,
                    "Touch [A001/000D read] raw=[{0}] ({1} bytes)",
                    LastTouchTableHex,
                    value.Length));
                AppendLog("  Decoded: " + TouchControlMap.DecodedLogSummary());
                if (!IsTouchWriteInProgress)
                {
                    TouchStatusText = "Synced (read-only)";
                }
            }

            NotifyStatusChanged();
        }

        private void ClearSessionState()
        {
            IsDiscoveringGatt = false;
            IsGattReady = false;
            a001Characteristics.Clear();
            BatteryStatus = null;
            FirmwareVersion = null;
            AncState = null;
            PendingAncMode = QcyAncMode.Unknown;
            pendingAncEchoedState = null;
            AncStatusText = "--";
            ancConfirmToken += 1;

            CurrentEq000BData = null;
            CurrentTouch000DData = null;
            IsEqWriteInProgress = false;
            EqErrorText = null;
            EqStatusText = BuildLastSentEqStatusText();

            TouchControlMap = null;
            IsTouchWriteInProgress = false;
            touchStage = TouchStage.Idle;
            touchOperationToken += 1;
            TouchStatusText = "--";
            LastTouchTableHex = null;

            commandCharacteristic = null;
            notifyCharacteristic = null;
            versionCharacteristic = null;
            batteryCharacteristic = null;
            eqCharacteristic = null;
            keyFuncCharacteristic = null;
        }

        private void LoadSavedEqPresetSetting()
        {
            object raw;
            if (ApplicationData.Current.LocalSettings.Values.TryGetValue(LastSentEqPresetSettingsKey, out raw) &&
                raw is int)
            {
                int val = (int)raw;
                if (val >= 0 && val < (int)QcyEqPreset.Count)
                {
                    HasSentEqPreset = true;
                    LastSentEqPreset = (QcyEqPreset)val;
                }
            }
        }

        private string BuildLastSentEqStatusText()
        {
            if (HasSentEqPreset)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} (last sent)",
                    QcyEqPresets.DisplayNameForPreset(LastSentEqPreset));
            }
            return backupStore.HasCompleteBackup ? "Ready (backup saved)" : "Waiting for backup";
        }

        private static byte[] BufferToBytes(IBuffer buffer)
        {
            if (buffer == null || buffer.Length == 0)
            {
                return new byte[0];
            }
            byte[] bytes;
            CryptographicBuffer.CopyToByteArray(buffer, out bytes);
            return bytes ?? new byte[0];
        }

        private static bool ByteArraysEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        private void AppendLog(string message)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            string line = string.Format(CultureInfo.InvariantCulture, "[{0}] {1}\r\n", stamp, message);
            logBuffer.Append(line);

            string snapshot = logBuffer.ToString();
            PersistLogAsync(snapshot);

            EventHandler handler = LogUpdated;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private async void PersistLogAsync(string fullText)
        {
            await logWriteLock.WaitAsync();
            try
            {
                StorageFile file = await ApplicationData.Current.LocalFolder.CreateFileAsync(
                    LogFileName,
                    CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(file, fullText);
            }
            catch (Exception)
            {
            }
            finally
            {
                logWriteLock.Release();
            }
        }

        private void NotifyPairedDevicesChanged()
        {
            EventHandler handler = PairedDevicesChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void NotifyActiveDeviceChanged()
        {
            EventHandler handler = ActiveDeviceChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void NotifyStatusChanged()
        {
            EventHandler handler = StatusChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
