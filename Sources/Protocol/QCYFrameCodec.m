#import "QCYFrameCodec.h"

@implementation QCYFrameBlock

- (instancetype)initWithOpcode:(uint8_t)opcode params:(NSData *)params {
    self = [super init];
    if (self) {
        _opcode = opcode;
        _params = params ? [params copy] : [NSData data];
    }
    return self;
}

@end

@implementation QCYFrameCodec

+ (NSData *)encodeOpcode:(uint8_t)opcode params:(NSData *)params {
    NSUInteger paramLen = params ? params.length : 0;
    if (paramLen > 253) {
        return nil;
    }

    uint8_t bodyLen = (uint8_t)(2 + paramLen);
    NSMutableData *packet = [NSMutableData dataWithCapacity:2 + bodyLen];
    uint8_t header[4] = { 0xFF, bodyLen, opcode, (uint8_t)paramLen };
    [packet appendBytes:header length:4];
    if (paramLen > 0) {
        [packet appendData:params];
    }
    return [packet copy];
}

+ (NSArray *)parseFrame:(NSData *)data error:(NSString **)errorOut {
    if (!data || data.length < 4) {
        if (errorOut) {
            *errorOut = [NSString stringWithFormat:@"Frame too short (%lu bytes)",
                         (unsigned long)(data ? data.length : 0)];
        }
        return nil;
    }

    const uint8_t *bytes = (const uint8_t *)data.bytes;
    if (bytes[0] != 0xFF) {
        if (errorOut) {
            *errorOut = [NSString stringWithFormat:@"Invalid frame header 0x%02X (expected 0xFF)", bytes[0]];
        }
        return nil;
    }

    NSUInteger bodyLen = bytes[1];
    if (bodyLen + 2 != data.length) {
        if (errorOut) {
            *errorOut = [NSString stringWithFormat:@"Length mismatch: bodyLen+2=%lu != packet=%lu",
                         (unsigned long)(bodyLen + 2), (unsigned long)data.length];
        }
        return nil;
    }

    NSMutableArray *blocks = [NSMutableArray array];
    NSUInteger offset = 2;
    while (offset < data.length) {
        if (offset + 2 > data.length) {
            if (errorOut) {
                *errorOut = [NSString stringWithFormat:@"Truncated TLV header at offset %lu",
                             (unsigned long)offset];
            }
            return nil;
        }
        uint8_t opcode = bytes[offset];
        NSUInteger paramLen = bytes[offset + 1];
        offset += 2;
        if (offset + paramLen > data.length) {
            if (errorOut) {
                *errorOut = [NSString stringWithFormat:@"Truncated TLV payload for opcode 0x%02X at offset %lu",
                             opcode, (unsigned long)offset];
            }
            return nil;
        }
        NSData *params = [NSData dataWithBytes:bytes + offset length:paramLen];
        [blocks addObject:[[QCYFrameBlock alloc] initWithOpcode:opcode params:params]];
        offset += paramLen;
    }

    if (blocks.count == 0) {
        if (errorOut) {
            *errorOut = @"Frame decoded to 0 TLV blocks";
        }
        return nil;
    }

    return [blocks copy];
}

@end
