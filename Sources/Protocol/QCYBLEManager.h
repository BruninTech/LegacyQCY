#import <Foundation/Foundation.h>
#import <CoreBluetooth/CoreBluetooth.h>
#import "QCYDiscoveredDevice.h"
#import "QCYModels.h"
#import "QCYEQPresets.h"
#import "QCYTouchControls.h"
#import "QCYBackupStore.h"

@class QCYBLEManager;

@protocol QCYBLEManagerDelegate <NSObject>
@optional
- (void)bleManagerDidUpdateState:(QCYBLEManager *)manager;
- (void)bleManagerDidUpdateDevices:(QCYBLEManager *)manager;
- (void)bleManagerDidUpdateActiveDevice:(QCYBLEManager *)manager;
- (void)bleManagerDidUpdateStatus:(QCYBLEManager *)manager;
- (void)bleManagerDidUpdateLog:(QCYBLEManager *)manager;
@end

@interface QCYBLEManager : NSObject <CBCentralManagerDelegate, CBPeripheralDelegate>

@property (weak, nonatomic) id<QCYBLEManagerDelegate> delegate;
@property (assign, nonatomic, readonly) NSInteger centralState;
@property (assign, nonatomic, readonly, getter=isScanning) BOOL scanning;
@property (strong, nonatomic, readonly) QCYDiscoveredDevice *activeDevice;
@property (assign, nonatomic, readonly) BOOL isDiscoveringGATT;
@property (assign, nonatomic, readonly) BOOL isGATTReady;
@property (assign, nonatomic, readonly) BOOL isRetryingConnection;
@property (assign, nonatomic, readonly) NSUInteger connectRetryCount;
@property (assign, nonatomic, readonly) NSUInteger maxConnectRetries;
@property (copy, nonatomic, readonly) NSString *connectionStatusText;

@property (copy, nonatomic, readonly) NSArray *connectedSystemDevices;
@property (copy, nonatomic, readonly) NSArray *qcyScannedDevices;
@property (copy, nonatomic, readonly) NSArray *a001Characteristics;
@property (strong, nonatomic, readonly) QCYBatteryStatus *batteryStatus;
@property (strong, nonatomic, readonly) QCYFirmwareVersion *firmwareVersion;
@property (strong, nonatomic, readonly) QCYANCState *ancState;
@property (assign, nonatomic, readonly) QCYANCMode pendingANCMode;
@property (copy, nonatomic, readonly) NSString *ancStatusText;

@property (strong, nonatomic, readonly) QCYBackupStore *backupStore;
@property (copy, nonatomic, readonly) NSData *currentEQ000BData;
@property (copy, nonatomic, readonly) NSData *currentTouch000DData;
@property (assign, nonatomic, readonly) BOOL isEQWriteInProgress;
@property (assign, nonatomic, readonly) BOOL hasSentEQPreset;
@property (assign, nonatomic, readonly) QCYEQPreset lastSentEQPreset;
@property (copy, nonatomic, readonly) NSString *eqStatusText;

@property (strong, nonatomic, readonly) QCYTouchControlMap *touchControlMap;
@property (assign, nonatomic, readonly) BOOL isTouchWriteInProgress;
@property (copy, nonatomic, readonly) NSString *touchStatusText;
@property (copy, nonatomic, readonly) NSString *lastTouchTableHex;

@property (copy, nonatomic, readonly) NSString *logText;

- (void)refreshConnectedPeripherals;
- (void)startScan;
- (void)stopScan;
- (void)connectToDevice:(QCYDiscoveredDevice *)device;
- (void)disconnectActiveDevice;
- (void)refreshAllState;
- (void)refreshBatteryAndVersion;
- (void)setANCMode:(QCYANCMode)mode;
- (void)sendEQPreset:(QCYEQPreset)preset;
- (void)setTouchSlot:(QCYTouchSlot)slot action:(QCYTouchAction)action;
- (void)restoreTouchBackup;
- (void)clearLog;

@end
