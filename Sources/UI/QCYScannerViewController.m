#import "QCYScannerViewController.h"
#import "QCYPeripheralDetailViewController.h"
#import "QCYLogViewController.h"
#import "../Protocol/QCYProtocolConstants.h"
#import "../App/QCYStartupLog.h"

typedef NS_ENUM(NSInteger, QCYScannerSection) {
    QCYScannerSectionBluetooth = 0,
    QCYScannerSectionConnectedSystem,
    QCYScannerSectionQCYMatches,
    QCYScannerSectionCount
};

@interface QCYScannerViewController ()

@property (strong, nonatomic) QCYBLEManager *bleManager;
@property (strong, nonatomic) UIBarButtonItem *scanButtonItem;

@end

@implementation QCYScannerViewController

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager {
    self = [super initWithStyle:UITableViewStyleGrouped];
    if (self) {
        _bleManager = bleManager;
        self.title = @"QCY Earbuds";
    }
    return self;
}

- (void)viewDidLoad {
    [super viewDidLoad];
    QCYStartupLog("QCYScannerViewController viewDidLoad");
    self.view.backgroundColor = [UIColor groupTableViewBackgroundColor];

    self.navigationItem.leftBarButtonItem = [[UIBarButtonItem alloc] initWithTitle:@"Log"
                                                                             style:UIBarButtonItemStylePlain
                                                                            target:self
                                                                            action:@selector(openLogTapped:)];

    self.scanButtonItem = [[UIBarButtonItem alloc] initWithTitle:@"Scan"
                                                           style:UIBarButtonItemStylePlain
                                                          target:self
                                                          action:@selector(scanToggleTapped:)];
    self.navigationItem.rightBarButtonItem = self.scanButtonItem;

    [self updateNavButtons];
}

