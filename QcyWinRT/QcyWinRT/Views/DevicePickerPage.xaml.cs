using System;
using System.Globalization;
using QcyWinRT.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace QcyWinRT.Views
{
    public sealed partial class DevicePickerPage : Page
    {
        public DevicePickerPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            QcyBleManager manager = App.BleManager;
            if (manager != null)
            {
                manager.PairedDevicesChanged += OnManagerUpdated;
                manager.ActiveDeviceChanged += OnManagerUpdated;
            }
            UpdateUI();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            QcyBleManager manager = App.BleManager;
            if (manager != null)
            {
                manager.PairedDevicesChanged -= OnManagerUpdated;
                manager.ActiveDeviceChanged -= OnManagerUpdated;
            }
        }

        private void OnManagerUpdated(object sender, EventArgs e)
        {
            UpdateUI();
        }

        private void UpdateUI()
        {
            QcyBleManager manager = App.BleManager;
            if (manager == null)
            {
                return;
            }

            RefreshingRing.IsActive = manager.IsRefreshingDevices;
            RefreshButton.IsEnabled = !manager.IsRefreshingDevices;

            if (manager.IsRefreshingDevices)
            {
                StatusDetailText.Text = "Querying paired BLE GATT A001 devices...";
            }
            else if (manager.PairedDevices.Count > 0)
            {
                string activeSuffix = (manager.ActiveDevice != null && (manager.IsGattReady || manager.IsRetryingConnection))
                    ? string.Format(CultureInfo.InvariantCulture, " | Active: {0} ({1})", manager.ActiveDevice.Name, manager.ConnectionStatusText)
                    : string.Empty;
                StatusDetailText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Found {0} paired QCY A001 service entry/entries. Tap a device to connect.{1}",
                    manager.PairedDevices.Count,
                    activeSuffix);
            }
            else
            {
                StatusDetailText.Text = "No paired A001 devices found. Pair in PC Settings -> Bluetooth first.";
            }

            DevicesListView.ItemsSource = manager.PairedDevices;
            if (manager.PairedDevices.Count == 0 && !manager.IsRefreshingDevices)
            {
                DevicesListView.Visibility = Visibility.Collapsed;
                EmptyStatePanel.Visibility = Visibility.Visible;
            }
            else
            {
                DevicesListView.Visibility = Visibility.Visible;
                EmptyStatePanel.Visibility = Visibility.Collapsed;
            }
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.BleManager != null)
            {
                await App.BleManager.RefreshPairedDevicesAsync();
            }
        }

        private void LogButton_Click(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(LogPage));
        }

        private void DevicesListView_ItemClick(object sender, ItemClickEventArgs e)
        {
            QcyPairedDevice device = e.ClickedItem as QcyPairedDevice;
            if (device != null)
            {
                Frame.Navigate(typeof(DeviceDetailPage), device);
            }
        }
    }
}
