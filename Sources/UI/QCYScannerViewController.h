#import <UIKit/UIKit.h>
#import "../Protocol/QCYBLEManager.h"

@interface QCYScannerViewController : UITableViewController <QCYBLEManagerDelegate>

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager;

@end
