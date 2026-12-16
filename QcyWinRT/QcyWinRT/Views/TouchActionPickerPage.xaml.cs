using System;
using System.Collections.Generic;
using System.Globalization;
using QcyWinRT.Protocol;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace QcyWinRT.Views
{
    public sealed class TouchPickerNavArgs
    {
        public QcyTouchSlot Slot { get; private set; }
        public byte CurrentActionByte { get; private set; }
        public bool HasCurrentAction { get; private set; }

        public TouchPickerNavArgs(QcyTouchSlot slot, byte currentActionByte, bool hasCurrentAction)
        {
            Slot = slot;
            CurrentActionByte = currentActionByte;
            HasCurrentAction = hasCurrentAction;
        }
    }

    public sealed class TouchActionPickerItem
    {
        public QcyTouchAction Action { get; private set; }
        public string DisplayName { get; private set; }
        public string HexCode { get; private set; }
        public string CheckMark { get; private set; }

        public TouchActionPickerItem(QcyTouchAction action, bool isCurrent)
        {
            Action = action;
            DisplayName = QcyTouchControls.DisplayNameForActionByte((byte)action);
            HexCode = string.Format(CultureInfo.InvariantCulture, "0x{0:X2}", (byte)action);
            CheckMark = isCurrent ? "\u2713" : string.Empty;
        }
    }

    public sealed partial class TouchActionPickerPage : Page
    {
        private QcyTouchSlot targetSlot;

        public TouchActionPickerPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            TouchPickerNavArgs args = e.Parameter as TouchPickerNavArgs;
            if (args == null)
            {
                return;
            }

            targetSlot = args.Slot;
            SlotTitleText.Text = QcyTouchControls.DisplayNameForSlot(args.Slot);
            FooterHelpText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Selecting an action writes bare [0x{0:X2} <action>] to A001/000D, waits ~300ms, and reads back the 20-byte table. Tap Cancel to return without writing.",
                (byte)args.Slot);

            QcyTouchAction[] actions = QcyTouchControls.PickerActions();
            List<TouchActionPickerItem> items = new List<TouchActionPickerItem>(actions.Length);
            for (int i = 0; i < actions.Length; i++)
            {
                QcyTouchAction act = actions[i];
                bool isCurrent = args.HasCurrentAction && args.CurrentActionByte == (byte)act;
                items.Add(new TouchActionPickerItem(act, isCurrent));
            }
            ActionsListView.ItemsSource = items;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private void ActionsListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            TouchActionPickerItem item = e.ClickedItem as TouchActionPickerItem;
            if (item == null)
            {
                return;
            }

            if (App.BleManager != null)
            {
                FireAndForget(App.BleManager.SetTouchSlotAsync(targetSlot, item.Action));
            }

            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private static void FireAndForget(System.Threading.Tasks.Task task)
        {
        }
    }
}
