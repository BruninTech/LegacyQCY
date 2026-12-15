#import "QCYTouchActionPickerViewController.h"

@interface QCYTouchActionPickerViewController ()

@property (assign, nonatomic) QCYTouchSlot slot;
@property (assign, nonatomic) uint8_t currentActionByte;
@property (assign, nonatomic) BOOL hasCurrentAction;
@property (copy, nonatomic) NSArray *actions;
@property (copy, nonatomic) void (^onSelect)(QCYTouchAction action);

@end

@implementation QCYTouchActionPickerViewController

- (instancetype)initWithSlot:(QCYTouchSlot)slot
           currentActionByte:(uint8_t)currentActionByte
            hasCurrentAction:(BOOL)hasCurrentAction
                    onSelect:(void (^)(QCYTouchAction action))onSelect {
    self = [super initWithStyle:UITableViewStyleGrouped];
    if (self) {
        _slot = slot;
        _currentActionByte = currentActionByte;
        _hasCurrentAction = hasCurrentAction;
        _actions = [QCYTouchControls pickerActions];
        _onSelect = [onSelect copy];
        self.title = [QCYTouchControls displayNameForSlot:slot];
    }
    return self;
}

- (void)viewDidLoad {
    [super viewDidLoad];
    self.view.backgroundColor = [UIColor groupTableViewBackgroundColor];
}

#pragma mark - UITableViewDataSource

- (NSInteger)numberOfSectionsInTableView:(UITableView *)tableView {
    (void)tableView;
    return 1;
}

- (NSInteger)tableView:(UITableView *)tableView numberOfRowsInSection:(NSInteger)section {
    (void)tableView;
    (void)section;
    return (NSInteger)self.actions.count;
}

- (NSString *)tableView:(UITableView *)tableView titleForHeaderInSection:(NSInteger)section {
    (void)tableView;
    (void)section;
    return @"Select Action (0x00\u20130x06)";
}

- (NSString *)tableView:(UITableView *)tableView titleForFooterInSection:(NSInteger)section {
    (void)tableView;
    (void)section;
    return [NSString stringWithFormat:@"Selecting an action writes bare [0x%02X <action>] to A001/000D and reads back the 20-byte table. Tap Back to cancel without writing.",
            (uint8_t)self.slot];
}

- (UITableViewCell *)tableView:(UITableView *)tableView cellForRowAtIndexPath:(NSIndexPath *)indexPath {
    static NSString *const kPickerCellID = @"QCYTouchActionPickerCell";
    UITableViewCell *cell = [tableView dequeueReusableCellWithIdentifier:kPickerCellID];
    if (!cell) {
        cell = [[UITableViewCell alloc] initWithStyle:UITableViewCellStyleValue1 reuseIdentifier:kPickerCellID];
    }

    uint8_t action = (uint8_t)[self.actions[(NSUInteger)indexPath.row] unsignedCharValue];
    cell.textLabel.text = [QCYTouchControls displayNameForActionByte:action];
    cell.detailTextLabel.text = [NSString stringWithFormat:@"0x%02X", action];
    cell.accessoryType = (self.hasCurrentAction && self.currentActionByte == action)
        ? UITableViewCellAccessoryCheckmark
        : UITableViewCellAccessoryNone;
    return cell;
}

#pragma mark - UITableViewDelegate

- (void)tableView:(UITableView *)tableView didSelectRowAtIndexPath:(NSIndexPath *)indexPath {
    [tableView deselectRowAtIndexPath:indexPath animated:YES];
    QCYTouchAction action = (QCYTouchAction)[self.actions[(NSUInteger)indexPath.row] unsignedCharValue];
    void (^callback)(QCYTouchAction) = self.onSelect;
    [self.navigationController popViewControllerAnimated:YES];
    if (callback) {
        callback(action);
    }
}

@end
