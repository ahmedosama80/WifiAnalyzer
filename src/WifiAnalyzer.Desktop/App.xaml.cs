using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.Services;
using WifiAnalyzer.Desktop.ViewModels;
using WifiAnalyzer.Desktop.Views;

namespace WifiAnalyzer.Desktop
{
    /// <summary>Composition root: creates the services, view model and window.</summary>
    public partial class App : Application
    {
        private MainViewModel? _viewModel;
        private TrayService? _tray;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandledException;

            // "--demo" shows simulated networks, for machines without a Wi-Fi adapter.
            bool demo = e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
            IWifiScanner scanner = demo ? new DemoWifiScanner() : new NativeWifiScanner();

            _viewModel = new MainViewModel(scanner, new DialogService(), demo);
            var window = new MainWindow { DataContext = _viewModel };
            MainWindow = window;
            _tray = new TrayService(_viewModel, window);
            window.ContentRendered += (_, _) => _viewModel.Start();
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _tray?.Dispose();
            _viewModel?.Dispose();
            base.OnExit(e);
        }

        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            ErrorLog.Write(e.Exception);
            MessageBox.Show(
                $"Something went wrong:\n{e.Exception.Message}\n\nDetails: {ErrorLog.FilePath}",
                "Wi-Fi Analyzer", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
            if (MainWindow is not { IsLoaded: true }) Shutdown(1);
        }
    }
}
