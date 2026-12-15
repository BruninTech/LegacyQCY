#import <UIKit/UIKit.h>
#import "../Protocol/QCYBLEManager.h"

@interface QCYPeripheralDetailViewController : UITableViewController <QCYBLEManagerDelegate>

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager
                            device:(QCYDiscoveredDevice *)device;

@end
