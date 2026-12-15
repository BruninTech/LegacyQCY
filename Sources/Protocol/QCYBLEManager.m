#import "QCYBLEManager.h"
#import "QCYFrameCodec.h"
#import "QCYProtocolConstants.h"
#import "../App/QCYStartupLog.h"

static NSTimeInterval const QCYConnectWatchdogTimeout = 8.0;
static NSTimeInterval const QCYANCConfirmTimeout = 10.0;
static NSTimeInterval const QCYTouchPostWriteReadDelay = 0.30;
static NSTimeInterval const QCYTouchRestoreStepDelay = 0.25;
static NSTimeInterval const QCYTouchReadTimeout = 3.0;

static NSString * const QCYLastSentEQPresetDefaultsKey = @"com.brunintech.qcyos7.lastSentEQPreset";

typedef NS_ENUM(NSInteger, QCYTouchStage) {
    QCYTouchStageIdle = 0,
    QCYTouchStageWaitingSingleReadBack,
    QCYTouchStageRestoringBackup,
    QCYTouchStageWaitingRestoreReadBack
};

@interface QCYBLEManager ()

@property (strong, nonatomic) CBCentralManager *centralManager;
@property (assign, nonatomic, readwrite) NSInteger centralState;
@property (assign, nonatomic, readwrite, getter=isScanning) BOOL scanning;
@property (strong, nonatomic, readwrite) QCYDiscoveredDevice *activeDevice;
@property (assign, nonatomic, readwrite) BOOL isDiscoveringGATT;
@property (assign, nonatomic, readwrite) BOOL isGATTReady;
@property (assign, nonatomic, readwrite) BOOL isRetryingConnection;
@property (assign, nonatomic, readwrite) NSUInteger connectRetryCount;
@property (assign, nonatomic, readwrite) NSUInteger maxConnectRetries;
@property (copy, nonatomic, readwrite) NSString *connectionStatusText;

@property (strong, nonatomic) NSMutableDictionary *devicesByIdentifier;
@property (strong, nonatomic) NSMutableArray *connectedList;
@property (strong, nonatomic) NSMutableArray *qcyScanList;
@property (copy, nonatomic, readwrite) NSArray *a001Characteristics;
@property (strong, nonatomic, readwrite) QCYBatteryStatus *batteryStatus;
@property (strong, nonatomic, readwrite) QCYFirmwareVersion *firmwareVersion;
@property (strong, nonatomic, readwrite) QCYANCState *ancState;
@property (assign, nonatomic, readwrite) QCYANCMode pendingANCMode;
@property (strong, nonatomic) QCYANCState *pendingANCEchoedState;
@property (copy, nonatomic, readwrite) NSString *ancStatusText;

@property (strong, nonatomic, readwrite) QCYBackupStore *backupStore;
@property (copy, nonatomic, readwrite) NSData *currentEQ000BData;
@property (copy, nonatomic, readwrite) NSData *currentTouch000DData;
@property (assign, nonatomic, readwrite) BOOL isEQWriteInProgress;
@property (assign, nonatomic, readwrite) BOOL hasSentEQPreset;
@property (assign, nonatomic, readwrite) QCYEQPreset lastSentEQPreset;
@property (copy, nonatomic, readwrite) NSString *eqStatusText;

@property (strong, nonatomic, readwrite) QCYTouchControlMap *touchControlMap;
@property (assign, nonatomic, readwrite) BOOL isTouchWriteInProgress;
@property (copy, nonatomic, readwrite) NSString *touchStatusText;
@property (copy, nonatomic, readwrite) NSString *lastTouchTableHex;
@property (assign, nonatomic) QCYTouchStage touchStage;
@property (assign, nonatomic) NSUInteger touchOperationToken;
@property (assign, nonatomic) QCYTouchSlot pendingTouchSlot;
@property (assign, nonatomic) QCYTouchAction pendingTouchAction;

@property (strong, nonatomic) CBCharacteristic *commandCharacteristic;
@property (strong, nonatomic) CBCharacteristic *notifyCharacteristic;
@property (strong, nonatomic) CBCharacteristic *versionCharacteristic;
@property (strong, nonatomic) CBCharacteristic *batteryCharacteristic;
@property (strong, nonatomic) CBCharacteristic *eqCharacteristic;
@property (strong, nonatomic) CBCharacteristic *keyFuncCharacteristic;

@property (strong, nonatomic) NSMutableString *logBuffer;
@property (strong, nonatomic) NSDateFormatter *timestampFormatter;
@property (assign, nonatomic) BOOL didInitialPowerOnCheck;
@property (assign, nonatomic) BOOL userInitiatedDisconnect;
@property (assign, nonatomic) NSUInteger connectAttemptToken;
@property (assign, nonatomic) NSUInteger ancConfirmToken;
@property (assign, nonatomic) NSUInteger pendingBatteryReadCount;
@property (assign, nonatomic) NSUInteger pendingNotifyReadCount;

@end

@implementation QCYBLEManager

- (instancetype)init {
    self = [super init];
    if (self) {
        _devicesByIdentifier = [NSMutableDictionary dictionary];
        _connectedList = [NSMutableArray array];
        _qcyScanList = [NSMutableArray array];
        _a001Characteristics = @[];
        _logBuffer = [NSMutableString string];
        QCYStartupLog("QCYBLEManager init: creating QCYBackupStore");
        _backupStore = [[QCYBackupStore alloc] init];
        QCYStartupLog("QCYBLEManager init: backupStore ready");

        _timestampFormatter = [[NSDateFormatter alloc] init];
        [_timestampFormatter setLocale:[NSLocale localeWithLocaleIdentifier:@"en_US_POSIX"]];
        [_timestampFormatter setDateFormat:@"HH:mm:ss.SSS"];

        _maxConnectRetries = 3;
        _connectionStatusText = @"Disconnected";
        _ancStatusText = @"--";
        _touchStatusText = @"--";

        NSNumber *savedEQ = [[NSUserDefaults standardUserDefaults] objectForKey:QCYLastSentEQPresetDefaultsKey];
        if ([savedEQ isKindOfClass:[NSNumber class]]) {
            NSInteger presetValue = [savedEQ integerValue];
            if (presetValue >= 0 && presetValue < QCYEQPresetCount) {
                _hasSentEQPreset = YES;
                _lastSentEQPreset = (QCYEQPreset)presetValue;
            }
        }
        _eqStatusText = [self lastSentEQStatusText];

        _centralState = CBCentralManagerStateUnknown;
        QCYStartupLog("QCYBLEManager init: creating CBCentralManager");
        _centralManager = [[CBCentralManager alloc] initWithDelegate:self queue:nil];

        [self appendLog:@"QCYBLEManager initialized (iOS 7 CoreBluetooth, QCY-only)"];
        if (_backupStore.hasCompleteBackup) {
            [self appendLog:@"Existing initial backup found at %@ (000B=%luB, 000D=%luB)",
             _backupStore.backupTextFilePath,
             (unsigned long)_backupStore.savedEQData.length,
             (unsigned long)_backupStore.savedTouchData.length];
        }
        QCYStartupLog("QCYBLEManager init: complete");
    }
    return self;
}

#pragma mark - Accessors

- (NSArray *)connectedSystemDevices {
    return [self.connectedList copy];
}

- (NSArray *)qcyScannedDevices {
    return [self.qcyScanList copy];
}

