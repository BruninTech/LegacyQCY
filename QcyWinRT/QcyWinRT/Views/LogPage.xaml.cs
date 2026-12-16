using System;
using System.Globalization;
using System.Threading.Tasks;
using QcyWinRT.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace QcyWinRT.Views
{
    public sealed partial class LogPage : Page
    {
        public LogPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            QcyBleManager manager = App.BleManager;
            if (manager != null)
            {
                manager.LogUpdated += OnLogUpdated;
                PathsInfoText.Text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Log: {0}  |  Backup: {1}",
                    manager.LogFilePath,
                    manager.BackupStore.JsonFilePath);
            }
            RefreshLogText();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            if (App.BleManager != null)
            {
                App.BleManager.LogUpdated -= OnLogUpdated;
            }
        }

        private void OnLogUpdated(object sender, EventArgs e)
        {
            RefreshLogText();
        }

        private void RefreshLogText()
        {
            if (App.BleManager == null)
            {
                return;
            }

            string text = App.BleManager.LogText;
            LogTextBox.Text = !string.IsNullOrEmpty(text) ? text : "(empty)";
            if (LogTextBox.Text.Length > 0)
            {
                LogTextBox.Select(LogTextBox.Text.Length, 0);
            }
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (Frame.CanGoBack)
            {
                Frame.GoBack();
            }
        }

        private async void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            string text = (App.BleManager != null) ? App.BleManager.LogText : string.Empty;
            DataPackage package = new DataPackage();
            package.SetText(!string.IsNullOrEmpty(text) ? text : string.Empty);
            Clipboard.SetContent(package);

            CopyButton.Content = "Copied";
            await Task.Delay(1500);
            CopyButton.Content = "Copy";
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            if (App.BleManager != null)
            {
                App.BleManager.ClearLog();
                RefreshLogText();
            }
        }
    }
}
