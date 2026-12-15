#import "QCYTouchControls.h"

@interface QCYTouchControlMap ()

@property (copy, nonatomic, readwrite) NSData *rawData;
@property (copy, nonatomic, readwrite) NSDictionary *slotActions;

@end

@implementation QCYTouchControlMap

+ (instancetype)mapFromData:(NSData *)data {
    QCYTouchControlMap *map = [[QCYTouchControlMap alloc] init];
    map.rawData = data ? [data copy] : [NSData data];

    NSMutableDictionary *parsed = [NSMutableDictionary dictionary];
    if (data && data.length >= 2) {
        const uint8_t *bytes = (const uint8_t *)data.bytes;
        NSUInteger pairLimit = (data.length / 2) * 2;
        for (NSUInteger i = 0; i < pairLimit; i += 2) {
            uint8_t slot = bytes[i];
            uint8_t action = bytes[i + 1];
            if ([QCYTouchControls isWritableSlot:slot]) {
                parsed[@(slot)] = @(action);
            }
        }
    }
    map.slotActions = parsed;
    return map;
}

- (BOOL)hasActionForSlot:(QCYTouchSlot)slot {
    return (self.slotActions[@((uint8_t)slot)] != nil);
}

- (uint8_t)actionByteForSlot:(QCYTouchSlot)slot {
    NSNumber *value = self.slotActions[@((uint8_t)slot)];
    return value ? (uint8_t)[value unsignedCharValue] : 0x00;
}

- (NSString *)displayActionForSlot:(QCYTouchSlot)slot {
    if (![self hasActionForSlot:slot]) {
        return @"--";
    }
    return [QCYTouchControls displayNameForActionByte:[self actionByteForSlot:slot]];
}

- (NSString *)decodedLogSummary {
    NSArray *shortLabels = @[ @"L1", @"R1", @"L2", @"R2", @"L3", @"R3" ];
    NSMutableArray *parts = [NSMutableArray array];
    NSArray *slots = [QCYTouchControls allWritableSlots];

    for (NSUInteger idx = 0; idx < slots.count; idx++) {
        uint8_t slotByte = (uint8_t)[slots[idx] unsignedCharValue];
        QCYTouchSlot slot = (QCYTouchSlot)slotByte;
        NSString *shortLabel = shortLabels[idx];
        if ([self hasActionForSlot:slot]) {
            uint8_t action = [self actionByteForSlot:slot];
            NSString *name = [QCYTouchControls displayNameForActionByte:action];
            [parts addObject:[NSString stringWithFormat:@"%02X(%@)=%@(0x%02X)",
                              slotByte, shortLabel, name, action]];
        } else {
            [parts addObject:[NSString stringWithFormat:@"%02X(%@)=missing",
                              slotByte, shortLabel]];
        }
    }

    if (self.rawData.length >= 2) {
        NSMutableArray *extra = [NSMutableArray array];
        const uint8_t *bytes = (const uint8_t *)self.rawData.bytes;
        NSUInteger pairLimit = (self.rawData.length / 2) * 2;
        for (NSUInteger i = 0; i < pairLimit; i += 2) {
            uint8_t slot = bytes[i];
            uint8_t action = bytes[i + 1];
            if (slot == 0x07 || slot == 0x08) {
                [extra addObject:[NSString stringWithFormat:@"%02X=0x%02X", slot, action]];
            }
        }
        if (extra.count > 0) {
            [parts addObject:[NSString stringWithFormat:@"unmapped:[%@]",
                              [extra componentsJoinedByString:@", "]]];
        }
    }

    return [parts componentsJoinedByString:@", "];
}

@end

@implementation QCYTouchControls

+ (NSArray *)allWritableSlots {
    return @[
        @(QCYTouchSlotLeftSingle),
        @(QCYTouchSlotRightSingle),
        @(QCYTouchSlotLeftDouble),
        @(QCYTouchSlotRightDouble),
        @(QCYTouchSlotLeftTriple),
        @(QCYTouchSlotRightTriple)
    ];
}

+ (NSArray *)pickerActions {
    // Strictly 0x00..0x06 only (leaving out 0x07 and 0x0B per user approval)
    return @[
        @(QCYTouchActionNone),
        @(QCYTouchActionPlayPause),
        @(QCYTouchActionPreviousTrack),
        @(QCYTouchActionNextTrack),
        @(QCYTouchActionVoiceAssistant),
        @(QCYTouchActionVolumeUp),
        @(QCYTouchActionVolumeDown)
    ];
}

+ (BOOL)isWritableSlot:(uint8_t)slot {
    return (slot >= (uint8_t)QCYTouchSlotLeftSingle &&
            slot <= (uint8_t)QCYTouchSlotRightTriple);
}

+ (BOOL)isAllowedPickerAction:(uint8_t)action {
    return (action <= (uint8_t)QCYTouchActionVolumeDown);
}

+ (NSString *)displayNameForSlot:(QCYTouchSlot)slot {
    switch (slot) {
        case QCYTouchSlotLeftSingle:
            return @"Left Single Tap";
        case QCYTouchSlotRightSingle:
            return @"Right Single Tap";
        case QCYTouchSlotLeftDouble:
            return @"Left Double Tap";
        case QCYTouchSlotRightDouble:
            return @"Right Double Tap";
        case QCYTouchSlotLeftTriple:
            return @"Left Triple Tap";
        case QCYTouchSlotRightTriple:
            return @"Right Triple Tap";
    }
    return [NSString stringWithFormat:@"Slot 0x%02X", (uint8_t)slot];
}

+ (NSString *)displayNameForActionByte:(uint8_t)actionByte {
    switch (actionByte) {
        case QCYTouchActionNone:
            return @"No action";
        case QCYTouchActionPlayPause:
            return @"Play / Pause";
        case QCYTouchActionPreviousTrack:
            return @"Previous track";
        case QCYTouchActionNextTrack:
            return @"Next track";
        case QCYTouchActionVoiceAssistant:
            return @"Voice assistant";
        case QCYTouchActionVolumeUp:
            return @"Volume up";
        case QCYTouchActionVolumeDown:
            return @"Volume down";
        case 0x07:
            return @"Game mode (0x07)";
        case 0x0B:
            return @"ANC / 0x0B";
        default:
            return [NSString stringWithFormat:@"Unknown (0x%02X)", actionByte];
    }
}

+ (NSData *)writePayloadForSlot:(uint8_t)slot actionByte:(uint8_t)actionByte {
    if (![self isWritableSlot:slot]) {
        return nil;
    }
    uint8_t pair[2] = { slot, actionByte };
    return [NSData dataWithBytes:pair length:2];
}

+ (NSArray *)restorePayloadsFromBackupData:(NSData *)backupData {
    if (!backupData || backupData.length < 2) {
        return @[];
    }
    QCYTouchControlMap *map = [QCYTouchControlMap mapFromData:backupData];
    NSMutableArray *payloads = [NSMutableArray array];
    for (NSNumber *slotNum in [self allWritableSlots]) {
        uint8_t slotByte = (uint8_t)[slotNum unsignedCharValue];
        QCYTouchSlot slot = (QCYTouchSlot)slotByte;
        if (![map hasActionForSlot:slot]) {
            continue;
        }
        uint8_t actionByte = [map actionByteForSlot:slot];
        NSData *payload = [self writePayloadForSlot:slotByte actionByte:actionByte];
        if (payload && payload.length == 2) {
            [payloads addObject:payload];
        }
    }
    return payloads;
}

@end