- (NSString *)logText {
    return [self.logBuffer copy];
}

#pragma mark - Logging

- (NSString *)logFilePath {
    NSArray *paths = NSSearchPathForDirectoriesInDomains(NSDocumentDirectory, NSUserDomainMask, YES);
    NSString *docsDir = (paths.count > 0) ? paths[0] : NSTemporaryDirectory();
    return [docsDir stringByAppendingPathComponent:@"ble-scan-log.txt"];
}

- (void)appendLog:(NSString *)format, ... {
    va_list args;
    va_start(args, format);
    NSString *message = [[NSString alloc] initWithFormat:format arguments:args];
    va_end(args);

    NSString *stamp = [self.timestampFormatter stringFromDate:[NSDate date]];
    NSString *line = [NSString stringWithFormat:@"[%@] %@\n", stamp, message];
    [self.logBuffer appendString:line];

    [self.logBuffer writeToFile:[self logFilePath]
                     atomically:YES
                       encoding:NSUTF8StringEncoding
                          error:nil];

    if ([self.delegate respondsToSelector:@selector(bleManagerDidUpdateLog:)]) {
        [self.delegate bleManagerDidUpdateLog:self];
    }
}

- (void)clearLog {
    [self.logBuffer setString:@""];
    [self appendLog:@"Log cleared"];
}

#pragma mark - Device Store & Notifications

- (QCYDiscoveredDevice *)deviceForPeripheral:(CBPeripheral *)peripheral {
    NSString *key = peripheral.identifier ? [peripheral.identifier UUIDString] : [NSString stringWithFormat:@"%p", peripheral];
    QCYDiscoveredDevice *device = self.devicesByIdentifier[key];
    if (!device) {
        device = [[QCYDiscoveredDevice alloc] initWithPeripheral:peripheral];
        self.devicesByIdentifier[key] = device;
    } else {
        device.peripheral = peripheral;
        if (peripheral.name.length > 0 && [device.name isEqualToString:@"<Unnamed>"]) {
            device.name = peripheral.name;
        }
    }
    return device;
}

- (void)notifyDevicesUpdated {
    if ([self.delegate respondsToSelector:@selector(bleManagerDidUpdateDevices:)]) {
        [self.delegate bleManagerDidUpdateDevices:self];
    }
}

- (void)notifyActiveDeviceUpdated {
    if ([self.delegate respondsToSelector:@selector(bleManagerDidUpdateActiveDevice:)]) {
        [self.delegate bleManagerDidUpdateActiveDevice:self];
    }
}

- (void)notifyStatusUpdated {
    if ([self.delegate respondsToSelector:@selector(bleManagerDidUpdateStatus:)]) {
        [self.delegate bleManagerDidUpdateStatus:self];
    }
}

- (NSString *)lastSentEQStatusText {
    if (self.hasSentEQPreset) {
        return [NSString stringWithFormat:@"%@ (last sent)",
                [QCYEQPresets displayNameForPreset:self.lastSentEQPreset]];
    }
    return self.backupStore.hasCompleteBackup ? @"Ready (backup saved)" : @"Waiting for backup";
}

- (void)clearSessionState {
    self.isDiscoveringGATT = NO;
    self.isGATTReady = NO;
    self.a001Characteristics = @[];
    self.batteryStatus = nil;
    self.firmwareVersion = nil;
    self.ancState = nil;
    self.pendingANCMode = QCYANCModeUnknown;
    self.pendingANCEchoedState = nil;
    self.ancStatusText = @"--";
    self.ancConfirmToken += 1;

    self.currentEQ000BData = nil;
    self.currentTouch000DData = nil;
    self.isEQWriteInProgress = NO;
    self.eqStatusText = [self lastSentEQStatusText];

    self.touchControlMap = nil;
    self.isTouchWriteInProgress = NO;
    self.touchStage = QCYTouchStageIdle;
    self.touchOperationToken += 1;
    self.touchStatusText = @"--";
    self.lastTouchTableHex = nil;

    self.pendingBatteryReadCount = 0;
    self.pendingNotifyReadCount = 0;
    self.commandCharacteristic = nil;
    self.notifyCharacteristic = nil;
    self.versionCharacteristic = nil;
    self.batteryCharacteristic = nil;
    self.eqCharacteristic = nil;
    self.keyFuncCharacteristic = nil;
}

#pragma mark - Public Actions

- (void)refreshConnectedPeripherals {
    if (self.centralState != CBCentralManagerStatePoweredOn) {
        [self appendLog:@"retrieveConnected skipped: Bluetooth state is %@", QCYCentralStateDescription(self.centralState)];
        return;
    }

    NSArray *uuidStrings = QCYRetrieveConnectedServiceUUIDStrings();
    NSMutableArray *cbuuids = [NSMutableArray arrayWithCapacity:uuidStrings.count];
    for (NSString *str in uuidStrings) {
        [cbuuids addObject:[CBUUID UUIDWithString:str]];
    }

    [self appendLog:@"Calling retrieveConnectedPeripheralsWithServices: [%@]",
     [uuidStrings componentsJoinedByString:@", "]];

    NSArray *peripherals = [self.centralManager retrieveConnectedPeripheralsWithServices:cbuuids];
    [self.connectedList removeAllObjects];

    [self appendLog:@"retrieveConnectedPeripheralsWithServices returned %lu peripheral(s)",
     (unsigned long)peripherals.count];

    for (CBPeripheral *peripheral in peripherals) {
        QCYDiscoveredDevice *device = [self deviceForPeripheral:peripheral];
        [device markAsRetrieveConnected];
        if (![self.connectedList containsObject:device]) {
            [self.connectedList addObject:device];
        }
        [self appendLog:@"  [Connected] name=\"%@\" id=%@ state=%@",
         device.name,
         device.identifierString,
         QCYPeripheralStateDescription((NSInteger)peripheral.state)];
    }

    [self notifyDevicesUpdated];
}

- (void)startScan {
    if (self.centralState != CBCentralManagerStatePoweredOn) {
        [self appendLog:@"Cannot scan: Bluetooth state is %@", QCYCentralStateDescription(self.centralState)];
        return;
    }

    [self refreshConnectedPeripherals];

    if (self.scanning) {
        [self.centralManager stopScan];
    }

    [self.qcyScanList removeAllObjects];
    [self notifyDevicesUpdated];

    NSDictionary *options = @{ CBCentralManagerScanOptionAllowDuplicatesKey: @NO };
    [self.centralManager scanForPeripheralsWithServices:nil options:options];
    self.scanning = YES;
    [self appendLog:@"Started BLE scan (filtering for QCY earbuds only)"];
    [self notifyDevicesUpdated];
}

- (void)stopScan {
    if (!self.scanning) {
        return;
    }
    [self.centralManager stopScan];
    self.scanning = NO;
    [self appendLog:@"Stopped BLE scan"];
    [self notifyDevicesUpdated];
}

