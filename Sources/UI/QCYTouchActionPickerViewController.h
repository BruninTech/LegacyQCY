#import <UIKit/UIKit.h>
#import "../Protocol/QCYTouchControls.h"

@interface QCYTouchActionPickerViewController : UITableViewController

- (instancetype)initWithSlot:(QCYTouchSlot)slot
           currentActionByte:(uint8_t)currentActionByte
            hasCurrentAction:(BOOL)hasCurrentAction
                    onSelect:(void (^)(QCYTouchAction action))onSelect;

@end
