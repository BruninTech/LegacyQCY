#import "QCYPeripheralDetailViewController.h"
#import "QCYLogViewController.h"
#import "QCYTouchActionPickerViewController.h"
#import "../Protocol/QCYProtocolConstants.h"

typedef NS_ENUM(NSInteger, QCYDetailSection) {
    QCYDetailSectionConnection = 0,
    QCYDetailSectionBattery,
    QCYDetailSectionNoiseControl,
    QCYDetailSectionEQPresets,
    QCYDetailSectionTouchControls,
    QCYDetailSectionFirmware,
    QCYDetailSectionCharacteristics,
    QCYDetailSectionCount
};

@interface QCYPeripheralDetailViewController () <UIAlertViewDelegate>

@property (strong, nonatomic) QCYBLEManager *bleManager;
@property (strong, nonatomic) QCYDiscoveredDevice *device;
@property (strong, nonatomic) UIBarButtonItem *refreshButtonItem;

@end

@implementation QCYPeripheralDetailViewController

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager
                            device:(QCYDiscoveredDevice *)device {
    self = [super initWithStyle:UITableViewStyleGrouped];
    if (self) {
        _bleManager = bleManager;
        _device = device;
        self.title = (device.name.length > 0) ? device.name : @"QCY Earbuds";
    }
    return self;
}

- (void)viewDidLoad {
    [super viewDidLoad];
    self.view.backgroundColor = [UIColor groupTableViewBackgroundColor];

    UIBarButtonItem *logItem = [[UIBarButtonItem alloc] initWithTitle:@"Log"
                                                                style:UIBarButtonItemStylePlain
                                                               target:self
                                                               action:@selector(openLogTapped:)];
    self.refreshButtonItem = [[UIBarButtonItem alloc] initWithTitle:@"Refresh"
                                                              style:UIBarButtonItemStylePlain
                                                             target:self
                                                             action:@selector(refreshTapped:)];
    self.navigationItem.rightBarButtonItems = @[ logItem, self.refreshButtonItem ];

    if (self.bleManager.activeDevice != self.device ||
        (self.device.peripheral.state == CBPeripheralStateDisconnected && !self.bleManager.isRetryingConnection)) {
        [self.bleManager connectToDevice:self.device];
    } else if (self.bleManager.isGATTReady) {
        [self.bleManager refreshAllState];
    }

    [self updateNavButtons];
}