- (void)connectToDevice:(QCYDiscoveredDevice *)device {
    if (!device || !device.peripheral) {
        return;
    }
    if (!device.isQCYMatch) {
        [self appendLog:@"Refusing connection to non-QCY device \"%@\"", device.name];
        return;
    }

    if (self.centralState != CBCentralManagerStatePoweredOn) {
        [self appendLog:@"Cannot connect to \"%@\": Bluetooth state is %@",
         device.name, QCYCentralStateDescription(self.centralState)];
        return;
    }

    if (self.scanning) {
        [self stopScan];
    }

    if (self.activeDevice && self.activeDevice != device &&
        self.activeDevice.peripheral.state != CBPeripheralStateDisconnected) {
        [self appendLog:@"Cancelling previous connection to \"%@\"", self.activeDevice.name];
        self.userInitiatedDisconnect = YES;
        [self.centralManager cancelPeripheralConnection:self.activeDevice.peripheral];
    }

    self.activeDevice = device;
    self.userInitiatedDisconnect = NO;
    self.connectRetryCount = 0;
    self.isRetryingConnection = NO;
    [self clearSessionState];

    [self performConnectAttemptForDevice:device];
}

- (void)performConnectAttemptForDevice:(QCYDiscoveredDevice *)device {
    if (!device || !device.peripheral || self.userInitiatedDisconnect) {
        return;
    }

    self.connectAttemptToken += 1;
    NSUInteger attemptToken = self.connectAttemptToken;

    device.peripheral.delegate = self;
    self.isGATTReady = NO;
    self.isDiscoveringGATT = NO;
    if (self.connectRetryCount == 0) {
        self.connectionStatusText = @"Connecting...";
    } else {
        self.connectionStatusText = [NSString stringWithFormat:@"Retrying (%lu/%lu)...",
                                     (unsigned long)self.connectRetryCount,
                                     (unsigned long)self.maxConnectRetries];
    }

    [self appendLog:@"Connecting to \"%@\" (id=%@, attempt %lu/%lu)...",
     device.name,
     device.identifierString,
     (unsigned long)(self.connectRetryCount + 1),
     (unsigned long)(self.maxConnectRetries + 1)];

    [self.centralManager connectPeripheral:device.peripheral options:nil];
    [self notifyActiveDeviceUpdated];

    __weak typeof(self) weakSelf = self;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(QCYConnectWatchdogTimeout * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        __strong typeof(weakSelf) strongSelf = weakSelf;
        if (!strongSelf) {
            return;
        }
        if (strongSelf.connectAttemptToken != attemptToken ||
            strongSelf.activeDevice != device ||
            strongSelf.userInitiatedDisconnect ||
            strongSelf.isGATTReady) {
            return;
        }
        [strongSelf appendLog:@"Connect/discovery watchdog expired after %.0fs on \"%@\"",
         QCYConnectWatchdogTimeout, device.name];
        [strongSelf.centralManager cancelPeripheralConnection:device.peripheral];
        [strongSelf scheduleRetryOrFailWithReason:@"Timed out waiting for A001 discovery"];
    });
}

- (void)scheduleRetryOrFailWithReason:(NSString *)reason {
    QCYDiscoveredDevice *device = self.activeDevice;
    if (!device || self.userInitiatedDisconnect || self.centralState != CBCentralManagerStatePoweredOn) {
        self.isRetryingConnection = NO;
        self.isDiscoveringGATT = NO;
        self.connectionStatusText = @"Disconnected";
        [self notifyActiveDeviceUpdated];
        return;
    }

    if (self.connectRetryCount < self.maxConnectRetries) {
        self.connectRetryCount += 1;
        self.isRetryingConnection = YES;
        self.isDiscoveringGATT = NO;

        NSTimeInterval delays[] = { 0.6, 1.2, 2.0 };
        NSUInteger idx = self.connectRetryCount - 1;
        NSTimeInterval delay = (idx < 3) ? delays[idx] : 2.0;

        self.connectionStatusText = [NSString stringWithFormat:@"Retrying (%lu/%lu)...",
                                     (unsigned long)self.connectRetryCount,
                                     (unsigned long)self.maxConnectRetries];
        [self appendLog:@"%@ — scheduling retry %lu/%lu in %.1fs",
         reason,
         (unsigned long)self.connectRetryCount,
         (unsigned long)self.maxConnectRetries,
         delay];

        self.connectAttemptToken += 1;
        NSUInteger retryToken = self.connectAttemptToken;
        [self notifyActiveDeviceUpdated];

        __weak typeof(self) weakSelf = self;
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)),
                       dispatch_get_main_queue(), ^{
            __strong typeof(weakSelf) strongSelf = weakSelf;
            if (!strongSelf) {
                return;
            }
            if (strongSelf.connectAttemptToken != retryToken ||
                strongSelf.activeDevice != device ||
                strongSelf.userInitiatedDisconnect) {
                return;
            }
            [strongSelf performConnectAttemptForDevice:device];
        });
    } else {
        self.isRetryingConnection = NO;
        self.isDiscoveringGATT = NO;
        self.connectionStatusText = @"Connection Failed";
        [self appendLog:@"%@ — exhausted %lu retry attempts for \"%@\"",
         reason, (unsigned long)self.maxConnectRetries, device.name];
        [self notifyActiveDeviceUpdated];
    }
}

- (void)disconnectActiveDevice {
    if (!self.activeDevice || !self.activeDevice.peripheral) {
        return;
    }

    self.userInitiatedDisconnect = YES;
    self.connectAttemptToken += 1;
    self.isRetryingConnection = NO;
    self.connectRetryCount = 0;
    self.connectionStatusText = @"Disconnected";

    [self appendLog:@"Disconnecting from \"%@\" (id=%@)...",
     self.activeDevice.name, self.activeDevice.identifierString];
    [self.centralManager cancelPeripheralConnection:self.activeDevice.peripheral];
    [self clearSessionState];
    [self notifyActiveDeviceUpdated];
}

- (void)refreshAllState {
    if (!self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Cannot refresh state: A001 is not ready"];
        return;
    }

    CBPeripheral *peripheral = self.activeDevice.peripheral;
    [self appendLog:@"Reading 0008 (battery), 0007 (firmware), 1002 (state), 000B (EQ), 000D (touch)..."];

    if (self.batteryCharacteristic) {
        self.pendingBatteryReadCount += 1;
        [peripheral readValueForCharacteristic:self.batteryCharacteristic];
    } else {
        [self appendLog:@"  [WARN] Characteristic A001/0008 (Battery) not found"];
    }

    if (self.versionCharacteristic) {
        [peripheral readValueForCharacteristic:self.versionCharacteristic];
    } else {
        [self appendLog:@"  [WARN] Characteristic A001/0007 (Version) not found"];
    }

    if (self.notifyCharacteristic && (self.notifyCharacteristic.properties & CBCharacteristicPropertyRead)) {
        self.pendingNotifyReadCount += 1;
        [peripheral readValueForCharacteristic:self.notifyCharacteristic];
    } else {
        [self appendLog:@"  [WARN] Characteristic A001/1002 (Notify/State) not readable"];
    }

    if (self.eqCharacteristic && (self.eqCharacteristic.properties & CBCharacteristicPropertyRead)) {
        [peripheral readValueForCharacteristic:self.eqCharacteristic];
    } else {
        [self appendLog:@"  [WARN] Characteristic A001/000B (EQ) not readable"];
    }

    if (self.keyFuncCharacteristic && (self.keyFuncCharacteristic.properties & CBCharacteristicPropertyRead)) {
        [peripheral readValueForCharacteristic:self.keyFuncCharacteristic];
    } else {
        [self appendLog:@"  [WARN] Characteristic A001/000D (Touch) not readable"];
    }
}

- (void)refreshBatteryAndVersion {
    [self refreshAllState];
}

