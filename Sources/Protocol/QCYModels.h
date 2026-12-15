#import <Foundation/Foundation.h>

// Battery status from Service A001, Characteristic 0008 (Read + Notify):
// 3 raw bytes [left, right, case]: bit 7 (0x80) = charging, bits 0..6 (0x7F) = percentage (0..100).
// Byte 0x00 means unavailable ("—").
// Confirmed across allansomensi/qcyx (docs/protocol/battery.md), hui1601/QuickyAndroid, sekullar/QCUi.
@interface QCYBatteryStatus : NSObject

@property (copy, nonatomic, readonly) NSData *rawData;
@property (assign, nonatomic, readonly) BOOL isValid;
@property (assign, nonatomic, readonly) BOOL isUnexpectedLength;

@property (assign, nonatomic, readonly) uint8_t leftRaw;
@property (assign, nonatomic, readonly) uint8_t rightRaw;
@property (assign, nonatomic, readonly) uint8_t caseRaw;

@property (assign, nonatomic, readonly) NSInteger leftPercent;
@property (assign, nonatomic, readonly) NSInteger rightPercent;
@property (assign, nonatomic, readonly) NSInteger casePercent;

@property (assign, nonatomic, readonly) BOOL leftCharging;
@property (assign, nonatomic, readonly) BOOL rightCharging;
@property (assign, nonatomic, readonly) BOOL caseCharging;

+ (instancetype)batteryStatusFromData:(NSData *)data;
- (NSString *)formattedSlotForRaw:(uint8_t)raw
                          percent:(NSInteger)percent
                         charging:(BOOL)charging;
- (NSString *)logSummary;

@end

// Firmware version from Service A001, Characteristic 0007 (Read):
// Bytes 0..2 = Left major.minor.patch; Bytes 3..5 (if present) = Right major.minor.patch.
// Confirmed on user's MeloBuds Pro (02 00 06 02 00 06 -> 2.0.6 / 2.0.6); matches QuickyAndroid & QCUi.
@interface QCYFirmwareVersion : NSObject

@property (copy, nonatomic, readonly) NSData *rawData;
@property (assign, nonatomic, readonly) BOOL isValid;
@property (assign, nonatomic, readonly) BOOL hasRightVersion;
@property (assign, nonatomic, readonly) BOOL isUnexpectedLength;
@property (copy, nonatomic, readonly) NSString *leftVersion;
@property (copy, nonatomic, readonly) NSString *rightVersion;

+ (instancetype)firmwareVersionFromData:(NSData *)data;
- (NSString *)logSummary;

@end

typedef NS_ENUM(NSInteger, QCYANCMode) {
    QCYANCModeUnknown = 0,
    QCYANCModeANC,
    QCYANCModeTransparency,
    QCYANCModeOff
};

// ANC / Transparency / Off state from Service A001, Opcode 0x17 (ANC_SETTING):
// Triplet (mode, sub_scene, noise_value) from allansomensi/qcyx (docs/protocol/anc.md, command.rs):
// - ANC (Adaptive):              0x01, 0x05, 0x00 -> FF 05 17 03 01 05 00
// - Transparency (Vocal):        0x03, 0x02, 0x00 -> FF 05 17 03 03 02 00
// - Off (Normal):                0x02, 0x00, 0x00 -> FF 05 17 03 02 00 00
@interface QCYANCState : NSObject

@property (assign, nonatomic, readonly) QCYANCMode topLevelMode;
@property (assign, nonatomic, readonly) uint8_t modeByte;
@property (assign, nonatomic, readonly) uint8_t subSceneByte;
@property (assign, nonatomic, readonly) uint8_t noiseValueByte;
@property (copy, nonatomic, readonly) NSString *sceneDescription;
@property (copy, nonatomic, readonly) NSString *tripletHex;

+ (instancetype)ancStateFromTripletMode:(uint8_t)mode
                               subScene:(uint8_t)subScene
                             noiseValue:(uint8_t)noiseValue;
+ (instancetype)defaultStateForTopLevelMode:(QCYANCMode)mode;
+ (NSData *)writeFrameForTopLevelMode:(QCYANCMode)mode;
+ (NSString *)displayNameForTopLevelMode:(QCYANCMode)mode;

@end