- (void)viewWillAppear:(BOOL)animated {
    [super viewWillAppear:animated];
    self.bleManager.delegate = self;
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (BOOL)isCurrentDeviceActive {
    return (self.bleManager.activeDevice == self.device);
}

- (BOOL)isCurrentDeviceReady {
    return [self isCurrentDeviceActive] &&
           self.bleManager.isGATTReady &&
           (self.device.peripheral.state == CBPeripheralStateConnected);
}

- (BOOL)canSendEQPreset {
    return [self isCurrentDeviceReady] &&
           self.bleManager.backupStore.hasCompleteBackup;
}

- (BOOL)canWriteTouchControls {
    return [self isCurrentDeviceReady] &&
           self.bleManager.backupStore.hasCompleteBackup &&
           !self.bleManager.isTouchWriteInProgress;
}

- (BOOL)canRestoreTouchBackup {
    return [self canWriteTouchControls] &&
           (self.bleManager.backupStore.savedTouchData != nil);
}

- (void)updateNavButtons {
    self.refreshButtonItem.enabled = [self isCurrentDeviceReady];
}

#pragma mark - Actions

- (void)openLogTapped:(id)sender {
    (void)sender;
    QCYLogViewController *logVC = [[QCYLogViewController alloc] initWithBLEManager:self.bleManager];
    [self.navigationController pushViewController:logVC animated:YES];
}

- (void)refreshTapped:(id)sender {
    (void)sender;
    [self.bleManager refreshAllState];
}

#pragma mark - Helpers

- (QCYANCMode)ancModeForRow:(NSInteger)row {
    switch (row) {
        case 0:
            return QCYANCModeANC;
        case 1:
            return QCYANCModeTransparency;
        case 2:
            return QCYANCModeOff;
        default:
            return QCYANCModeUnknown;
    }
}

#pragma mark - UITableViewDataSource

- (NSInteger)numberOfSectionsInTableView:(UITableView *)tableView {
    (void)tableView;
    return QCYDetailSectionCount;
}

- (NSInteger)tableView:(UITableView *)tableView numberOfRowsInSection:(NSInteger)section {
    (void)tableView;
    switch ((QCYDetailSection)section) {
        case QCYDetailSectionConnection:
            return 3;
        case QCYDetailSectionBattery:
            return 4;
        case QCYDetailSectionNoiseControl:
            return 4;
        case QCYDetailSectionEQPresets:
            return QCYEQPresetCount + 2;
        case QCYDetailSectionTouchControls:
            return 9;
        case QCYDetailSectionFirmware:
            return 3;
        case QCYDetailSectionCharacteristics: {
            if (![self isCurrentDeviceActive] || self.bleManager.a001Characteristics.count == 0) {
                return 1;
            }
            return (NSInteger)self.bleManager.a001Characteristics.count;
        }
        case QCYDetailSectionCount:
            return 0;
    }
    return 0;
}

- (NSString *)tableView:(UITableView *)tableView titleForHeaderInSection:(NSInteger)section {
    (void)tableView;
    switch ((QCYDetailSection)section) {
        case QCYDetailSectionConnection:
            return @"Connection";
        case QCYDetailSectionBattery:
            return @"Battery (A001 / 0008)";
        case QCYDetailSectionNoiseControl:
            return @"Noise Control (A001 / 1001 & 1002)";
        case QCYDetailSectionEQPresets:
            return @"EQ Presets (0x22)";
        case QCYDetailSectionTouchControls:
            return @"Touch Controls (A001 / 000D)";
        case QCYDetailSectionFirmware:
            return @"Firmware Version (A001 / 0007)";
        case QCYDetailSectionCharacteristics:
            return @"Service A001 Characteristics";
        case QCYDetailSectionCount:
            return nil;
    }
    return nil;
}

- (NSString *)tableView:(UITableView *)tableView titleForFooterInSection:(NSInteger)section {
    (void)tableView;
    if ((QCYDetailSection)section == QCYDetailSectionBattery) {
        return @"Byte 0x00 is shown as \u2014 (unavailable). Unsolicited A001/0008 notifications update this automatically.";
    }
    if ((QCYDetailSection)section == QCYDetailSectionNoiseControl) {
        return @"Checkmark updates only after the earbuds reply and confirm on A001/1002.";
    }
    if ((QCYDetailSection)section == QCYDetailSectionEQPresets) {
        return @"0x22 sends 147 bytes unsplit (no reply). Active preset is not reported by 000B; the app remembers the last sent preset.";
    }
    if ((QCYDetailSection)section == QCYDetailSectionTouchControls) {
        return @"Only slots 0x01\u20130x06 are writable (actions 0x00\u20130x06). Writes bare 2 bytes to A001/000D and reads back the 20-byte table.";
    }
    if ((QCYDetailSection)section == QCYDetailSectionFirmware) {
        return @"Tap Log -> Copy to inspect every write and reply.";
    }
    return nil;
}

- (UITableViewCell *)tableView:(UITableView *)tableView cellForRowAtIndexPath:(NSIndexPath *)indexPath {
    QCYDetailSection sec = (QCYDetailSection)indexPath.section;

    if (sec == QCYDetailSectionConnection && indexPath.row == 2) {
        static NSString *const kActionCellID = @"QCYDetailActionCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kActionCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleDefault reuseIdentifier:kActionCellID];
        }
        NSInteger pState = (NSInteger)self.device.peripheral.state;
        BOOL isBusyOrConnected = (pState == CBPeripheralStateConnected ||
                                  pState == CBPeripheralStateConnecting ||
                                  ([self isCurrentDeviceActive] && self.bleManager.isRetryingConnection));
        cell.textLabel.text = isBusyOrConnected ? @"Disconnect" : @"Reconnect";
        cell.textLabel.textAlignment = NSTextAlignmentCenter;
        cell.textLabel.textColor = isBusyOrConnected
            ? [UIColor colorWithRed:1.0f green:59.0f / 255.0f blue:48.0f / 255.0f alpha:1.0f]
            : self.view.tintColor;
        return cell;
    }

    if (sec == QCYDetailSectionNoiseControl && indexPath.row < 3) {
        static NSString *const kANCCellID = @"QCYDetailANCCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kANCCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kANCCellID];
        }

        QCYANCMode rowMode = [self ancModeForRow:indexPath.row];
        BOOL ready = [self isCurrentDeviceReady];
        BOOL isActive = [self isCurrentDeviceActive] &&
                        self.bleManager.ancState &&
                        (self.bleManager.ancState.topLevelMode == rowMode);
        BOOL isPending = [self isCurrentDeviceActive] &&
                         (self.bleManager.pendingANCMode == rowMode);

        cell.textLabel.text = [QCYANCState displayNameForTopLevelMode:rowMode];
        cell.textLabel.textColor = ready ? [UIColor blackColor] : [UIColor grayColor];
        cell.selectionStyle = ready ? UITableViewCellSelectionStyleDefault : UITableViewCellSelectionStyleNone;
        cell.accessoryType = isActive ? UITableViewCellAccessoryCheckmark : UITableViewCellAccessoryNone;

        if (isPending) {
            cell.detailTextLabel.text = @"Pending...";
        } else if (isActive && self.bleManager.ancState) {
            cell.detailTextLabel.text = self.bleManager.ancState.sceneDescription;
        } else {
            cell.detailTextLabel.text = @"";
        }
        return cell;
    }

    if (sec == QCYDetailSectionEQPresets && indexPath.row < QCYEQPresetCount) {
        static NSString *const kEQCellID = @"QCYDetailEQCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kEQCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kEQCellID];
        }

        QCYEQPreset preset = (QCYEQPreset)indexPath.row;
        BOOL enabled = [self canSendEQPreset];
        BOOL isLastSent = self.bleManager.hasSentEQPreset &&
                          (self.bleManager.lastSentEQPreset == preset);

        cell.textLabel.text = [QCYEQPresets displayNameForPreset:preset];
        cell.textLabel.textColor = enabled ? [UIColor blackColor] : [UIColor grayColor];
        cell.selectionStyle = enabled ? UITableViewCellSelectionStyleDefault : UITableViewCellSelectionStyleNone;
        cell.accessoryType = UITableViewCellAccessoryNone;
        cell.detailTextLabel.text = isLastSent ? @"last sent" : @"";
        return cell;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row < 6) {
        static NSString *const kTouchSlotCellID = @"QCYTouchSlotCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kTouchSlotCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kTouchSlotCellID];
        }

        QCYTouchSlot slot = (QCYTouchSlot)(indexPath.row + 1);
        BOOL canWriteTouch = [self canWriteTouchControls];
        QCYTouchControlMap *map = [self isCurrentDeviceActive] ? self.bleManager.touchControlMap : nil;

        cell.textLabel.text = [QCYTouchControls displayNameForSlot:slot];
        cell.textLabel.textColor = canWriteTouch ? [UIColor blackColor] : [UIColor grayColor];
        cell.selectionStyle = canWriteTouch ? UITableViewCellSelectionStyleDefault : UITableViewCellSelectionStyleNone;
        cell.accessoryType = canWriteTouch ? UITableViewCellAccessoryDisclosureIndicator : UITableViewCellAccessoryNone;
        cell.detailTextLabel.text = map ? [map displayActionForSlot:slot] : @"--";
        return cell;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row == 7) {
        static NSString *const kTouchTableCellID = @"QCYTouchTableCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kTouchTableCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleSubtitle reuseIdentifier:kTouchTableCellID];
        }
        cell.selectionStyle = UITableViewCellSelectionStyleNone;
        cell.textLabel.text = @"000D Read-Back (20B)";
        cell.detailTextLabel.text = ([self isCurrentDeviceActive] && self.bleManager.lastTouchTableHex)
            ? self.bleManager.lastTouchTableHex
            : @"--";
        cell.detailTextLabel.numberOfLines = 2;
        cell.detailTextLabel.font = [UIFont fontWithName:@"Menlo-Regular" size:11.0f]
            ?: [UIFont systemFontOfSize:11.0f];
        cell.detailTextLabel.textColor = [UIColor darkGrayColor];
        return cell;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row == 8) {
        static NSString *const kRestoreCellID = @"QCYRestoreTouchCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kRestoreCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleDefault reuseIdentifier:kRestoreCellID];
        }
        BOOL canRestore = [self canRestoreTouchBackup];
        cell.textLabel.text = @"Restore backup";
        cell.textLabel.textAlignment = NSTextAlignmentCenter;
        cell.textLabel.textColor = canRestore ? self.view.tintColor : [UIColor grayColor];
        cell.selectionStyle = canRestore ? UITableViewCellSelectionStyleDefault : UITableViewCellSelectionStyleNone;
        return cell;
    }

    if (sec == QCYDetailSectionCharacteristics) {
        static NSString *const kCharCellID = @"QCYDetailCharCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kCharCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleSubtitle reuseIdentifier:kCharCellID];
        }
        cell.selectionStyle = UITableViewCellSelectionStyleNone;
        cell.detailTextLabel.textColor = [UIColor grayColor];

        NSArray *chars = [self isCurrentDeviceActive] ? self.bleManager.a001Characteristics : @[];
        if (chars.count == 0) {
            NSInteger pState = (NSInteger)self.device.peripheral.state;
            if ([self isCurrentDeviceActive] && self.bleManager.isRetryingConnection) {
                cell.textLabel.text = self.bleManager.connectionStatusText;
                cell.detailTextLabel.text = @"Automatic retry active";
            } else if (pState == CBPeripheralStateConnecting) {
                cell.textLabel.text = @"Connecting...";
                cell.detailTextLabel.text = @"Waiting for BLE link";
            } else if (pState == CBPeripheralStateConnected) {
                cell.textLabel.text = @"Discovering Service A001...";
                cell.detailTextLabel.text = @"Reading characteristics";
            } else {
                cell.textLabel.text = @"Not connected";
                cell.detailTextLabel.text = @"Tap Reconnect above";
            }
            return cell;
        }

        CBCharacteristic *ch = chars[(NSUInteger)indexPath.row];
        cell.textLabel.text = QCYFormatCBUUID(ch.UUID);
        cell.detailTextLabel.text = QCYFormatCharacteristicProperties(ch.properties);
        return cell;
    }

    static NSString *const kInfoCellID = @"QCYDetailInfoCell";
    UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kInfoCellID];
    if (!cell) {
        cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kInfoCellID];
    }
    cell.selectionStyle = UITableViewCellSelectionStyleNone;

    if (sec == QCYDetailSectionConnection) {
        if (indexPath.row == 0) {
            cell.textLabel.text = @"Device";
            cell.detailTextLabel.text = self.device.name;
        } else {
            cell.textLabel.text = @"Status";
            if ([self isCurrentDeviceActive] && self.bleManager.connectionStatusText.length > 0) {
                cell.detailTextLabel.text = self.bleManager.connectionStatusText;
            } else {
                cell.detailTextLabel.text = QCYPeripheralStateDescription((NSInteger)self.device.peripheral.state);
            }
        }
        return cell;
    }

    if (sec == QCYDetailSectionBattery) {
        QCYBatteryStatus *battery = [self isCurrentDeviceActive] ? self.bleManager.batteryStatus : nil;
        switch (indexPath.row) {
            case 0:
                cell.textLabel.text = @"Left Earbud";
                cell.detailTextLabel.text = battery
                    ? [battery formattedSlotForRaw:battery.leftRaw percent:battery.leftPercent charging:battery.leftCharging]
                    : @"--";
                break;
            case 1:
                cell.textLabel.text = @"Right Earbud";
                cell.detailTextLabel.text = battery
                    ? [battery formattedSlotForRaw:battery.rightRaw percent:battery.rightPercent charging:battery.rightCharging]
                    : @"--";
                break;
            case 2:
                cell.textLabel.text = @"Charging Case";
                cell.detailTextLabel.text = battery
                    ? [battery formattedSlotForRaw:battery.caseRaw percent:battery.casePercent charging:battery.caseCharging]
                    : @"--";
                break;
            case 3:
                cell.textLabel.text = @"Raw Bytes";
                cell.detailTextLabel.text = battery ? QCYHexStringFromData(battery.rawData) : @"--";
                break;
            default:
                break;
        }
        return cell;
    }

    if (sec == QCYDetailSectionNoiseControl) {
        cell.textLabel.text = @"Active / Status";
        if ([self isCurrentDeviceActive]) {
            if (self.bleManager.pendingANCMode != QCYANCModeUnknown) {
                cell.detailTextLabel.text = self.bleManager.ancStatusText;
            } else if (self.bleManager.ancState) {
                cell.detailTextLabel.text = [NSString stringWithFormat:@"%@ [%@]",
                                             self.bleManager.ancState.sceneDescription,
                                             self.bleManager.ancState.tripletHex];
            } else {
                cell.detailTextLabel.text = self.bleManager.ancStatusText;
            }
        } else {
            cell.detailTextLabel.text = @"--";
        }
        return cell;
    }

    if (sec == QCYDetailSectionEQPresets) {
        NSInteger infoRow = indexPath.row - QCYEQPresetCount;
        switch (infoRow) {
            case 0:
                cell.textLabel.text = @"Last Sent";
                cell.detailTextLabel.text = self.bleManager.hasSentEQPreset
                    ? [NSString stringWithFormat:@"%@ (last sent)",
                       [QCYEQPresets displayNameForPreset:self.bleManager.lastSentEQPreset]]
                    : @"None";
                break;
            case 1:
                cell.textLabel.text = @"Backup (000B/000D)";
                cell.detailTextLabel.text = self.bleManager.backupStore.hasCompleteBackup ? @"Saved" : @"Waiting...";
                break;
            default:
                break;
        }
        return cell;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row == 6) {
        cell.textLabel.text = @"Status";
        cell.detailTextLabel.text = [self isCurrentDeviceActive] ? self.bleManager.touchStatusText : @"--";
        return cell;
    }

    if (sec == QCYDetailSectionFirmware) {
        QCYFirmwareVersion *version = [self isCurrentDeviceActive] ? self.bleManager.firmwareVersion : nil;
        switch (indexPath.row) {
            case 0:
                cell.textLabel.text = @"Left Earbud";
                cell.detailTextLabel.text = (version && version.isValid) ? version.leftVersion : @"--";
                break;
            case 1:
                cell.textLabel.text = @"Right Earbud";
                if (!version || !version.isValid) {
                    cell.detailTextLabel.text = @"--";
                } else if (version.hasRightVersion) {
                    cell.detailTextLabel.text = version.rightVersion;
                } else {
                    cell.detailTextLabel.text = @"N/A (3B)";
                }
                break;
            case 2:
                cell.textLabel.text = @"Raw Bytes";
                cell.detailTextLabel.text = version ? QCYHexStringFromData(version.rawData) : @"--";
                break;
            default:
                break;
        }
        return cell;
    }

    return cell;
}