- (void)setANCMode:(QCYANCMode)mode {
    if (mode == QCYANCModeUnknown) {
        return;
    }

    if (!self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Cannot set ANC mode: A001 is not ready"];
        return;
    }

    if (!self.commandCharacteristic) {
        [self appendLog:@"Cannot set ANC mode: A001/1001 (Command) not found"];
        return;
    }

    NSData *frame = [QCYANCState writeFrameForTopLevelMode:mode];
    if (!frame) {
        return;
    }

    NSString *modeName = [QCYANCState displayNameForTopLevelMode:mode];
    self.pendingANCMode = mode;
    self.pendingANCEchoedState = nil;
    self.ancStatusText = [NSString stringWithFormat:@"Sending %@...", modeName];

    self.ancConfirmToken += 1;
    NSUInteger token = self.ancConfirmToken;

    [self appendLog:@"Write [A001/1001] %@ -> raw=[%@]", modeName, QCYHexStringFromData(frame)];

    CBCharacteristicWriteType writeType =
        (self.commandCharacteristic.properties & CBCharacteristicPropertyWriteWithoutResponse)
            ? CBCharacteristicWriteWithoutResponse
            : CBCharacteristicWriteWithResponse;
    [self.activeDevice.peripheral writeValue:frame
                           forCharacteristic:self.commandCharacteristic
                                        type:writeType];
    [self notifyStatusUpdated];

    __weak typeof(self) weakSelf = self;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(QCYANCConfirmTimeout * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        __strong typeof(weakSelf) strongSelf = weakSelf;
        if (!strongSelf || strongSelf.ancConfirmToken != token || !strongSelf.isGATTReady) {
            return;
        }
        if (strongSelf.pendingANCMode == QCYANCModeUnknown) {
            return;
        }

        if (strongSelf.pendingANCEchoedState) {
            [strongSelf appendLog:@"ANC confirm timeout (%.0fs): echo received [%@], no 0x28 result; re-reading A001/1002",
             QCYANCConfirmTimeout, strongSelf.pendingANCEchoedState.tripletHex];
            strongSelf.ancStatusText = @"Echoed only (syncing state...)";
            strongSelf.pendingANCMode = QCYANCModeUnknown;
            strongSelf.pendingANCEchoedState = nil;
            if (strongSelf.notifyCharacteristic &&
                (strongSelf.notifyCharacteristic.properties & CBCharacteristicPropertyRead) &&
                strongSelf.activeDevice.peripheral.state == CBPeripheralStateConnected) {
                strongSelf.pendingNotifyReadCount += 1;
                [strongSelf.activeDevice.peripheral readValueForCharacteristic:strongSelf.notifyCharacteristic];
            }
        } else {
            [strongSelf appendLog:@"ANC confirm timeout (%.0fs): no echo or 0x28 result received",
             QCYANCConfirmTimeout];
            strongSelf.ancStatusText = @"No response (timeout)";
            strongSelf.pendingANCMode = QCYANCModeUnknown;
        }
        [strongSelf notifyStatusUpdated];
    });
}

- (void)sendEQPreset:(QCYEQPreset)preset {
    if (!self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Cannot send EQ preset: A001 is not ready"];
        return;
    }

    if (!self.backupStore.hasCompleteBackup) {
        [self appendLog:@"Refusing EQ write: initial 000B/000D backup not yet saved"];
        self.eqStatusText = @"Waiting for 000B/000D backup";
        [self notifyStatusUpdated];
        return;
    }

    if (!self.commandCharacteristic) {
        [self appendLog:@"Cannot send EQ preset: A001/1001 (Command) not found"];
        self.eqStatusText = @"Missing A001/1001";
        [self notifyStatusUpdated];
        return;
    }

    NSData *frame = [QCYEQPresets writeFrameForPreset:preset];
    if (!frame || frame.length != 147) {
        [self appendLog:@"Refusing EQ write: frame validation failed (len=%lu, expected 147)",
         (unsigned long)(frame ? frame.length : 0)];
        self.eqStatusText = @"Invalid 0x22 frame";
        [self notifyStatusUpdated];
        return;
    }

    if (!(self.commandCharacteristic.properties & CBCharacteristicPropertyWriteWithoutResponse)) {
        [self appendLog:@"Refusing EQ write: A001/1001 does not advertise WriteWithoutResponse"];
        self.eqStatusText = @"Unsupported write type";
        [self notifyStatusUpdated];
        return;
    }

    NSString *name = [QCYEQPresets displayNameForPreset:preset];
    uint8_t presetID = [QCYEQPresets presetIDForPreset:preset];

    [self appendLog:@"Write [A001/1001] EQ %@ (id=0x%02X, 147 bytes, unsplit) -> raw=[%@]",
     name, presetID, QCYHexStringFromData(frame)];

    [self.activeDevice.peripheral writeValue:frame
                           forCharacteristic:self.commandCharacteristic
                                        type:CBCharacteristicWriteWithoutResponse];

    self.hasSentEQPreset = YES;
    self.lastSentEQPreset = preset;
    [[NSUserDefaults standardUserDefaults] setInteger:(NSInteger)preset
                                               forKey:QCYLastSentEQPresetDefaultsKey];
    [[NSUserDefaults standardUserDefaults] synchronize];

    self.eqStatusText = [self lastSentEQStatusText];
    [self notifyStatusUpdated];
}

- (void)armTouchReadBackTimeoutWithToken:(NSUInteger)token context:(NSString *)context {
    __weak typeof(self) weakSelf = self;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(QCYTouchReadTimeout * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        __strong typeof(weakSelf) strongSelf = weakSelf;
        if (!strongSelf || strongSelf.touchOperationToken != token || !strongSelf.isTouchWriteInProgress) {
            return;
        }
        [strongSelf appendLog:@"Touch [%@] read-back timed out (%.0fs)", context, QCYTouchReadTimeout];
        strongSelf.isTouchWriteInProgress = NO;
        strongSelf.touchStage = QCYTouchStageIdle;
        strongSelf.touchStatusText = @"Read-back timeout (tap Refresh)";
        [strongSelf notifyStatusUpdated];
    });
}

