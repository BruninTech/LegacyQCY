#import "QCYLogViewController.h"

@interface QCYLogViewController ()

@property (strong, nonatomic) QCYBLEManager *bleManager;
@property (strong, nonatomic) UITextView *textView;
@property (strong, nonatomic) UIBarButtonItem *clipboardButtonItem;

@end

@implementation QCYLogViewController

- (instancetype)initWithBLEManager:(QCYBLEManager *)bleManager {
    self = [super init];
    if (self) {
        _bleManager = bleManager;
        self.title = @"BLE Log";
    }
    return self;
}

- (void)viewDidLoad {
    [super viewDidLoad];

    self.view.backgroundColor = [UIColor whiteColor];

    self.textView = [[UITextView alloc] initWithFrame:self.view.bounds];
    self.textView.autoresizingMask = UIViewAutoresizingFlexibleWidth | UIViewAutoresizingFlexibleHeight;
    self.textView.editable = NO;
    self.textView.selectable = YES;
    self.textView.backgroundColor = [UIColor whiteColor];
    self.textView.textColor = [UIColor colorWithWhite:0.12f alpha:1.0f];

    UIFont *monoFont = [UIFont fontWithName:@"Menlo-Regular" size:11.0f];
    if (!monoFont) {
        monoFont = [UIFont fontWithName:@"Courier" size:11.0f];
    }
    self.textView.font = monoFont;
    [self.view addSubview:self.textView];

    self.clipboardButtonItem = [[UIBarButtonItem alloc] initWithTitle:@"Copy"
                                                                style:UIBarButtonItemStylePlain
                                                               target:self
                                                               action:@selector(copyTapped:)];
    UIBarButtonItem *clearItem = [[UIBarButtonItem alloc] initWithTitle:@"Clear"
                                                                  style:UIBarButtonItemStylePlain
                                                                 target:self
                                                                 action:@selector(clearTapped:)];
    self.navigationItem.rightBarButtonItems = @[ self.clipboardButtonItem, clearItem ];

    [self refreshLogText];
}

- (void)viewWillAppear:(BOOL)animated {
    [super viewWillAppear:animated];
    self.bleManager.delegate = self;
    [self refreshLogText];
}

- (void)refreshLogText {
    NSString *text = self.bleManager.logText;
    self.textView.text = (text.length > 0) ? text : @"(empty)";

    if (self.textView.text.length > 0) {
        NSRange bottom = NSMakeRange(self.textView.text.length - 1, 1);
        [self.textView scrollRangeToVisible:bottom];
    }
}

#pragma mark - Actions

- (void)copyTapped:(id)sender {
    (void)sender;
    NSString *text = self.bleManager.logText;
    [UIPasteboard generalPasteboard].string = (text.length > 0) ? text : @"";

    self.clipboardButtonItem.title = @"Copied";
    __weak typeof(self) weakSelf = self;
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(1.5 * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
        weakSelf.clipboardButtonItem.title = @"Copy";
    });
}

- (void)clearTapped:(id)sender {
    (void)sender;
    [self.bleManager clearLog];
    [self refreshLogText];
}

#pragma mark - QCYBLEManagerDelegate

- (void)bleManagerDidUpdateLog:(QCYBLEManager *)manager {
    (void)manager;
    [self refreshLogText];
}

@end
