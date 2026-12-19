using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using WifiAnalyzer.Desktop.ViewModels;
using WifiAnalyzer.Desktop.Views;
using Forms = System.Windows.Forms;

namespace WifiAnalyzer.Desktop.Services
{
    /// <summary>Notification-area icon showing the live signal, plus the mini meter window.</summary>
    public sealed class TrayService : IDisposable
    {
        private readonly MainViewModel _viewModel;
        private readonly Window _window;
        private readonly Forms.NotifyIcon _icon;
        private MiniMeterWindow? _meter;
        private Icon? _currentIcon;

        public TrayService(MainViewModel viewModel, Window window)
        {
            _viewModel = viewModel;
            _window = window;

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open", null, (_, _) => Restore());
            menu.Items.Add("Mini signal meter", null, (_, _) => ShowMeter());
            menu.Items.Add("Scan now", null, (_, _) => _viewModel.ScanCommand.Execute(null));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Application.Current.Shutdown());

            _icon = new Forms.NotifyIcon { ContextMenuStrip = menu, Visible = true, Text = "Wi-Fi Analyzer" };
            _icon.DoubleClick += (_, _) => Restore();

            _viewModel.MiniMeterRequested += ShowMeter;
            _viewModel.PropertyChanged += OnViewModelChanged;
            _window.StateChanged += (_, _) =>
            {
                if (_window.WindowState == WindowState.Minimized && _viewModel.MinimizeToTray) _window.Hide();
            };

            UpdateIcon();
        }

        public void Dispose()
        {
            _viewModel.MiniMeterRequested -= ShowMeter;
            _viewModel.PropertyChanged -= OnViewModelChanged;
            _icon.Visible = false;
            _icon.Dispose();
            ReleaseIcon();
        }

        private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(MainViewModel.ConnectedText) or nameof(MainViewModel.ConnectedRssi)) UpdateIcon();
        }

        private void Restore()
        {
            _window.Show();
            _window.WindowState = WindowState.Normal;
            _window.Activate();
        }

        private void ShowMeter()
        {
            if (_meter is { IsLoaded: true })
            {
                _meter.Activate();
                return;
            }

            _meter = new MiniMeterWindow { DataContext = _viewModel };
            _meter.Show();
        }

        private void UpdateIcon()
        {
            int? rssi = _viewModel.ConnectedRssi;
            string tip = rssi == null
                ? "Wi-Fi Analyzer: not connected"
                : $"{_viewModel.ConnectedSsid}: {_viewModel.ConnectedText}";
            _icon.Text = tip.Length > 63 ? tip[..63] : tip; // NotifyIcon limit

            Color back = rssi == null ? Color.Gray : rssi >= -60 ? Color.SeaGreen : rssi >= -70 ? Color.DarkOrange : Color.Firebrick;
            using var bitmap = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bitmap))
            using (var brush = new SolidBrush(back))
            using (var font = new Font("Segoe UI", 7.5f, System.Drawing.FontStyle.Bold))
            {
                g.Clear(back);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(rssi == null ? "--" : Math.Abs(rssi.Value).ToString(), font, Brushes.White, -1, 1);
            }

            IntPtr handle = bitmap.GetHicon();
            Icon fresh = Icon.FromHandle(handle);
            _icon.Icon = fresh;
            ReleaseIcon();
            _currentIcon = fresh;
        }

        private void ReleaseIcon()
        {
            if (_currentIcon == null) return;
            DestroyIcon(_currentIcon.Handle);
            _currentIcon.Dispose();
            _currentIcon = null;
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }
}