- (void)setTouchSlot:(QCYTouchSlot)slot action:(QCYTouchAction)action {
    if (!self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Cannot set touch control: A001 is not ready"];
        return;
    }

    if (!self.backupStore.hasCompleteBackup) {
        [self appendLog:@"Refusing touch write: initial 000B/000D backup not yet saved"];
        self.touchStatusText = @"Waiting for 000B/000D backup";
        [self notifyStatusUpdated];
        return;
    }

    if (self.isTouchWriteInProgress) {
        [self appendLog:@"Touch write already in progress; ignoring tap"];
        return;
    }

    if (![QCYTouchControls isWritableSlot:(uint8_t)slot]) {
        [self appendLog:@"Refusing touch write: slot 0x%02X is outside writable range 0x01..0x06",
         (uint8_t)slot];
        return;
    }

    if (![QCYTouchControls isAllowedPickerAction:(uint8_t)action]) {
        [self appendLog:@"Refusing touch write: action 0x%02X is outside allowed range 0x00..0x06",
         (uint8_t)action];
        return;
    }

    if (!self.keyFuncCharacteristic ||
        !(self.keyFuncCharacteristic.properties & CBCharacteristicPropertyWriteWithoutResponse) ||
        !(self.keyFuncCharacteristic.properties & CBCharacteristicPropertyRead)) {
        [self appendLog:@"Refusing touch write: A001/000D missing Read/WriteWithoutResponse"];
        self.touchStatusText = @"A001/000D unavailable";
        [self notifyStatusUpdated];
        return;
    }

    NSData *payload = [QCYTouchControls writePayloadForSlot:(uint8_t)slot actionByte:(uint8_t)action];
    if (!payload || payload.length != 2) {
        [self appendLog:@"Refusing touch write: invalid 2-byte payload"];
        return;
    }

    NSString *slotName = [QCYTouchControls displayNameForSlot:slot];
    NSString *actionName = [QCYTouchControls displayNameForActionByte:(uint8_t)action];

    self.isTouchWriteInProgress = YES;
    self.touchStage = QCYTouchStageWaitingSingleReadBack;
    self.pendingTouchSlot = slot;
    self.pendingTouchAction = action;
    self.touchOperationToken += 1;
    NSUInteger token = self.touchOperationToken;
    self.touchStatusText = [NSString stringWithFormat:@"Writing %@...", slotName];

    [self appendLog:@"Write [A001/000D] %@ (0x%02X) -> %@ (0x%02X) | raw=[%@] (2 bytes, no frame)",
     slotName, (uint8_t)slot, actionName, (uint8_t)action, QCYHexStringFromData(payload)];

    [self.activeDevice.peripheral writeValue:payload
                           forCharacteristic:self.keyFuncCharacteristic
                                        type:CBCharacteristicWriteWithoutResponse];
    [self notifyStatusUpdated];

    __weak typeof(self) weakSelf = self;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(QCYTouchPostWriteReadDelay * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        __strong typeof(weakSelf) strongSelf = weakSelf;
        if (!strongSelf || strongSelf.touchOperationToken != token ||
            strongSelf.touchStage != QCYTouchStageWaitingSingleReadBack) {
            return;
        }
        if (!strongSelf.keyFuncCharacteristic ||
            strongSelf.activeDevice.peripheral.state != CBPeripheralStateConnected) {
            strongSelf.isTouchWriteInProgress = NO;
            strongSelf.touchStage = QCYTouchStageIdle;
            strongSelf.touchStatusText = @"Disconnected before read-back";
            [strongSelf notifyStatusUpdated];
            return;
        }
        [strongSelf appendLog:@"Touch [A001/000D] reading 20-byte table back after write..."];
        [strongSelf.activeDevice.peripheral readValueForCharacteristic:strongSelf.keyFuncCharacteristic];
        [strongSelf armTouchReadBackTimeoutWithToken:token context:@"single write"];
    });
}

- (void)performRestoreStepIndex:(NSUInteger)idx
                        payload:(NSData *)payload
                          total:(NSUInteger)total
                          token:(NSUInteger)token {
    if (self.touchOperationToken != token || self.touchStage != QCYTouchStageRestoringBackup) {
        return;
    }
    if (!self.keyFuncCharacteristic || !self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Touch Restore Backup aborted at %lu/%lu: peripheral disconnected",
         (unsigned long)(idx + 1), (unsigned long)total];
        self.touchOperationToken += 1;
        self.isTouchWriteInProgress = NO;
        self.touchStage = QCYTouchStageIdle;
        self.touchStatusText = @"Restore aborted (disconnected)";
        [self notifyStatusUpdated];
        return;
    }
    if (payload.length != 2) {
        return;
    }
    const uint8_t *bytes = (const uint8_t *)payload.bytes;
    uint8_t slotByte = bytes[0];
    uint8_t actionByte = bytes[1];
    if (![QCYTouchControls isWritableSlot:slotByte]) {
        return;
    }

    NSString *slotName = [QCYTouchControls displayNameForSlot:(QCYTouchSlot)slotByte];
    NSString *actionName = [QCYTouchControls displayNameForActionByte:actionByte];
    self.touchStatusText = [NSString stringWithFormat:@"Restoring backup (%lu/%lu)...",
                            (unsigned long)(idx + 1), (unsigned long)total];

    [self appendLog:@"Write [A001/000D] Restore %lu/%lu %@ (0x%02X) -> %@ (0x%02X) | raw=[%@]",
     (unsigned long)(idx + 1), (unsigned long)total,
     slotName, slotByte, actionName, actionByte, QCYHexStringFromData(payload)];

    [self.activeDevice.peripheral writeValue:payload
                           forCharacteristic:self.keyFuncCharacteristic
                                        type:CBCharacteristicWriteWithoutResponse];
    [self notifyStatusUpdated];
}

- (void)restoreTouchBackup {
    if (!self.activeDevice || !self.activeDevice.peripheral ||
        self.activeDevice.peripheral.state != CBPeripheralStateConnected || !self.isGATTReady) {
        [self appendLog:@"Cannot restore touch backup: A001 is not ready"];
        return;
    }

    if (!self.backupStore.savedTouchData) {
        [self appendLog:@"Cannot restore touch backup: no saved 000D backup found"];
        self.touchStatusText = @"No saved 000D backup";
        [self notifyStatusUpdated];
        return;
    }

    if (self.isTouchWriteInProgress) {
        [self appendLog:@"Touch write already in progress; ignoring restore"];
        return;
    }

    if (!self.keyFuncCharacteristic ||
        !(self.keyFuncCharacteristic.properties & CBCharacteristicPropertyWriteWithoutResponse) ||
        !(self.keyFuncCharacteristic.properties & CBCharacteristicPropertyRead)) {
        [self appendLog:@"Cannot restore touch backup: A001/000D missing Read/WriteWithoutResponse"];
        self.touchStatusText = @"A001/000D unavailable";
        [self notifyStatusUpdated];
        return;
    }

    NSArray *payloads = [QCYTouchControls restorePayloadsFromBackupData:self.backupStore.savedTouchData];
    if (payloads.count != 6) {
        [self appendLog:@"Refusing touch restore: expected 6 slots (0x01..0x06) in backup, found %lu",
         (unsigned long)payloads.count];
        self.touchStatusText = @"Invalid 000D backup";
        [self notifyStatusUpdated];
        return;
    }

    self.isTouchWriteInProgress = YES;
    self.touchStage = QCYTouchStageRestoringBackup;
    self.touchOperationToken += 1;
    NSUInteger token = self.touchOperationToken;

    [self appendLog:@"Touch Restore Backup: writing 6 slots (0x01..0x06 only) from saved backup [%@]",
     QCYHexStringFromData(self.backupStore.savedTouchData)];

    [self performRestoreStepIndex:0 payload:payloads[0] total:payloads.count token:token];

    __weak typeof(self) weakSelf = self;
    for (NSUInteger idx = 1; idx < payloads.count; idx++) {
        NSData *payload = payloads[idx];
        NSTimeInterval delay = (NSTimeInterval)idx * QCYTouchRestoreStepDelay;
        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)),
                       dispatch_get_main_queue(), ^{
            __strong typeof(weakSelf) strongSelf = weakSelf;
            if (!strongSelf) {
                return;
            }
            [strongSelf performRestoreStepIndex:idx payload:payload total:payloads.count token:token];
        });
    }

    NSTimeInterval readDelay = (NSTimeInterval)payloads.count * QCYTouchRestoreStepDelay + 0.10;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(readDelay * NSEC_PER_SEC)),
                   dispatch_get_main_queue(), ^{
        __strong typeof(weakSelf) strongSelf = weakSelf;
        if (!strongSelf || strongSelf.touchOperationToken != token ||
            strongSelf.touchStage != QCYTouchStageRestoringBackup) {
            return;
        }
        if (!strongSelf.keyFuncCharacteristic ||
            strongSelf.activeDevice.peripheral.state != CBPeripheralStateConnected) {
            strongSelf.isTouchWriteInProgress = NO;
            strongSelf.touchStage = QCYTouchStageIdle;
            strongSelf.touchStatusText = @"Restore read-back disconnected";
            [strongSelf notifyStatusUpdated];
            return;
        }
        strongSelf.touchStage = QCYTouchStageWaitingRestoreReadBack;
        strongSelf.touchStatusText = @"Reading back 000D...";
        [strongSelf appendLog:@"Touch Restore Backup: reading 20-byte A001/000D table back..."];
        [strongSelf notifyStatusUpdated];
        [strongSelf.activeDevice.peripheral readValueForCharacteristic:strongSelf.keyFuncCharacteristic];
        [strongSelf armTouchReadBackTimeoutWithToken:token context:@"restore backup"];
    });
}

