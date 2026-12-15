#import <Foundation/Foundation.h>

// Persists initial read-only backups of A001/000B (EQ) and A001/000D (Touch)
// to Documents/qcy-backup.plist and Documents/qcy-backup.txt before any write.
// Once saved, the baseline is preserved across launches.
@interface QCYBackupStore : NSObject

@property (copy, nonatomic, readonly) NSData *savedEQData;
@property (copy, nonatomic, readonly) NSData *savedTouchData;
@property (copy, nonatomic, readonly) NSString *savedDeviceID;
@property (copy, nonatomic, readonly) NSString *plistFilePath;
@property (copy, nonatomic, readonly) NSString *backupTextFilePath;
@property (assign, nonatomic, readonly) BOOL hasCompleteBackup;

- (BOOL)saveInitialEQDataIfNeeded:(NSData *)data deviceID:(NSString *)deviceID;
- (BOOL)saveInitialTouchDataIfNeeded:(NSData *)data deviceID:(NSString *)deviceID;

@end
