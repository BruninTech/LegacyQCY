#import "QCYProtocolConstants.h"

uint16_t const QCYManufacturerIDPrimary = 0x521C;
uint16_t const QCYManufacturerIDAlternate = 0x522C;

uint16_t const QCYVendorIDMeloBudsPro = 0x4D4A;

NSString * const QCYServiceUUIDPrimary = @"A001";
NSString * const QCYServiceUUIDSecondary = @"7033";
NSString * const QCYServiceUUIDJL = @"A002";

NSString * const QCYCharUUIDCommand = @"1001";
NSString * const QCYCharUUIDNotify = @"1002";
NSString * const QCYCharUUIDVersion = @"0007";
NSString * const QCYCharUUIDBattery = @"0008";
NSString * const QCYCharUUIDEQ = @"000B";
NSString * const QCYCharUUIDKeyFunc = @"000D";

uint8_t const QCYFrameHeaderByte = 0xFF;
uint8_t const QCYOpcodeANCSetting = 0x17;
uint8_t const QCYOpcodeMultiEQ2 = 0x22;
uint8_t const QCYOpcodeANCResult = 0x28;

NSArray *QCYRetrieveConnectedServiceUUIDStrings(void) {
    return @[
        QCYServiceUUIDPrimary,
        QCYServiceUUIDSecondary,
        QCYServiceUUIDJL
    ];
}

NSString *QCYFormatCBUUID(CBUUID *uuid) {
    if (!uuid || !uuid.data) {
        return @"<nil>";
    }

    NSData *data = uuid.data;
    const uint8_t *bytes = (const uint8_t *)data.bytes;
    NSUInteger length = data.length;

    if (length == 2) {
        return [NSString stringWithFormat:@"%02X%02X", bytes[0], bytes[1]];
    }
    if (length == 4) {
        return [NSString stringWithFormat:@"%02X%02X%02X%02X",
                bytes[0], bytes[1], bytes[2], bytes[3]];
    }
    if (length == 16) {
        return [NSString stringWithFormat:
                @"%02X%02X%02X%02X-%02X%02X-%02X%02X-%02X%02X-%02X%02X%02X%02X%02X%02X",
                bytes[0], bytes[1], bytes[2], bytes[3],
                bytes[4], bytes[5],
                bytes[6], bytes[7],
                bytes[8], bytes[9],
                bytes[10], bytes[11], bytes[12], bytes[13], bytes[14], bytes[15]];
    }

    NSMutableString *hex = [NSMutableString stringWithCapacity:length * 2];
    for (NSUInteger i = 0; i < length; i++) {
        [hex appendFormat:@"%02X", bytes[i]];
    }
    return [hex copy];
}

BOOL QCYUUIDMatchesShortCode(CBUUID *uuid, NSString *shortHex4) {
    if (!uuid || shortHex4.length == 0) {
        return NO;
    }

    NSString *formatted = [QCYFormatCBUUID(uuid) uppercaseString];
    NSString *target = [shortHex4 uppercaseString];

    if ([formatted isEqualToString:target]) {
        return YES;
    }

    NSString *basePrefix = [NSString stringWithFormat:@"0000%@-", target];
    return [formatted hasPrefix:basePrefix] &&
           [formatted hasSuffix:@"-0000-1000-8000-00805F9B34FB"];
}

NSString *QCYHexStringFromData(NSData *data) {
    if (!data || data.length == 0) {
        return @"<empty>";
    }

    const uint8_t *bytes = (const uint8_t *)data.bytes;
    NSMutableString *hex = [NSMutableString stringWithCapacity:data.length * 3];
    for (NSUInteger i = 0; i < data.length; i++) {
        if (i > 0) {
            [hex appendString:@" "];
        }
        [hex appendFormat:@"%02X", bytes[i]];
    }
    return [hex copy];
}

NSString *QCYFormatCharacteristicProperties(CBCharacteristicProperties properties) {
    NSMutableArray *flags = [NSMutableArray array];

    if (properties & CBCharacteristicPropertyBroadcast) {
        [flags addObject:@"Broadcast"];
    }
    if (properties & CBCharacteristicPropertyRead) {
        [flags addObject:@"Read"];
    }
    if (properties & CBCharacteristicPropertyWriteWithoutResponse) {
        [flags addObject:@"WriteNoResp"];
    }
    if (properties & CBCharacteristicPropertyWrite) {
        [flags addObject:@"Write"];
    }
    if (properties & CBCharacteristicPropertyNotify) {
        [flags addObject:@"Notify"];
    }
    if (properties & CBCharacteristicPropertyIndicate) {
        [flags addObject:@"Indicate"];
    }
    if (properties & CBCharacteristicPropertyAuthenticatedSignedWrites) {
        [flags addObject:@"AuthSignedWrite"];
    }
    if (properties & CBCharacteristicPropertyExtendedProperties) {
        [flags addObject:@"ExtProps"];
    }
    if (properties & CBCharacteristicPropertyNotifyEncryptionRequired) {
        [flags addObject:@"NotifyEnc"];
    }
    if (properties & CBCharacteristicPropertyIndicateEncryptionRequired) {
        [flags addObject:@"IndicateEnc"];
    }

    NSString *joined = (flags.count > 0) ? [flags componentsJoinedByString:@", "] : @"None";
    return [NSString stringWithFormat:@"%@ (0x%02lX)", joined, (unsigned long)properties];
}

NSString *QCYCentralStateDescription(NSInteger state) {
    switch (state) {
        case CBCentralManagerStateUnknown:
            return @"Unknown";
        case CBCentralManagerStateResetting:
            return @"Resetting";
        case CBCentralManagerStateUnsupported:
            return @"Unsupported";
        case CBCentralManagerStateUnauthorized:
            return @"Unauthorized";
        case CBCentralManagerStatePoweredOff:
            return @"Powered Off";
        case CBCentralManagerStatePoweredOn:
            return @"Powered On";
        default:
            return [NSString stringWithFormat:@"State(%ld)", (long)state];
    }
}

NSString *QCYPeripheralStateDescription(NSInteger state) {
    switch (state) {
        case CBPeripheralStateDisconnected:
            return @"Disconnected";
        case CBPeripheralStateConnecting:
            return @"Connecting";
        case CBPeripheralStateConnected:
            return @"Connected";
        default:
            return [NSString stringWithFormat:@"State(%ld)", (long)state];
    }
}
