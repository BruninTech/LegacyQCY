using System;
using System.Globalization;
using QcyWinRT.Protocol;
using QcyWinRT.Services;
using Windows.UI;
using Windows.UI.Popups;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

namespace QcyWinRT.Views
{
    public sealed partial class DeviceDetailPage : Page
    {
        private QcyPairedDevice device;

        public DeviceDetailPage()
        {
            InitializeComponent();
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            QcyPairedDevice navDevice = e.Parameter as QcyPairedDevice;
            if (navDevice != null)
            {
                device = navDevice;
            }
            else if (App.BleManager != null && App.BleManager.ActiveDevice != null)
            {
                device = App.BleManager.ActiveDevice;
            }

            QcyBleManager manager = App.BleManager;
            if (manager != null)
            {
                manager.ActiveDeviceChanged += OnManagerUpdated;
                manager.StatusChanged += OnManagerUpdated;
            }

            UpdateUI();

            if (manager != null && device != null && e.NavigationMode != NavigationMode.Back)
            {
                if (manager.ActiveDevice != device ||
                    (!manager.IsGattReady && !manager.IsConnecting && !manager.IsRetryingConnection))
                {
                    await manager.ConnectToDeviceAsync(device);
                }
                else if (manager.IsGattReady)
                {
                    await manager.RefreshAllStateAsync();
                }
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            QcyBleManager manager = App.BleManager;
            if (manager != null)
            {
                manager.ActiveDeviceChanged -= OnManagerUpdated;
                manager.StatusChanged -= OnManagerUpdated;
            }
        }

        private void OnManagerUpdated(object sender, EventArgs e)
        {
            UpdateUI();
        }

        private bool IsCurrentDeviceActive()
        {
            return App.BleManager != null && device != null && App.BleManager.ActiveDevice == device;
        }

        private bool IsCurrentDeviceReady()
        {
            return IsCurrentDeviceActive() && App.BleManager.IsGattReady;
        }

        private bool CanSendEqPreset()
        {
            return IsCurrentDeviceReady() &&
                   App.BleManager.BackupStore.HasCompleteBackup &&
                   !App.BleManager.IsEqWriteInProgress;
        }

        private bool CanWriteTouchControls()
        {
            return IsCurrentDeviceReady() &&
                   App.BleManager.BackupStore.HasCompleteBackup &&
                   !App.BleManager.IsTouchWriteInProgress;
        }

        private bool CanRestoreTouchBackup()
        {
            return CanWriteTouchControls() &&
                   App.BleManager.BackupStore.SavedTouchData != null;
        }

        private void UpdateUI()
        {
            QcyBleManager manager = App.BleManager;
            if (manager == null)
            {
                return;
            }

            bool isActive = IsCurrentDeviceActive();
            bool ready = IsCurrentDeviceReady();

            string title = (device != null && !string.IsNullOrEmpty(device.Name)) ? device.Name : "QCY Earbuds";
            DeviceTitleText.Text = title;
            DeviceSubtitleText.Text = (device != null) ? device.DisplaySubtitle : "Service A001";
            ConnectionDeviceNameText.Text = title;
            RefreshButton.IsEnabled = ready;

            // Connection
            bool isBusyOrConnected = isActive &&
                                     (manager.IsGattReady || manager.IsConnecting || manager.IsRetryingConnection);
            ConnectionStatusText.Text = isActive ? manager.ConnectionStatusText : "Disconnected";
            ConnectToggleButton.Content = isBusyOrConnected ? "Disconnect" : "Reconnect";
            ConnectToggleButton.Foreground = new SolidColorBrush(
                isBusyOrConnected ? Color.FromArgb(255, 255, 59, 48) : Color.FromArgb(255, 0, 122, 255));

            // Battery
            QcyBatteryStatus battery = isActive ? manager.BatteryStatus : null;
            if (battery != null)
            {
                BatteryLeftText.Text = battery.FormatSlot(battery.LeftRaw, battery.LeftPercent, battery.LeftCharging);
                BatteryRightText.Text = battery.FormatSlot(battery.RightRaw, battery.RightPercent, battery.RightCharging);
                BatteryCaseText.Text = battery.FormatSlot(battery.CaseRaw, battery.CasePercent, battery.CaseCharging);
                BatteryRawText.Text = QcyProtocolConstants.ToHexString(battery.RawData);
            }
            else
            {
                BatteryLeftText.Text = "--";
                BatteryRightText.Text = "--";
                BatteryCaseText.Text = "--";
                BatteryRawText.Text = "--";
            }

            // Noise Control
            AncModeButton.IsEnabled = ready;
            TransparencyModeButton.IsEnabled = ready;
            OffModeButton.IsEnabled = ready;

            UpdateAncRowBadge(AncModeBadgeText, QcyAncMode.Anc, isActive, manager);
            UpdateAncRowBadge(TransparencyModeBadgeText, QcyAncMode.Transparency, isActive, manager);
            UpdateAncRowBadge(OffModeBadgeText, QcyAncMode.Off, isActive, manager);

            if (isActive)
            {
                if (manager.PendingAncMode != QcyAncMode.Unknown)
                {
                    AncStatusValueText.Text = manager.AncStatusText;
                }
                else if (manager.AncState != null)
                {
                    AncStatusValueText.Text = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} [{1}]",
                        manager.AncState.SceneDescription,
                        manager.AncState.TripletHex);
                }
                else
                {
                    AncStatusValueText.Text = manager.AncStatusText;
                }
            }
            else
            {
                AncStatusValueText.Text = "--";
            }

