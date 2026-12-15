#import "QCYAppDelegate.h"
#import "QCYStartupLog.h"
#import "../Protocol/QCYBLEManager.h"
#import "../UI/QCYScannerViewController.h"

@interface QCYAppDelegate ()

@property (strong, nonatomic) QCYBLEManager *bleManager;

@end

@implementation QCYAppDelegate

- (BOOL)application:(UIApplication *)application didFinishLaunchingWithOptions:(NSDictionary *)launchOptions {
    (void)application;
    QCYStartupLogNSString([NSString stringWithFormat:@"didFinishLaunchingWithOptions start (options=%@)",
                           launchOptions ? [launchOptions allKeys] : @[]]);

    self.window = [[UIWindow alloc] initWithFrame:[[UIScreen mainScreen] bounds]];
    self.window.backgroundColor = [UIColor whiteColor];
    self.window.tintColor = [UIColor colorWithRed:0.0f green:122.0f / 255.0f blue:1.0f alpha:1.0f];

    QCYStartupLog("creating QCYBLEManager");
    self.bleManager = [[QCYBLEManager alloc] init];
    QCYStartupLog("creating QCYScannerViewController");
    QCYScannerViewController *scannerController =
        [[QCYScannerViewController alloc] initWithBLEManager:self.bleManager];
    UINavigationController *navController =
        [[UINavigationController alloc] initWithRootViewController:scannerController];

    self.window.rootViewController = navController;
    [self.window makeKeyAndVisible];
    QCYStartupLog("makeKeyAndVisible done");

    return YES;
}

- (BOOL)application:(UIApplication *)application
            openURL:(NSURL *)url
  sourceApplication:(NSString *)sourceApplication
         annotation:(id)annotation {
    (void)application;
    (void)annotation;
    QCYStartupLogNSString([NSString stringWithFormat:@"openURL: %@ from %@",
                           url.absoluteString ?: @"(nil)",
                           sourceApplication ?: @"(unknown)"]);
    return YES;
}

@end
