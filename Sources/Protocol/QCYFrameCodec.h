#import <Foundation/Foundation.h>

// Pure Foundation codec for QCY's 0xFF-framed binary protocol:
// FF <body_len> (<opcode> <param_len> <params...>)+
// Sources: allansomensi/qcyx (docs/protocol/frame-format.md), hui1601/QuickyAndroid (Protocol.kt), sekullar/QCUi (PROTOCOL.md)
@interface QCYFrameBlock : NSObject

@property (assign, nonatomic, readonly) uint8_t opcode;
@property (copy, nonatomic, readonly) NSData *params;

- (instancetype)initWithOpcode:(uint8_t)opcode params:(NSData *)params;

@end

@interface QCYFrameCodec : NSObject

+ (NSData *)encodeOpcode:(uint8_t)opcode params:(NSData *)params;
+ (NSArray *)parseFrame:(NSData *)data error:(NSString **)errorOut;

@end