#pragma mark - CBCentralManagerDelegate

- (void)centralManagerDidUpdateState:(CBCentralManager *)central {
    self.centralState = (NSInteger)central.state;
    [self appendLog:@"Central state changed: %@", QCYCentralStateDescription(self.centralState)];

    if (self.centralState == CBCentralManagerStatePoweredOn && !self.didInitialPowerOnCheck) {
        self.didInitialPowerOnCheck = YES;
        [self startScan];
    } else if (self.centralState != CBCentralManagerStatePoweredOn) {
        self.scanning = NO;
        self.isRetryingConnection = NO;
        self.connectAttemptToken += 1;
        [self clearSessionState];
        self.connectionStatusText = QCYCentralStateDescription(self.centralState);
    }

    if ([self.delegate respondsToSelector:@selector(bleManagerDidUpdateState:)]) {
        [self.delegate bleManagerDidUpdateState:self];
    }
    [self notifyDevicesUpdated];
}

- (void)centralManager:(CBCentralManager *)central
 didDiscoverPeripheral:(CBPeripheral *)peripheral
     advertisementData:(NSDictionary *)advertisementData
                  RSSI:(NSNumber *)RSSI {
    (void)central;

    NSString *key = peripheral.identifier ? [peripheral.identifier UUIDString] : [NSString stringWithFormat:@"%p", peripheral];
    QCYDiscoveredDevice *existing = self.devicesByIdentifier[key];
    QCYDiscoveredDevice *candidate = existing ? existing : [[QCYDiscoveredDevice alloc] initWithPeripheral:peripheral];
    [candidate updateWithAdvertisementData:advertisementData RSSI:RSSI];

    if (!candidate.isQCYMatch) {
        return;
    }

    if (!existing) {
        self.devicesByIdentifier[key] = candidate;
    } else {
        candidate.peripheral = peripheral;
    }

    if (![self.qcyScanList containsObject:candidate]) {
        [self.qcyScanList addObject:candidate];
        NSString *vendorText = candidate.hasVendorID
            ? [NSString stringWithFormat:@"0x%04X", candidate.vendorID]
            : @"none";
        [self appendLog:@"Discovered [QCY MATCH: %@] name=\"%@\" vendor=%@ id=%@ rssi=%@ mfg=%@",
         candidate.matchReason,
         candidate.name,
         vendorText,
         candidate.identifierString,
         RSSI,
         candidate.hasManufacturerData ? QCYHexStringFromData(candidate.manufacturerData) : @"none"];
    }

    [self notifyDevicesUpdated];
}

- (void)centralManager:(CBCentralManager *)central didConnectPeripheral:(CBPeripheral *)peripheral {
    (void)central;

    QCYDiscoveredDevice *device = [self deviceForPeripheral:peripheral];
    self.activeDevice = device;
    peripheral.delegate = self;
    self.isDiscoveringGATT = YES;
    self.connectionStatusText = @"Discovering A001...";

    [self appendLog:@"Connected to \"%@\" (id=%@). Discovering Service A001...",
     device.name, device.identifierString];
    [self notifyActiveDeviceUpdated];

    [peripheral discoverServices:@[ [CBUUID UUIDWithString:QCYServiceUUIDPrimary] ]];
}

- (void)centralManager:(CBCentralManager *)central
didFailToConnectPeripheral:(CBPeripheral *)peripheral
                 error:(NSError *)error {
    (void)central;

    QCYDiscoveredDevice *device = [self deviceForPeripheral:peripheral];
    NSString *errDesc = error ? error.localizedDescription : @"unknown error";
    [self appendLog:@"Failed to connect to \"%@\": %@", device.name, errDesc];

    if (device == self.activeDevice) {
        [self scheduleRetryOrFailWithReason:[NSString stringWithFormat:@"Connect failed (%@)", errDesc]];
    }
}

- (void)centralManager:(CBCentralManager *)central
didDisconnectPeripheral:(CBPeripheral *)peripheral
                 error:(NSError *)error {
    (void)central;

    QCYDiscoveredDevice *device = [self deviceForPeripheral:peripheral];
    BOOL wasReady = self.isGATTReady;
    [self clearSessionState];

    NSString *errDesc = error ? error.localizedDescription : nil;
    if (errDesc) {
        [self appendLog:@"Disconnected from \"%@\" with error: %@", device.name, errDesc];
    } else {
        [self appendLog:@"Disconnected cleanly from \"%@\"", device.name];
    }

    if (device == self.activeDevice && !self.userInitiatedDisconnect && !wasReady) {
        NSString *reason = errDesc ? [NSString stringWithFormat:@"Link dropped (%@)", errDesc]
                                   : @"Link dropped before A001 ready";
        [self scheduleRetryOrFailWithReason:reason];
        return;
    }

    self.isRetryingConnection = NO;
    self.connectionStatusText = @"Disconnected";
    [self notifyActiveDeviceUpdated];
}

#pragma mark - CBPeripheralDelegate

- (void)peripheral:(CBPeripheral *)peripheral didDiscoverServices:(NSError *)error {
    if (error) {
        [self appendLog:@"Service discovery failed for \"%@\": %@",
         peripheral.name, error.localizedDescription];
        [self.centralManager cancelPeripheralConnection:peripheral];
        [self scheduleRetryOrFailWithReason:[NSString stringWithFormat:@"Service discovery error (%@)",
                                             error.localizedDescription]];
        return;
    }

    CBService *a001Service = nil;
    for (CBService *service in peripheral.services) {
        if (QCYUUIDMatchesShortCode(service.UUID, QCYServiceUUIDPrimary)) {
            a001Service = service;
            break;
        }
    }

    if (!a001Service) {
        [self appendLog:@"Service A001 not found on \"%@\"", peripheral.name];
        [self.centralManager cancelPeripheralConnection:peripheral];
        [self scheduleRetryOrFailWithReason:@"Service A001 not found"];
        return;
    }

    [self appendLog:@"Found Service A001 (%@). Discovering characteristics...",
     a001Service.isPrimary ? @"Primary" : @"Secondary"];
    [peripheral discoverCharacteristics:nil forService:a001Service];
}

