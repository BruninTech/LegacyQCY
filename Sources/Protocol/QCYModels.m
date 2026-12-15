#import "QCYModels.h"
#import "QCYFrameCodec.h"
#import "QCYProtocolConstants.h"

static NSString *QCYFormatRawHex(NSData *data) {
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

@implementation QCYBatteryStatus

+ (instancetype)batteryStatusFromData:(NSData *)data {
    return [[self alloc] initWithData:data];
}

- (instancetype)initWithData:(NSData *)data {
    self = [super init];
    if (self) {
        _rawData = data ? [data copy] : [NSData data];
        NSUInteger len = _rawData.length;
        _isValid = (len >= 3);
        _isUnexpectedLength = (len != 3);

        if (_isValid) {
            const uint8_t *bytes = (const uint8_t *)_rawData.bytes;
            _leftRaw = bytes[0];
            _rightRaw = bytes[1];
            _caseRaw = bytes[2];

            _leftPercent = (NSInteger)(_leftRaw & 0x7F);
            _rightPercent = (NSInteger)(_rightRaw & 0x7F);
            _casePercent = (NSInteger)(_caseRaw & 0x7F);

            _leftCharging = ((_leftRaw & 0x80) != 0);
            _rightCharging = ((_rightRaw & 0x80) != 0);
            _caseCharging = ((_caseRaw & 0x80) != 0);
        }
    }
    return self;
}

- (NSString *)formattedSlotForRaw:(uint8_t)raw
                          percent:(NSInteger)percent
                         charging:(BOOL)charging {
    if (!self.isValid) {
        return @"--";
    }
    if (raw == 0x00) {
        return @"\u2014";
    }
    if (charging) {
        return [NSString stringWithFormat:@"%ld%% (Charging)", (long)percent];
    }
    return [NSString stringWithFormat:@"%ld%%", (long)percent];
}

- (NSString *)logSlotForRaw:(uint8_t)raw
                    percent:(NSInteger)percent
                   charging:(BOOL)charging {
    if (raw == 0x00) {
        return @"\u2014 (0x00)";
    }
    return [NSString stringWithFormat:@"%ld%% (chg=%@, 0x%02X)",
            (long)percent, charging ? @"YES" : @"NO", raw];
}

- (NSString *)logSummary {
    NSString *rawHex = QCYFormatRawHex(self.rawData);
    if (!self.isValid) {
        return [NSString stringWithFormat:@"raw=[%@] (%lu bytes) -> INVALID (expected >= 3 bytes)",
                rawHex, (unsigned long)self.rawData.length];
    }

    NSMutableString *summary = [NSMutableString stringWithFormat:
        @"raw=[%@] -> L: %@ | R: %@ | Case: %@",
        rawHex,
        [self logSlotForRaw:self.leftRaw percent:self.leftPercent charging:self.leftCharging],
        [self logSlotForRaw:self.rightRaw percent:self.rightPercent charging:self.rightCharging],
        [self logSlotForRaw:self.caseRaw percent:self.casePercent charging:self.caseCharging]];

    if (self.isUnexpectedLength) {
        [summary appendFormat:@" [WARN: unexpected length %lu != 3]", (unsigned long)self.rawData.length];
    }
    return [summary copy];
}

@end

@implementation QCYFirmwareVersion

+ (instancetype)firmwareVersionFromData:(NSData *)data {
    return [[self alloc] initWithData:data];
}

- (instancetype)initWithData:(NSData *)data {
    self = [super init];
    if (self) {
        _rawData = data ? [data copy] : [NSData data];
        NSUInteger len = _rawData.length;
        _isValid = (len >= 3);
        _hasRightVersion = (len >= 6);
        _isUnexpectedLength = (len != 3 && len != 6);

        if (_isValid) {
            const uint8_t *bytes = (const uint8_t *)_rawData.bytes;
            _leftVersion = [NSString stringWithFormat:@"%u.%u.%u",
                            bytes[0], bytes[1], bytes[2]];
            if (_hasRightVersion) {
                _rightVersion = [NSString stringWithFormat:@"%u.%u.%u",
                                 bytes[3], bytes[4], bytes[5]];
            }
        }
    }
    return self;
}

- (NSString *)logSummary {
    NSString *rawHex = QCYFormatRawHex(self.rawData);
    if (!self.isValid) {
        return [NSString stringWithFormat:@"raw=[%@] (%lu bytes) -> INVALID (expected >= 3 bytes)",
                rawHex, (unsigned long)self.rawData.length];
    }

    NSMutableString *summary = [NSMutableString stringWithFormat:@"raw=[%@] -> Left: %@",
                                rawHex, self.leftVersion];
    if (self.hasRightVersion) {
        [summary appendFormat:@" | Right: %@", self.rightVersion];
    } else {
        [summary appendString:@" | Right: N/A (3-byte payload)"];
    }

    if (self.isUnexpectedLength) {
        [summary appendFormat:@" [WARN: unexpected length %lu]", (unsigned long)self.rawData.length];
    }
    return [summary copy];
}

@end

@implementation QCYANCState

+ (instancetype)ancStateFromTripletMode:(uint8_t)mode
                               subScene:(uint8_t)subScene
                             noiseValue:(uint8_t)noiseValue {
    return [[self alloc] initWithTripletMode:mode subScene:subScene noiseValue:noiseValue];
}

+ (instancetype)defaultStateForTopLevelMode:(QCYANCMode)mode {
    switch (mode) {
        case QCYANCModeANC:
            return [self ancStateFromTripletMode:0x01 subScene:0x05 noiseValue:0x00];
        case QCYANCModeTransparency:
            return [self ancStateFromTripletMode:0x03 subScene:0x02 noiseValue:0x00];
        case QCYANCModeOff:
            return [self ancStateFromTripletMode:0x02 subScene:0x00 noiseValue:0x00];
        case QCYANCModeUnknown:
        default:
            return nil;
    }
}

+ (NSData *)writeFrameForTopLevelMode:(QCYANCMode)mode {
    uint8_t triplet[3] = { 0, 0, 0 };
    switch (mode) {
        case QCYANCModeANC:
            triplet[0] = 0x01;
            triplet[1] = 0x05;
            triplet[2] = 0x00;
            break;
        case QCYANCModeTransparency:
            triplet[0] = 0x03;
            triplet[1] = 0x02;
            triplet[2] = 0x00;
            break;
        case QCYANCModeOff:
            triplet[0] = 0x02;
            triplet[1] = 0x00;
            triplet[2] = 0x00;
            break;
        case QCYANCModeUnknown:
        default:
            return nil;
    }

    NSData *params = [NSData dataWithBytes:triplet length:3];
    return [QCYFrameCodec encodeOpcode:QCYOpcodeANCSetting params:params];
}

+ (NSString *)displayNameForTopLevelMode:(QCYANCMode)mode {
    switch (mode) {
        case QCYANCModeANC:
            return @"ANC (Adaptive)";
        case QCYANCModeTransparency:
            return @"Transparency";
        case QCYANCModeOff:
            return @"Off (Normal)";
        case QCYANCModeUnknown:
        default:
            return @"Unknown";
    }
}

- (instancetype)initWithTripletMode:(uint8_t)mode
                           subScene:(uint8_t)subScene
                         noiseValue:(uint8_t)noiseValue {
    self = [super init];
    if (self) {
        _modeByte = mode;
        _subSceneByte = subScene;
        _noiseValueByte = noiseValue;
        _tripletHex = [NSString stringWithFormat:@"%02X %02X %02X", mode, subScene, noiseValue];

        if (mode == 0x01) {
            _topLevelMode = QCYANCModeANC;
            switch (subScene) {
                case 0x05:
                    _sceneDescription = @"ANC (Adaptive)";
                    break;
                case 0x01:
                    _sceneDescription = [NSString stringWithFormat:@"ANC (Indoor L%u)", (unsigned)(noiseValue + 1)];
                    break;
                case 0x02:
                    _sceneDescription = [NSString stringWithFormat:@"ANC (Commute L%u)", (unsigned)(noiseValue + 1)];
                    break;
                case 0x03:
                    _sceneDescription = [NSString stringWithFormat:@"ANC (Noisy L%u)", (unsigned)(noiseValue + 1)];
                    break;
                case 0x04:
                    _sceneDescription = @"ANC (Wind)";
                    break;
                default:
                    _sceneDescription = [NSString stringWithFormat:@"ANC (%@)", _tripletHex];
                    break;
            }
        } else if (mode == 0x03) {
            _topLevelMode = QCYANCModeTransparency;
            if (subScene == 0x02) {
                _sceneDescription = @"Transparency (Vocal)";
            } else if (subScene == 0x01) {
                _sceneDescription = [NSString stringWithFormat:@"Transparency (Ambient L%u)", (unsigned)noiseValue];
            } else {
                _sceneDescription = [NSString stringWithFormat:@"Transparency (%@)", _tripletHex];
            }
        } else if (mode == 0x02 && subScene == 0x00 && noiseValue == 0x00) {
            _topLevelMode = QCYANCModeOff;
            _sceneDescription = @"Off (Normal)";
        } else {
            _topLevelMode = QCYANCModeUnknown;
            _sceneDescription = [NSString stringWithFormat:@"Unknown (%@)", _tripletHex];
        }
    }
    return self;
}

@end
