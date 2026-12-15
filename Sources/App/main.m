#import <UIKit/UIKit.h>
#import "QCYAppDelegate.h"
#import "QCYStartupLog.h"

int main(int argc, char *argv[]) {
    QCYStartupLogReset();
    QCYStartupLog("main() entered");
    @autoreleasepool {
        QCYInstallStartupExceptionHandler();
        QCYStartupLog("calling UIApplicationMain");
        return UIApplicationMain(argc, argv, nil, NSStringFromClass([QCYAppDelegate class]));
    }
}
