#import "QCYDiscoveredDevice.h"
#import "QCYProtocolConstants.h"

@implementation QCYDiscoveredDevice

- (instancetype)initWithPeripheral:(CBPeripheral *)peripheral {
    self = [super init];
    if (self) {
        _peripheral = peripheral;
        _identifierString = peripheral.identifier ? [peripheral.identifier UUIDString] : @"<unknown>";
        _name = (peripheral.name.length > 0) ? [peripheral.name copy] : @"<Unnamed>";
        _advertisedServiceUUIDs = @[];
    }
    return self;
}

- (void)markAsRetrieveConnected {
    self.fromRetrieveConnected = YES;
    self.isQCYMatch = YES;
    if (self.peripheral.name.length > 0) {
        self.name = self.peripheral.name;
    } else if (self.hasVendorID && self.vendorID == QCYVendorIDMeloBudsPro) {
        self.name = @"QCY MeloBuds Pro";
    } else if ([self.name isEqualToString:@"<Unnamed>"]) {
        self.name = @"QCY Device";
    }
    if (self.matchReason.length == 0) {
        self.matchReason = @"Connected";
    }
}

- (void)updateWithAdvertisementData:(NSDictionary *)advertisementData RSSI:(NSNumber *)rssi {
    self.rssi = rssi;

    NSString *localName = advertisementData[CBAdvertisementDataLocalNameKey];
    if ([localName isKindOfClass:[NSString class]] && localName.length > 0) {
        self.name = localName;
    } else if (self.peripheral.name.length > 0) {
        self.name = self.peripheral.name;
    }

    NSNumber *connectable = advertisementData[CBAdvertisementDataIsConnectable];
    if ([connectable isKindOfClass:[NSNumber class]]) {
        self.isConnectable = connectable;
    }

    NSMutableArray *reasons = [NSMutableArray array];

    NSData *mfgData = advertisementData[CBAdvertisementDataManufacturerDataKey];
    if ([mfgData isKindOfClass:[NSData class]] && mfgData.length > 0) {
        self.hasManufacturerData = YES;
        self.manufacturerData = mfgData;
        if (mfgData.length >= 2) {
            const uint8_t *bytes = (const uint8_t *)mfgData.bytes;
            uint16_t cid = (uint16_t)bytes[0] | ((uint16_t)bytes[1] << 8);
            self.companyID = cid;
            if (cid == QCYManufacturerIDPrimary || cid == QCYManufacturerIDAlternate) {
                if (cid == QCYManufacturerIDPrimary) {
                    [reasons addObject:@"Company 0x521C"];
                } else {
                    [reasons addObject:@"Company 0x522C"];
                }
                if (mfgData.length >= 4) {
                    self.hasVendorID = YES;
                    self.vendorID = ((uint16_t)bytes[2] << 8) | (uint16_t)bytes[3];
                }
            }
        }
    }

    NSMutableArray *formattedServices = [NSMutableArray array];
    NSArray *serviceUUIDs = advertisementData[CBAdvertisementDataServiceUUIDsKey];
    if ([serviceUUIDs isKindOfClass:[NSArray class]]) {
        for (CBUUID *uuid in serviceUUIDs) {
            if (![uuid isKindOfClass:[CBUUID class]]) {
                continue;
            }
            NSString *formatted = QCYFormatCBUUID(uuid);
            [formattedServices addObject:formatted];

            if (QCYUUIDMatchesShortCode(uuid, QCYServiceUUIDPrimary)) {
                [reasons addObject:@"Service A001"];
            } else if (QCYUUIDMatchesShortCode(uuid, QCYServiceUUIDSecondary)) {
                [reasons addObject:@"Service 7033"];
            } else if (QCYUUIDMatchesShortCode(uuid, QCYServiceUUIDJL)) {
                [reasons addObject:@"Service A002"];
            }
        }
    }
    self.advertisedServiceUUIDs = formattedServices;

    NSString *lowerName = [self.name lowercaseString];
    if ([lowerName rangeOfString:@"qcy"].location != NSNotFound ||
        [lowerName rangeOfString:@"melobuds"].location != NSNotFound) {
        [reasons addObject:@"Name"];
    }

    if (reasons.count > 0) {
        self.isQCYMatch = YES;
        self.matchReason = [reasons componentsJoinedByString:@", "];

        if ([self.name isEqualToString:@"<Unnamed>"] || self.name.length == 0) {
            if (self.hasVendorID && self.vendorID == QCYVendorIDMeloBudsPro) {
                self.name = @"QCY MeloBuds Pro";
            } else if (self.hasVendorID) {
                self.name = [NSString stringWithFormat:@"QCY Device (0x%04X)", self.vendorID];
            } else {
                self.name = @"QCY Device";
            }
        }
    }
}

@end
