#import <Foundation/Foundation.h>
#import <CoreBluetooth/CoreBluetooth.h>

// Manufacturer Company IDs from reference documentation:
// - 0x521C: allansomensi/qcyx (MIT), hui1601/QuickyAndroid (WTFPL), sekullar/QCUi (docs)
// - 0x522C: sekullar/QCUi (docs, alternate QCY company ID)
extern uint16_t const QCYManufacturerIDPrimary;
extern uint16_t const QCYManufacturerIDAlternate;

// Product Vendor IDs (bytes 2..3 big-endian in 0x521C manufacturer payload):
// - 0x4D4A (19786): QCY MeloBuds Pro (sekullar/QCUi, hui1601/QuickyAndroid, confirmed in Phase 2 log)
extern uint16_t const QCYVendorIDMeloBudsPro;

// GATT Service UUIDs from reference documentation & Phase 2 log:
// - A001: Primary QCY GATT service (qcyx, QuickyAndroid, QCUi)
// - 7033: Secondary Wuqi service that reuses 1001/1002 (qcyx, QuickyAndroid)
// - A002: JL protocol service (QuickyAndroid)
extern NSString * const QCYServiceUUIDPrimary;
extern NSString * const QCYServiceUUIDSecondary;
extern NSString * const QCYServiceUUIDJL;

// Service A001 Characteristic UUIDs (qcyx, QuickyAndroid, QCUi, confirmed in Phase 2 log):
extern NSString * const QCYCharUUIDCommand;
extern NSString * const QCYCharUUIDNotify;
extern NSString * const QCYCharUUIDVersion;
extern NSString * const QCYCharUUIDBattery;
extern NSString * const QCYCharUUIDEQ;
extern NSString * const QCYCharUUIDKeyFunc;

// 0xFF-framed protocol constants (allansomensi/qcyx docs/protocol/frame-format.md, anc.md)
extern uint8_t const QCYFrameHeaderByte;
extern uint8_t const QCYOpcodeANCSetting;
extern uint8_t const QCYOpcodeMultiEQ2;
extern uint8_t const QCYOpcodeANCResult;

// QCY service UUID strings passed to -[CBCentralManager retrieveConnectedPeripheralsWithServices:]
NSArray *QCYRetrieveConnectedServiceUUIDStrings(void);

// iOS 7.0-safe CBUUID helpers
NSString *QCYFormatCBUUID(CBUUID *uuid);
BOOL QCYUUIDMatchesShortCode(CBUUID *uuid, NSString *shortHex4);
NSString *QCYHexStringFromData(NSData *data);
NSString *QCYFormatCharacteristicProperties(CBCharacteristicProperties properties);
NSString *QCYCentralStateDescription(NSInteger state);
NSString *QCYPeripheralStateDescription(NSInteger state);
