#import <Foundation/Foundation.h>
#import <CoreBluetooth/CoreBluetooth.h>

@interface QCYDiscoveredDevice : NSObject

@property (strong, nonatomic) CBPeripheral *peripheral;
@property (copy, nonatomic) NSString *identifierString;
@property (copy, nonatomic) NSString *name;
@property (strong, nonatomic) NSNumber *rssi;
@property (assign, nonatomic) BOOL fromRetrieveConnected;
@property (assign, nonatomic) BOOL isQCYMatch;
@property (copy, nonatomic) NSString *matchReason;
@property (assign, nonatomic) BOOL hasManufacturerData;
@property (assign, nonatomic) uint16_t companyID;
@property (assign, nonatomic) BOOL hasVendorID;
@property (assign, nonatomic) uint16_t vendorID;
@property (copy, nonatomic) NSData *manufacturerData;
@property (copy, nonatomic) NSArray *advertisedServiceUUIDs;
@property (strong, nonatomic) NSNumber *isConnectable;

- (instancetype)initWithPeripheral:(CBPeripheral *)peripheral;
- (void)updateWithAdvertisementData:(NSDictionary *)advertisementData RSSI:(NSNumber *)rssi;
- (void)markAsRetrieveConnected;

@end
