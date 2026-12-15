#import <Foundation/Foundation.h>

// Built-in EQ presets for QCY MeloBuds Pro (opcode 0x22 = MULTIEQ2).
// Exact 142-byte filter tables and preset IDs from allansomensi/qcyx (MIT):
// - docs/protocol/eq.md
// - crates/core/src/eq.rs
typedef NS_ENUM(NSInteger, QCYEQPreset) {
    QCYEQPresetDefault = 0,
    QCYEQPresetPopular,
    QCYEQPresetBassBoost,
    QCYEQPresetRock,
    QCYEQPresetSoft,
    QCYEQPresetClassic,
    QCYEQPresetSpatial,
    QCYEQPresetCount
};

@interface QCYEQPresets : NSObject

+ (uint8_t)presetIDForPreset:(QCYEQPreset)preset;
+ (NSString *)displayNameForPreset:(QCYEQPreset)preset;
+ (NSData *)tableDataForPreset:(QCYEQPreset)preset;
+ (NSData *)writeFrameForPreset:(QCYEQPreset)preset;

@end
