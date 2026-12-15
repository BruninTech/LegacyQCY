#import <Foundation/Foundation.h>

typedef NS_ENUM(uint8_t, QCYTouchSlot) {
    QCYTouchSlotLeftSingle  = 0x01,
    QCYTouchSlotRightSingle = 0x02,
    QCYTouchSlotLeftDouble  = 0x03,
    QCYTouchSlotRightDouble = 0x04,
    QCYTouchSlotLeftTriple  = 0x05,
    QCYTouchSlotRightTriple = 0x06
};

typedef NS_ENUM(uint8_t, QCYTouchAction) {
    QCYTouchActionNone           = 0x00,
    QCYTouchActionPlayPause      = 0x01,
    QCYTouchActionPreviousTrack  = 0x02,
    QCYTouchActionNextTrack      = 0x03,
    QCYTouchActionVoiceAssistant = 0x04,
    QCYTouchActionVolumeUp       = 0x05,
    QCYTouchActionVolumeDown     = 0x06
};

@interface QCYTouchControlMap : NSObject

@property (copy, nonatomic, readonly) NSData *rawData;
@property (copy, nonatomic, readonly) NSDictionary *slotActions;

+ (instancetype)mapFromData:(NSData *)data;

- (BOOL)hasActionForSlot:(QCYTouchSlot)slot;
- (uint8_t)actionByteForSlot:(QCYTouchSlot)slot;
- (NSString *)displayActionForSlot:(QCYTouchSlot)slot;
- (NSString *)decodedLogSummary;

@end

@interface QCYTouchControls : NSObject

+ (NSArray *)allWritableSlots;
+ (NSArray *)pickerActions;
+ (BOOL)isWritableSlot:(uint8_t)slot;
+ (BOOL)isAllowedPickerAction:(uint8_t)action;
+ (NSString *)displayNameForSlot:(QCYTouchSlot)slot;
+ (NSString *)displayNameForActionByte:(uint8_t)actionByte;
+ (NSData *)writePayloadForSlot:(uint8_t)slot actionByte:(uint8_t)actionByte;
+ (NSArray *)restorePayloadsFromBackupData:(NSData *)backupData;

@end
