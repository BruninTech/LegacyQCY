#import "QCYBackupStore.h"

static NSString *QCYBackupHex(NSData *data) {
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

@interface QCYBackupStore ()

@property (strong, nonatomic) NSMutableDictionary *storeDict;
@property (strong, nonatomic) NSDateFormatter *isoFormatter;

@end

@implementation QCYBackupStore

- (instancetype)init {
    self = [super init];
    if (self) {
        _isoFormatter = [[NSDateFormatter alloc] init];
        [_isoFormatter setLocale:[NSLocale localeWithLocaleIdentifier:@"en_US_POSIX"]];
        [_isoFormatter setDateFormat:@"yyyy-MM-dd'T'HH:mm:ssZ"];

        NSDictionary *loaded = [NSDictionary dictionaryWithContentsOfFile:[self plistFilePath]];
        if ([loaded isKindOfClass:[NSDictionary class]]) {
            _storeDict = [loaded mutableCopy];
        } else {
            _storeDict = [NSMutableDictionary dictionary];
        }
    }
    return self;
}

- (NSString *)documentsDirectory {
    NSArray *paths = NSSearchPathForDirectoriesInDomains(NSDocumentDirectory, NSUserDomainMask, YES);
    return (paths.count > 0) ? paths[0] : NSTemporaryDirectory();
}

- (NSString *)plistFilePath {
    return [[self documentsDirectory] stringByAppendingPathComponent:@"qcy-backup.plist"];
}

- (NSString *)backupTextFilePath {
    return [[self documentsDirectory] stringByAppendingPathComponent:@"qcy-backup.txt"];
}

- (NSData *)savedEQData {
    id obj = self.storeDict[@"eq000BData"];
    return [obj isKindOfClass:[NSData class]] ? obj : nil;
}

- (NSData *)savedTouchData {
    id obj = self.storeDict[@"touch000DData"];
    return [obj isKindOfClass:[NSData class]] ? obj : nil;
}

- (NSString *)savedDeviceID {
    id obj = self.storeDict[@"deviceID"];
    return [obj isKindOfClass:[NSString class]] ? obj : nil;
}

- (BOOL)hasCompleteBackup {
    return (self.savedEQData != nil && self.savedTouchData != nil);
}

- (void)writeFiles {
    [self.storeDict writeToFile:[self plistFilePath] atomically:YES];

    NSMutableString *text = [NSMutableString string];
    [text appendString:@"# QCY MeloBuds Pro Initial Backup\n"];
    [text appendFormat:@"deviceID: %@\n", self.savedDeviceID ? self.savedDeviceID : @"<unknown>"];

    NSData *eqData = self.savedEQData;
    NSString *eqTime = self.storeDict[@"eq000BTimestamp"];
    [text appendFormat:@"eq000B_timestamp: %@\n", eqTime ? eqTime : @"--"];
    [text appendFormat:@"eq000B_len: %lu\n", (unsigned long)(eqData ? eqData.length : 0)];
    [text appendFormat:@"eq000B_hex: %@\n", eqData ? QCYBackupHex(eqData) : @"--"];

    NSData *touchData = self.savedTouchData;
    NSString *touchTime = self.storeDict[@"touch000DTimestamp"];
    [text appendFormat:@"touch000D_timestamp: %@\n", touchTime ? touchTime : @"--"];
    [text appendFormat:@"touch000D_len: %lu\n", (unsigned long)(touchData ? touchData.length : 0)];
    [text appendFormat:@"touch000D_hex: %@\n", touchData ? QCYBackupHex(touchData) : @"--"];

    [text writeToFile:[self backupTextFilePath]
           atomically:YES
             encoding:NSUTF8StringEncoding
                error:nil];
}

- (BOOL)saveInitialEQDataIfNeeded:(NSData *)data deviceID:(NSString *)deviceID {
    if (!data || data.length == 0 || self.savedEQData != nil) {
        return NO;
    }
    self.storeDict[@"eq000BData"] = [data copy];
    self.storeDict[@"eq000BTimestamp"] = [self.isoFormatter stringFromDate:[NSDate date]];
    if (deviceID.length > 0 && !self.savedDeviceID) {
        self.storeDict[@"deviceID"] = [deviceID copy];
    }
    [self writeFiles];
    return YES;
}

- (BOOL)saveInitialTouchDataIfNeeded:(NSData *)data deviceID:(NSString *)deviceID {
    if (!data || data.length == 0 || self.savedTouchData != nil) {
        return NO;
    }
    self.storeDict[@"touch000DData"] = [data copy];
    self.storeDict[@"touch000DTimestamp"] = [self.isoFormatter stringFromDate:[NSDate date]];
    if (deviceID.length > 0 && !self.savedDeviceID) {
        self.storeDict[@"deviceID"] = [deviceID copy];
    }
    [self writeFiles];
    return YES;
}

@end