            // EQ Presets
            bool canEq = CanSendEqPreset();
            Button[] eqButtons = new Button[]
            {
                EqDefaultButton,
                EqPopularButton,
                EqBassBoostButton,
                EqRockButton,
                EqSoftButton,
                EqClassicButton,
                EqSpatialButton
            };
            TextBlock[] eqBadges = new TextBlock[]
            {
                EqDefaultBadge,
                EqPopularBadge,
                EqBassBoostBadge,
                EqRockBadge,
                EqSoftBadge,
                EqClassicBadge,
                EqSpatialBadge
            };

            for (int i = 0; i < eqButtons.Length; i++)
            {
                QcyEqPreset preset = (QcyEqPreset)i;
                eqButtons[i].IsEnabled = canEq;
                bool isLastSent = manager.HasSentEqPreset && manager.LastSentEqPreset == preset;
                eqBadges[i].Text = isLastSent ? "last sent" : string.Empty;
            }

            EqLastSentText.Text = manager.HasSentEqPreset
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} (last sent)",
                    QcyEqPresets.DisplayNameForPreset(manager.LastSentEqPreset))
                : "None";
            EqBackupStatusText.Text = manager.BackupStore.HasCompleteBackup ? "Saved" : "Waiting...";

            if (!string.IsNullOrEmpty(manager.EqErrorText))
            {
                EqErrorBanner.Visibility = Visibility.Visible;
                EqErrorBannerText.Text = manager.EqErrorText;
            }
            else
            {
                EqErrorBanner.Visibility = Visibility.Collapsed;
                EqErrorBannerText.Text = string.Empty;
            }

            // Touch Controls
            bool canTouch = CanWriteTouchControls();
            Button[] slotButtons = new Button[]
            {
                TouchSlot1Button,
                TouchSlot2Button,
                TouchSlot3Button,
                TouchSlot4Button,
                TouchSlot5Button,
                TouchSlot6Button
            };
            TextBlock[] slotValues = new TextBlock[]
            {
                TouchSlot1Value,
                TouchSlot2Value,
                TouchSlot3Value,
                TouchSlot4Value,
                TouchSlot5Value,
                TouchSlot6Value
            };

            QcyTouchControlMap map = isActive ? manager.TouchControlMap : null;
            for (int i = 0; i < slotButtons.Length; i++)
            {
                QcyTouchSlot slot = (QcyTouchSlot)(i + 1);
                slotButtons[i].IsEnabled = canTouch;
                string actionText = (map != null) ? map.DisplayActionForSlot(slot) : "--";
                slotValues[i].Text = canTouch ? (actionText + "  \u203A") : actionText;
            }

            TouchStatusValueText.Text = isActive ? manager.TouchStatusText : "--";
            TouchReadBackHexBox.Text = (isActive && !string.IsNullOrEmpty(manager.LastTouchTableHex))
                ? manager.LastTouchTableHex
                : "--";
            RestoreBackupButton.IsEnabled = CanRestoreTouchBackup();

            // Firmware
            QcyFirmwareVersion fw = isActive ? manager.FirmwareVersion : null;
            FirmwareLeftText.Text = (fw != null && fw.IsValid) ? fw.LeftVersion : "--";
            if (fw == null || !fw.IsValid)
            {
                FirmwareRightText.Text = "--";
            }
            else if (fw.HasRightVersion)
            {
                FirmwareRightText.Text = fw.RightVersion;
            }
            else
            {
                FirmwareRightText.Text = "N/A (3B)";
            }
            FirmwareRawText.Text = (fw != null) ? QcyProtocolConstants.ToHexString(fw.RawData) : "--";

            // Characteristics
            if (isActive && manager.A001Characteristics.Count > 0)
            {
                CharacteristicsPlaceholderText.Visibility = Visibility.Collapsed;
                CharacteristicsItemsControl.ItemsSource = manager.A001Characteristics;
            }
            else
            {
                CharacteristicsItemsControl.ItemsSource = null;
                CharacteristicsPlaceholderText.Visibility = Visibility.Visible;
                if (isActive && manager.IsRetryingConnection)
                {
                    CharacteristicsPlaceholderText.Text = manager.ConnectionStatusText + " (automatic retry active)";
                }
                else if (isActive && manager.IsConnecting)
                {
                    CharacteristicsPlaceholderText.Text = "Discovering Service A001 characteristics...";
                }
                else
                {
                    CharacteristicsPlaceholderText.Text = "Not connected. Tap Reconnect above.";
                }
            }
        }

        private static void UpdateAncRowBadge(
            TextBlock badge,
            QcyAncMode rowMode,
            bool isActive,
            QcyBleManager manager)
        {
            if (isActive && manager.PendingAncMode == rowMode)
            {
                badge.Text = "Pending...";
            }
            else if (isActive && manager.AncState != null && manager.AncState.TopLevelMode == rowMode)
            {
                badge.Text = "\u2713  " + manager.AncState.SceneDescription;
            }
            else
            {
                badge.Text = string.Empty;
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private void LogButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(LogPage));
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.BleManager != null)
            {
                await App.BleManager.RefreshAllStateAsync();
            }
        }

        private async void ConnectToggleButton_Click(object sender, RoutedEventArgs e)
        {
            QcyBleManager manager = App.BleManager;
            if (manager == null || device == null)
            {
                return;
            }

            bool isBusyOrConnected = IsCurrentDeviceActive() &&
                                     (manager.IsGattReady || manager.IsConnecting || manager.IsRetryingConnection);
            if (isBusyOrConnected)
            {
                await manager.DisconnectActiveDeviceAsync();
            }
            else
            {
                await manager.ConnectToDeviceAsync(device);
            }
        }

        private async void AncModeButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsCurrentDeviceReady())
            {
                await App.BleManager.SetAncModeAsync(QcyAncMode.Anc);
            }
        }

        private async void TransparencyModeButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsCurrentDeviceReady())
            {
                await App.BleManager.SetAncModeAsync(QcyAncMode.Transparency);
            }
        }

        private async void OffModeButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsCurrentDeviceReady())
            {
                await App.BleManager.SetAncModeAsync(QcyAncMode.Off);
            }
        }

        private async void EqPresetButton_Click(object sender, RoutedEventArgs e)
        {
            if (!CanSendEqPreset())
            {
                return;
            }

            Button btn = sender as Button;
            int idx;
            if (btn != null && btn.Tag != null && int.TryParse(btn.Tag.ToString(), out idx))
            {
                if (idx >= 0 && idx < (int)QcyEqPreset.Count)
                {
                    await App.BleManager.SendEqPresetAsync((QcyEqPreset)idx);
                }
            }
        }

        private void TouchSlotButton_Click(object sender, RoutedEventArgs e)
        {
            if (!CanWriteTouchControls())
            {
                return;
            }

            Button btn = sender as Button;
            int slotNum;
            if (btn != null && btn.Tag != null && int.TryParse(btn.Tag.ToString(), out slotNum))
            {
                if (QcyTouchControls.IsWritableSlot((byte)slotNum))
                {
                    QcyTouchSlot slot = (QcyTouchSlot)slotNum;
                    QcyTouchControlMap map = App.BleManager.TouchControlMap;
                    bool hasAction = map != null && map.HasActionForSlot(slot);
                    byte currentByte = hasAction ? map.ActionByteForSlot(slot) : (byte)0x00;

                    TouchPickerNavArgs args = new TouchPickerNavArgs(slot, currentByte, hasAction);
                    Frame.Navigate(typeof(TouchActionPickerPage), args);
                }
            }
        }

        private async void RestoreBackupButton_Click(object sender, RoutedEventArgs e)
        {
            if (!CanRestoreTouchBackup())
            {
                return;
            }

            string hex = QcyProtocolConstants.ToHexString(App.BleManager.BackupStore.SavedTouchData);
            string message = string.Format(
                CultureInfo.InvariantCulture,
                "Restore slots 0x01\u20130x06 from your saved backup?\n\n000D backup:\n{0}",
                hex);

            MessageDialog dialog = new MessageDialog(message, "Restore Touch Backup");
            dialog.Commands.Add(new UICommand("Restore", delegate(IUICommand command)
            {
                FireAndForget(App.BleManager.RestoreTouchBackupAsync());
            }));
            dialog.Commands.Add(new UICommand("Cancel"));
            dialog.DefaultCommandIndex = 1;
            dialog.CancelCommandIndex = 1;
            await dialog.ShowAsync();
        }

        private static void FireAndForget(System.Threading.Tasks.Task task)
        {
        }
    }
}