- (void)peripheral:(CBPeripheral *)peripheral
didDiscoverCharacteristicsForService:(CBService *)service
             error:(NSError *)error {
    if (!QCYUUIDMatchesShortCode(service.UUID, QCYServiceUUIDPrimary)) {
        return;
    }

    if (error) {
        [self appendLog:@"Characteristic discovery failed for A001: %@", error.localizedDescription];
        [self.centralManager cancelPeripheralConnection:peripheral];
        [self scheduleRetryOrFailWithReason:[NSString stringWithFormat:@"Characteristic discovery error (%@)",
                                             error.localizedDescription]];
        return;
    }

    NSArray *chars = service.characteristics ? service.characteristics : @[];
    self.a001Characteristics = chars;
    [self appendLog:@"Service A001 -> %lu characteristic(s):", (unsigned long)chars.count];

    for (CBCharacteristic *ch in chars) {
        [self appendLog:@"  Char %@ | props: %@",
         QCYFormatCBUUID(ch.UUID),
         QCYFormatCharacteristicProperties(ch.properties)];

        if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDCommand)) {
            self.commandCharacteristic = ch;
        } else if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDNotify)) {
            self.notifyCharacteristic = ch;
        } else if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDVersion)) {
            self.versionCharacteristic = ch;
        } else if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDBattery)) {
            self.batteryCharacteristic = ch;
        } else if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDEQ)) {
            self.eqCharacteristic = ch;
        } else if (QCYUUIDMatchesShortCode(ch.UUID, QCYCharUUIDKeyFunc)) {
            self.keyFuncCharacteristic = ch;
        }
    }

    self.connectAttemptToken += 1;
    self.connectRetryCount = 0;
    self.isRetryingConnection = NO;
    self.isDiscoveringGATT = NO;
    self.isGATTReady = YES;
    self.connectionStatusText = @"Connected";
    self.ancStatusText = @"Reading active mode...";
    if (!self.hasSentEQPreset) {
        self.eqStatusText = self.backupStore.hasCompleteBackup ? @"Reading 000B/000D..." : @"Backing up 000B/000D...";
    } else {
        self.eqStatusText = [self lastSentEQStatusText];
    }
    self.touchStatusText = @"Reading 000D...";

    if (self.batteryCharacteristic && (self.batteryCharacteristic.properties & CBCharacteristicPropertyNotify)) {
        [self appendLog:@"Subscribing to notifications on A001/0008 (Battery)"];
        [peripheral setNotifyValue:YES forCharacteristic:self.batteryCharacteristic];
    }
    if (self.notifyCharacteristic && (self.notifyCharacteristic.properties & CBCharacteristicPropertyNotify)) {
        [self appendLog:@"Subscribing to notifications on A001/1002 (Notify)"];
        [peripheral setNotifyValue:YES forCharacteristic:self.notifyCharacteristic];
    }

    [self notifyActiveDeviceUpdated];
    [self refreshAllState];
}

- (void)peripheral:(CBPeripheral *)peripheral
didUpdateNotificationStateForCharacteristic:(CBCharacteristic *)characteristic
             error:(NSError *)error {
    (void)peripheral;

    NSString *serviceID = QCYFormatCBUUID(characteristic.service.UUID);
    NSString *charID = QCYFormatCBUUID(characteristic.UUID);
    if (error) {
        [self appendLog:@"Notify subscription failed for %@/%@: %@",
         serviceID, charID, error.localizedDescription];
    } else {
        [self appendLog:@"Notify state for %@/%@: %@",
         serviceID, charID, characteristic.isNotifying ? @"ON" : @"OFF"];
    }
}

- (void)peripheral:(CBPeripheral *)peripheral
didWriteValueForCharacteristic:(CBCharacteristic *)characteristic
             error:(NSError *)error {
    (void)peripheral;

    NSString *serviceID = QCYFormatCBUUID(characteristic.service.UUID);
    NSString *charID = QCYFormatCBUUID(characteristic.UUID);
    if (error) {
        [self appendLog:@"Write error on %@/%@: %@", serviceID, charID, error.localizedDescription];
        if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDKeyFunc) && self.isTouchWriteInProgress) {
            self.touchOperationToken += 1;
            self.isTouchWriteInProgress = NO;
            self.touchStage = QCYTouchStageIdle;
            self.touchStatusText = [NSString stringWithFormat:@"Write failed: %@", error.localizedDescription];
            [self notifyStatusUpdated];
        }
    } else {
        [self appendLog:@"Write ack on %@/%@", serviceID, charID];
    }
}

- (void)handleNotifyCharacteristicValue:(NSData *)value isReadReply:(BOOL)isReadReply {
    NSString *source = isReadReply ? @"read" : @"notify";
    [self appendLog:@"Reply [A001/1002 %@] raw=[%@] (%lu bytes)",
     source, QCYHexStringFromData(value), (unsigned long)value.length];

    NSString *parseError = nil;
    NSArray *blocks = [QCYFrameCodec parseFrame:value error:&parseError];
    if (!blocks) {
        [self appendLog:@"  [A001/1002 parse error] %@", parseError ? parseError : @"unknown"];
        return;
    }

    for (QCYFrameBlock *block in blocks) {
        [self appendLog:@"  TLV op=0x%02X len=%lu data=[%@]",
         block.opcode, (unsigned long)block.params.length, QCYHexStringFromData(block.params)];

        if (block.opcode == QCYOpcodeANCSetting && block.params.length >= 3) {
            const uint8_t *p = (const uint8_t *)block.params.bytes;
            QCYANCState *decoded = [QCYANCState ancStateFromTripletMode:p[0]
                                                               subScene:p[1]
                                                             noiseValue:p[2]];

            if (isReadReply || self.pendingANCMode == QCYANCModeUnknown) {
                self.ancState = decoded;
                self.ancStatusText = decoded.sceneDescription;
                [self appendLog:@"  Active ANC [0x17]: %@ [%@]",
                 decoded.sceneDescription, decoded.tripletHex];
            } else {
                self.pendingANCEchoedState = decoded;
                self.ancStatusText = [NSString stringWithFormat:@"Echoed %@, waiting confirm...",
                                      decoded.sceneDescription];
                [self appendLog:@"  ANC echo [0x17]: %@ [%@] (waiting for 0x28)",
                 decoded.sceneDescription, decoded.tripletHex];
            }
        } else if (block.opcode == QCYOpcodeANCResult && block.params.length >= 1) {
            uint8_t applied = ((const uint8_t *)block.params.bytes)[0];
            [self appendLog:@"  ANC result [0x28]: 0x%02X (%@)",
             applied, (applied == 0x01) ? @"APPLIED" : @"NOT APPLIED"];

            self.ancConfirmToken += 1;
            if (applied == 0x01) {
                QCYANCState *confirmed = self.pendingANCEchoedState;
                if (!confirmed && self.pendingANCMode != QCYANCModeUnknown) {
                    confirmed = [QCYANCState defaultStateForTopLevelMode:self.pendingANCMode];
                }
                if (confirmed) {
                    self.ancState = confirmed;
                }
                self.pendingANCMode = QCYANCModeUnknown;
                self.pendingANCEchoedState = nil;
                self.ancStatusText = self.ancState
                    ? [NSString stringWithFormat:@"Applied: %@", self.ancState.sceneDescription]
                    : @"Applied";
            } else {
                self.pendingANCMode = QCYANCModeUnknown;
                self.pendingANCEchoedState = nil;
                self.ancStatusText = [NSString stringWithFormat:@"Rejected (0x%02X)", applied];
            }
        }
    }

    [self notifyStatusUpdated];
}

