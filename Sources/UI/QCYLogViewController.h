#import <UIKit/UIKit.h>
#import "../Protocol/QCYBLEManager.h"

@interface QCYLogViewController : UIViewController <QCYBLEManagerDelegate>

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager;

@end