- (void)viewWillAppear:(BOOL)animated {
    [super viewWillAppear:animated];
    QCYStartupLog("QCYScannerViewController viewWillAppear");
    self.bleManager.delegate = self;
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (void)updateNavButtons {
    self.scanButtonItem.title = self.bleManager.isScanning ? @"Stop" : @"Scan";
    self.scanButtonItem.enabled = (self.bleManager.centralState == CBCentralManagerStatePoweredOn);
}

#pragma mark - Actions

- (void)openLogTapped:(id)sender {
    (void)sender;
    QCYLogViewController *logVC = [[QCYLogViewController alloc] initWithBLEManager:self.bleManager];
    [self.navigationController pushViewController:logVC animated:YES];
}

- (void)scanToggleTapped:(id)sender {
    (void)sender;
    if (self.bleManager.isScanning) {
        [self.bleManager stopScan];
    } else {
        [self.bleManager startScan];
    }
    [self updateNavButtons];
    [self.tableView reloadData];
}

#pragma mark - Helpers

- (NSArray *)devicesForSection:(QCYScannerSection)section {
    switch (section) {
        case QCYScannerSectionConnectedSystem:
            return self.bleManager.connectedSystemDevices;
        case QCYScannerSectionQCYMatches:
            return self.bleManager.qcyScannedDevices;
        case QCYScannerSectionBluetooth:
        case QCYScannerSectionCount:
            return @[];
    }
    return @[];
}

#pragma mark - UITableViewDataSource

- (NSInteger)numberOfSectionsInTableView:(UITableView *)tableView {
    (void)tableView;
    return QCYScannerSectionCount;
}

- (NSInteger)tableView:(UITableView *)tableView numberOfRowsInSection:(NSInteger)section {
    (void)tableView;
    QCYScannerSection sec = (QCYScannerSection)section;
    if (sec == QCYScannerSectionBluetooth) {
        return 3;
    }
    NSArray *devices = [self devicesForSection:sec];
    return (devices.count > 0) ? (NSInteger)devices.count : 1;
}

- (NSString *)tableView:(UITableView *)tableView titleForHeaderInSection:(NSInteger)section {
    (void)tableView;
    switch ((QCYScannerSection)section) {
        case QCYScannerSectionBluetooth:
            return @"Bluetooth";
        case QCYScannerSectionConnectedSystem:
            return @"Connected (System)";
        case QCYScannerSectionQCYMatches:
            return @"QCY Earbuds";
        case QCYScannerSectionCount:
            return nil;
    }
    return nil;
}

- (NSString *)tableView:(UITableView *)tableView titleForFooterInSection:(NSInteger)section {
    (void)tableView;
    if ((QCYScannerSection)section == QCYScannerSectionConnectedSystem) {
        return @"Queried via retrieveConnectedPeripheralsWithServices: (A001, 7033, A002).";
    }
    if ((QCYScannerSection)section == QCYScannerSectionQCYMatches) {
        return @"Only QCY devices (0x521C / 0x522C / A001 / QCY name) are shown. Tap to connect with automatic retry.";
    }
    return nil;
}

- (UITableViewCell *)tableView:(UITableView *)tableView cellForRowAtIndexPath:(NSIndexPath *)indexPath {
    QCYScannerSection sec = (QCYScannerSection)indexPath.section;

    if (sec == QCYScannerSectionBluetooth) {
        if (indexPath.row == 2) {
            static NSString *const kActionCellID = @"QCYScanActionCell";
            UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kActionCellID];
            if (!cell) {
                cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleDefault reuseIdentifier:kActionCellID];
            }
            cell.textLabel.text = @"Check Connected Again";
            cell.textLabel.textAlignment = NSTextAlignmentCenter;
            cell.textLabel.textColor = self.view.tintColor;
            cell.selectionStyle = UITableViewCellSelectionStyleDefault;
            return cell;
        }

        static NSString *const kStateCellID = @"QCYScanStateCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kStateCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kStateCellID];
        }
        cell.selectionStyle = UITableViewCellSelectionStyleNone;

        if (indexPath.row == 0) {
            cell.textLabel.text = @"State";
            cell.detailTextLabel.text = QCYCentralStateDescription(self.bleManager.centralState);
        } else {
            cell.textLabel.text = @"Status";
            if (self.bleManager.isScanning) {
                cell.detailTextLabel.text = @"Scanning...";
            } else if (self.bleManager.activeDevice &&
                       (self.bleManager.isGATTReady || self.bleManager.isRetryingConnection)) {
                cell.detailTextLabel.text = self.bleManager.connectionStatusText;
            } else {
                cell.detailTextLabel.text = @"Idle";
            }
        }
        return cell;
    }

    NSArray *devices = [self devicesForSection:sec];
    if (devices.count == 0) {
        static NSString *const kEmptyCellID = @"QCYScanEmptyCell";
        UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kEmptyCellID];
        if (!cell) {
            cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleDefault reuseIdentifier:kEmptyCellID];
        }
        cell.selectionStyle = UITableViewCellSelectionStyleNone;
        cell.textLabel.textColor = [UIColor grayColor];
        if (sec == QCYScannerSectionConnectedSystem) {
            cell.textLabel.text = @"None found";
        } else {
            cell.textLabel.text = self.bleManager.isScanning ? @"Scanning for QCY earbuds..." : @"No QCY earbuds found";
        }
        return cell;
    }

    static NSString *const kDeviceCellID = @"QCYScanDeviceCell";
    UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kDeviceCellID];
    if (!cell) {
        cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleSubtitle reuseIdentifier:kDeviceCellID];
    }
    cell.accessoryType = UITableViewCellAccessoryDisclosureIndicator;
    cell.selectionStyle = UITableViewCellSelectionStyleDefault;
    cell.detailTextLabel.textColor = [UIColor grayColor];

    QCYDiscoveredDevice *device = devices[(NSUInteger)indexPath.row];
    cell.textLabel.text = device.name;

    NSMutableArray *parts = [NSMutableArray array];
    if (device.matchReason.length > 0) {
        [parts addObject:device.matchReason];
    }
    if (device.hasVendorID) {
        [parts addObject:[NSString stringWithFormat:@"VID 0x%04X", device.vendorID]];
    }
    if (device.rssi) {
        [parts addObject:[NSString stringWithFormat:@"%@ dBm", device.rssi]];
    }
    if (device.peripheral.state == CBPeripheralStateConnected) {
        [parts addObject:@"Connected"];
    }

    cell.detailTextLabel.text = (parts.count > 0) ? [parts componentsJoinedByString:@" | "] : device.identifierString;
    return cell;
}

#pragma mark - UITableViewDelegate

- (void)tableView:(UITableView *)tableView didSelectRowAtIndexPath:(NSIndexPath *)indexPath {
    [tableView deselectRowAtIndexPath:indexPath animated:YES];
    QCYScannerSection sec = (QCYScannerSection)indexPath.section;

    if (sec == QCYScannerSectionBluetooth) {
        if (indexPath.row == 2) {
            [self.bleManager refreshConnectedPeripherals];
            [self.tableView reloadData];
        }
        return;
    }

    NSArray *devices = [self devicesForSection:sec];
    if (devices.count == 0 || (NSUInteger)indexPath.row >= devices.count) {
        return;
    }

    QCYDiscoveredDevice *device = devices[(NSUInteger)indexPath.row];
    QCYPeripheralDetailViewController *detailVC =
        [[QCYPeripheralDetailViewController alloc] initWithBLEManager:self.bleManager device:device];
    [self.navigationController pushViewController:detailVC animated:YES];
}

#pragma mark - QCYBLEManagerDelegate

- (void)bleManagerDidUpdateState:(QCYBLEManager *)manager {
    (void)manager;
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (void)bleManagerDidUpdateDevices:(QCYBLEManager *)manager {
    (void)manager;
    [self updateNavButtons];
    [self.tableView reloadData];
}

- (void)bleManagerDidUpdateActiveDevice:(QCYBLEManager *)manager {
    (void)manager;
    [self updateNavButtons];
    [self.tableView reloadData];
}

@end
