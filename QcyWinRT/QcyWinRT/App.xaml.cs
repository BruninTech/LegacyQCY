using System;
using QcyWinRT.Services;
using QcyWinRT.Views;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace QcyWinRT
{
    public sealed partial class App : Application
    {
        public static QcyBleManager BleManager { get; private set; }

        public App()
        {
            InitializeComponent();
            Suspending += OnSuspending;
        }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            Frame rootFrame = Window.Current.Content as Frame;

            if (rootFrame == null)
            {
                rootFrame = new Frame();
                Window.Current.Content = rootFrame;
            }

            if (BleManager == null)
            {
                BleManager = new QcyBleManager(Window.Current.Dispatcher);
                FireAndForget(BleManager.InitializeAsync());
            }

            if (rootFrame.Content == null)
            {
                rootFrame.Navigate(typeof(DevicePickerPage), e.Arguments);
            }

            Window.Current.Activate();
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            SuspendingDeferral deferral = e.SuspendingOperation.GetDeferral();
            deferral.Complete();
        }

        private static void FireAndForget(System.Threading.Tasks.Task task)
        {
        }
    }
}