#pragma mark - UITableViewDelegate

- (CGFloat)tableView:(UITableView *)tableView heightForRowAtIndexPath:(NSIndexPath *)indexPath {
    (void)tableView;
    if ((QCYDetailSection)indexPath.section == QCYDetailSectionTouchControls && indexPath.row == 7) {
        return 58.0f;
    }
    return 44.0f;
}

- (void)tableView:(UITableView *)tableView didSelectRowAtIndexPath:(NSIndexPath *)indexPath {
    [tableView deselectRowAtIndexPath:indexPath animated:YES];
    QCYDetailSection sec = (QCYDetailSection)indexPath.section;

    if (sec == QCYDetailSectionConnection && indexPath.row == 2) {
        NSInteger pState = (NSInteger)self.device.peripheral.state;
        BOOL isBusyOrConnected = (pState == CBPeripheralStateConnected ||
                                  pState == CBPeripheralStateConnecting ||
                                  ([self isCurrentDeviceActive] && self.bleManager.isRetryingConnection));
        if (isBusyOrConnected) {
            [self.bleManager disconnectActiveDevice];
        } else {
            [self.bleManager connectToDevice:self.device];
        }
        [self updateNavButtons];
        [self.tableView reloadData];
        return;
    }

    if (sec == QCYDetailSectionNoiseControl && indexPath.row < 3) {
        if (![self isCurrentDeviceReady]) {
            return;
        }
        QCYANCMode mode = [self ancModeForRow:indexPath.row];
        [self.bleManager setANCMode:mode];
        [self.tableView reloadData];
        return;
    }

    if (sec == QCYDetailSectionEQPresets && indexPath.row < QCYEQPresetCount) {
        if (![self canSendEQPreset]) {
            return;
        }
        QCYEQPreset preset = (QCYEQPreset)indexPath.row;
        [self.bleManager sendEQPreset:preset];
        [self.tableView reloadData];
        return;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row < 6) {
        if (![self canWriteTouchControls]) {
            return;
        }
        QCYTouchSlot slot = (QCYTouchSlot)(indexPath.row + 1);
        QCYTouchControlMap *map = self.bleManager.touchControlMap;
        BOOL hasAction = map ? [map hasActionForSlot:slot] : NO;
        uint8_t currentActionByte = hasAction ? [map actionByteForSlot:slot] : 0x00;

        __weak typeof(self) weakSelf = self;
        QCYTouchActionPickerViewController *picker =
            [[QCYTouchActionPickerViewController alloc] initWithSlot:slot
                                                   currentActionByte:currentActionByte
                                                    hasCurrentAction:hasAction
                                                            onSelect:^(QCYTouchAction action) {
            __strong typeof(weakSelf) strongSelf = weakSelf;
            if (strongSelf) {
                [strongSelf.bleManager setTouchSlot:slot action:action];
                [strongSelf.tableView reloadData];
            }
        }];
        [self.navigationController pushViewController:picker animated:YES];
        return;
    }

    if (sec == QCYDetailSectionTouchControls && indexPath.row == 8) {
        if (![self canRestoreTouchBackup]) {
            return;
        }
        NSString *hex = QCYHexStringFromData(self.bleManager.backupStore.savedTouchData);
        NSString *msg = [NSString stringWithFormat:@"Restore slots 0x01\u20130x06 from your saved backup?\n\n000D backup:\n%@",
                         hex];
        UIAlertView *alert = [[UIAlertView alloc] initWithTitle:@"Restore Touch Backup"
                                                        message:msg
                                                       delegate:self
                                              cancelButtonTitle:@"Cancel"
                                              otherButtonTitles:@"Restore", nil];
        [alert show];
    }
}

#pragma mark - UIAlertViewDelegate

- (void)alertView:(UIAlertView *)alertView clickedButtonAtIndex:(NSInteger)buttonIndex {
    (void)alertView;
    if (buttonIndex == 1 && [self canRestoreTouchBackup]) {
        [self.bleManager restoreTouchBackup];
        [self.tableView reloadData];
    }
}

#pragma mark - QCYBLEManagerDelegate

- (void)bleManagerDidUpdateState:(QCYBLEManager *)manager {
    (void)manager;
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (void)bleManagerDidUpdateActiveDevice:(QCYBLEManager *)manager {
    (void)manager;
    self.title = (self.device.name.length > 0) ? self.device.name : @"QCY Earbuds";
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (void)bleManagerDidUpdateStatus:(QCYBLEManager *)manager {
    (void)manager;
    [self updateNavButtons];
    [self.tableView reloadData];
}

@end