- (void)handleEQCharacteristicValue:(NSData *)value {
    self.currentEQ000BData = value;

    BOOL newlySaved = [self.backupStore saveInitialEQDataIfNeeded:value
                                                        deviceID:self.activeDevice.identifierString];
    if (newlySaved) {
        [self appendLog:@"Backup SAVED initial A001/000B (%lu bytes) to %@",
         (unsigned long)value.length, self.backupStore.backupTextFilePath];
    }

    [self appendLog:@"EQ [A001/000B read] raw=[%@] (%lu bytes)",
     QCYHexStringFromData(value), (unsigned long)value.length];
    if (self.backupStore.hasCompleteBackup) {
        self.eqStatusText = [self lastSentEQStatusText];
    }
    [self notifyStatusUpdated];
}

- (void)handleTouchCharacteristicValue:(NSData *)value {
    self.currentTouch000DData = value;
    self.touchControlMap = [QCYTouchControlMap mapFromData:value];
    self.lastTouchTableHex = QCYHexStringFromData(value);

    BOOL newlySaved = [self.backupStore saveInitialTouchDataIfNeeded:value
                                                           deviceID:self.activeDevice.identifierString];
    if (newlySaved) {
        [self appendLog:@"Backup SAVED initial A001/000D (%lu bytes) to %@",
         (unsigned long)value.length, self.backupStore.backupTextFilePath];
    }

    if (self.backupStore.hasCompleteBackup) {
        self.eqStatusText = [self lastSentEQStatusText];
    }

    if (self.touchStage == QCYTouchStageWaitingSingleReadBack) {
        self.touchOperationToken += 1;
        self.isTouchWriteInProgress = NO;
        self.touchStage = QCYTouchStageIdle;

        [self appendLog:@"Touch [A001/000D read-back after write] raw=[%@] (%lu bytes)",
         self.lastTouchTableHex, (unsigned long)value.length];
        [self appendLog:@"  Decoded: %@", [self.touchControlMap decodedLogSummary]];

        BOOL verified = [self.touchControlMap hasActionForSlot:self.pendingTouchSlot] &&
                        ([self.touchControlMap actionByteForSlot:self.pendingTouchSlot] == (uint8_t)self.pendingTouchAction);
        NSString *slotName = [QCYTouchControls displayNameForSlot:self.pendingTouchSlot];
        NSString *actionName = [QCYTouchControls displayNameForActionByte:(uint8_t)self.pendingTouchAction];
        if (verified) {
            self.touchStatusText = [NSString stringWithFormat:@"Verified: %@ -> %@", slotName, actionName];
        } else {
            self.touchStatusText = @"Read-back mismatch (check log)";
        }
    } else if (self.touchStage == QCYTouchStageWaitingRestoreReadBack) {
        self.touchOperationToken += 1;
        self.isTouchWriteInProgress = NO;
        self.touchStage = QCYTouchStageIdle;

        [self appendLog:@"Touch [A001/000D read-back after restore] raw=[%@] (%lu bytes)",
         self.lastTouchTableHex, (unsigned long)value.length];
        [self appendLog:@"  Decoded: %@", [self.touchControlMap decodedLogSummary]];

        QCYTouchControlMap *backupMap = [QCYTouchControlMap mapFromData:self.backupStore.savedTouchData];
        BOOL slotsMatch = YES;
        for (NSNumber *slotNum in [QCYTouchControls allWritableSlots]) {
            QCYTouchSlot slot = (QCYTouchSlot)[slotNum unsignedCharValue];
            if (![backupMap hasActionForSlot:slot] ||
                ![self.touchControlMap hasActionForSlot:slot] ||
                [backupMap actionByteForSlot:slot] != [self.touchControlMap actionByteForSlot:slot]) {
                slotsMatch = NO;
                break;
            }
        }
        BOOL full20Match = self.backupStore.savedTouchData ? [value isEqualToData:self.backupStore.savedTouchData] : NO;
        [self appendLog:@"  Restore verify: slots01-06=%@ full20B=%@",
         slotsMatch ? @"MATCH" : @"DIFF",
         full20Match ? @"MATCH" : @"DIFF"];
        self.touchStatusText = slotsMatch ? @"Backup restored & verified" : @"Restore differs (check log)";
    } else {
        [self appendLog:@"Touch [A001/000D read] raw=[%@] (%lu bytes)",
         self.lastTouchTableHex, (unsigned long)value.length];
        [self appendLog:@"  Decoded: %@", [self.touchControlMap decodedLogSummary]];
        if (!self.isTouchWriteInProgress) {
            self.touchStatusText = @"Synced (read-only)";
        }
    }

    [self notifyStatusUpdated];
}

- (void)peripheral:(CBPeripheral *)peripheral
didUpdateValueForCharacteristic:(CBCharacteristic *)characteristic
             error:(NSError *)error {
    (void)peripheral;

    NSString *serviceID = QCYFormatCBUUID(characteristic.service.UUID);
    NSString *charID = QCYFormatCBUUID(characteristic.UUID);

    if (!QCYUUIDMatchesShortCode(characteristic.service.UUID, QCYServiceUUIDPrimary)) {
        [self appendLog:@"Ignoring value from non-A001 service %@/%@", serviceID, charID];
        return;
    }

    if (error) {
        if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDBattery) && self.pendingBatteryReadCount > 0) {
            self.pendingBatteryReadCount -= 1;
        } else if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDNotify) && self.pendingNotifyReadCount > 0) {
            self.pendingNotifyReadCount -= 1;
        }
        [self appendLog:@"Read/notify error on %@/%@: %@",
         serviceID, charID, error.localizedDescription];

        if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDKeyFunc) && self.isTouchWriteInProgress) {
            self.touchOperationToken += 1;
            self.isTouchWriteInProgress = NO;
            self.touchStage = QCYTouchStageIdle;
            self.touchStatusText = @"Read-back error";
            [self notifyStatusUpdated];
        }
        return;
    }

    NSData *value = characteristic.value;
    if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDBattery)) {
        BOOL isReadReply = (self.pendingBatteryReadCount > 0);
        if (isReadReply) {
            self.pendingBatteryReadCount -= 1;
        }
        QCYBatteryStatus *status = [QCYBatteryStatus batteryStatusFromData:value];
        self.batteryStatus = status;
        [self appendLog:@"Battery [A001/0008 %@] %@",
         isReadReply ? @"read" : @"notify", [status logSummary]];
        [self notifyStatusUpdated];
    } else if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDVersion)) {
        QCYFirmwareVersion *version = [QCYFirmwareVersion firmwareVersionFromData:value];
        self.firmwareVersion = version;
        [self appendLog:@"Firmware [A001/0007] %@", [version logSummary]];
        [self notifyStatusUpdated];
    } else if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDNotify)) {
        BOOL isReadReply = (self.pendingNotifyReadCount > 0);
        if (isReadReply) {
            self.pendingNotifyReadCount -= 1;
        }
        [self handleNotifyCharacteristicValue:value isReadReply:isReadReply];
    } else if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDEQ)) {
        [self handleEQCharacteristicValue:value];
    } else if (QCYUUIDMatchesShortCode(characteristic.UUID, QCYCharUUIDKeyFunc)) {
        [self handleTouchCharacteristicValue:value];
    } else {
        [self appendLog:@"Value [%@/%@] raw=[%@] (%lu bytes)",
         serviceID, charID, QCYHexStringFromData(value), (unsigned long)value.length];
    }
}

@end
