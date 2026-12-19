using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.Services;

namespace WifiAnalyzer.Desktop.ViewModels
{
    /// <summary>Signal history, security audit, snapshots, connection log, mini meter and heatmap.</summary>
    public sealed partial class MainViewModel
    {
        private const int MaxLogEntries = 500;
        private static readonly string ConnectionLogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WifiAnalyzer", "connection.log");

        private static readonly Brush GoodBrush = Frozen(Color.FromRgb(0x2E, 0xA0, 0x43));
        private static readonly Brush FairBrush = Frozen(Color.FromRgb(0xE0, 0x8A, 0x00));
        private static readonly Brush WeakBrush = Frozen(Color.FromRgb(0xD6, 0x27, 0x28));
        private static readonly Brush NoneBrush = Frozen(Color.FromRgb(0x88, 0x88, 0x88));

        private readonly ConnectionTracker _tracker = new();
        private readonly Dictionary<string, List<HeatPoint>> _heat = new();

        private string _connectedSsid = "Not connected";
        private string _connectedText = "-";
        private double _connectedQuality;
        private Brush _meterBrush = NoneBrush;
        private bool _minimizeToTray;
        private string _securitySummary = string.Empty;
        private string _changesSummary = "Save a snapshot now, then compare it with a later scan.";
        private string? _heatKey;
        private ImageSource? _heatPlan;
        private IReadOnlyList<HeatPoint> _heatPoints = Array.Empty<HeatPoint>();
        private bool _heatBusy;

        private AdapterDetails? _details;
        private bool _adapterLacks5GHz;
        private string _infoAp = "-", _infoFrequency = "-", _infoCard = "-", _infoDriver = "-", _infoConnection = "-";
        private string _info5Ghz = "-";
        private Brush _info5GhzBrush = NoneBrush;

        public event Action? MiniMeterRequested;

        public string InfoAp { get => _infoAp; private set => Set(ref _infoAp, value); }
        public string InfoFrequency { get => _infoFrequency; private set => Set(ref _infoFrequency, value); }
        public string InfoCard { get => _infoCard; private set => Set(ref _infoCard, value); }
        public string InfoDriver { get => _infoDriver; private set => Set(ref _infoDriver, value); }
        public string InfoConnection { get => _infoConnection; private set => Set(ref _infoConnection, value); }
        public string Info5Ghz { get => _info5Ghz; private set => Set(ref _info5Ghz, value); }
        public Brush Info5GhzBrush { get => _info5GhzBrush; private set => Set(ref _info5GhzBrush, value); }

        public SignalHistory History { get; } = new();
        public int HistoryVersion { get; private set; }
        public ObservableCollection<SecurityFinding> Findings { get; } = new();
        public ObservableCollection<NetworkChange> Changes { get; } = new();
        public ObservableCollection<ConnectionEvent> ConnectionLog { get; } = new();

        public ICommand SaveSnapshotCommand { get; private set; } = null!;
        public ICommand CompareSnapshotCommand { get; private set; } = null!;
        public ICommand ClearLogCommand { get; private set; } = null!;
        public ICommand MiniMeterCommand { get; private set; } = null!;
        public ICommand LoadPlanCommand { get; private set; } = null!;
        public ICommand ClearHeatCommand { get; private set; } = null!;
        public ICommand HeatAddCommand { get; private set; } = null!;
        public ICommand HeatRemoveCommand { get; private set; } = null!;

        public string ConnectedSsid { get => _connectedSsid; private set => Set(ref _connectedSsid, value); }
        public string ConnectedText { get => _connectedText; private set => Set(ref _connectedText, value); }
        public double ConnectedQuality { get => _connectedQuality; private set => Set(ref _connectedQuality, value); }
        public Brush MeterBrush { get => _meterBrush; private set => Set(ref _meterBrush, value); }
        public int? ConnectedRssi { get; private set; }

        public bool MinimizeToTray { get => _minimizeToTray; set => Set(ref _minimizeToTray, value); }
        public string SecuritySummary { get => _securitySummary; private set => Set(ref _securitySummary, value); }
        public string ChangesSummary { get => _changesSummary; private set => Set(ref _changesSummary, value); }

        public string? HeatKey
        {
            get => _heatKey;
            set
            {
                if (!Set(ref _heatKey, value)) return;
                PublishHeat();
            }
        }

        public ImageSource? HeatPlan { get => _heatPlan; private set => Set(ref _heatPlan, value); }
        public IReadOnlyList<HeatPoint> HeatPoints { get => _heatPoints; private set => Set(ref _heatPoints, value); }

        private void InitializeFeatures()
        {
            SaveSnapshotCommand = new RelayCommand(SaveSnapshot);
            CompareSnapshotCommand = new RelayCommand(CompareSnapshot);
            ClearLogCommand = new RelayCommand(ConnectionLog.Clear);
            MiniMeterCommand = new RelayCommand(() => MiniMeterRequested?.Invoke());
            LoadPlanCommand = new RelayCommand(LoadPlan);
            ClearHeatCommand = new RelayCommand(() =>
            {
                if (_heatKey != null) _heat.Remove(_heatKey);
                PublishHeat();
            });
            HeatAddCommand = new RelayCommand<Point>(p => _ = MeasureAsync(p));
            HeatRemoveCommand = new RelayCommand<Point>(RemoveNearestHeatPoint);

            try
            {
                string extra = Path.Combine(AppContext.BaseDirectory, "oui.csv");
                if (File.Exists(extra)) VendorLookup.LoadFile(extra);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorLog.Write(ex);
            }
        }

        /// <summary>Feeds every applied scan to the features that track data over time.</summary>
        private void OnScanApplied(IReadOnlyList<WifiNetwork> networks)
        {
            UpdateMeter(networks.FirstOrDefault(n => n.IsConnected));
            UpdateInfo(networks);

            var findings = SecurityAuditor.Audit(networks);
            Findings.Clear();
            foreach (SecurityFinding f in findings) Findings.Add(f);
            SecuritySummary = SecurityAuditor.Summarize(findings);

            if (networks.Count == 0) return;

            DateTime now = DateTime.Now;
            History.Add(now, networks);
            HistoryVersion = History.Version;
            Raise(nameof(HistoryVersion));

            foreach (ConnectionEvent e in _tracker.Observe(networks, now))
            {
                ConnectionLog.Insert(0, e);
                AppendLog(e);
            }

            while (ConnectionLog.Count > MaxLogEntries) ConnectionLog.RemoveAt(ConnectionLog.Count - 1);
        }

        private async Task LoadDetailsAsync(WifiAdapter adapter, System.Threading.CancellationToken token)
        {
            try
            {
                _details = await _scanner.GetDetailsAsync(adapter, token);
            }
            catch (WifiException ex)
            {
                ErrorLog.Write(ex); // the info box is optional; scanning continues
                _details = null;
            }
        }

        private void UpdateInfo(IReadOnlyList<WifiNetwork> networks)
        {
            WifiNetwork? ap = networks.FirstOrDefault(n => n.IsConnected);
            AdapterDetails? d = _details;

            InfoAp = ap == null ? "Not connected" : $"{ap.DisplayName}  ({ap.Bssid})";
            InfoFrequency = ap == null
                ? "-"
                : $"{ap.PrimaryFrequencyMhz} MHz, channel {ap.Channel}, {ap.ChannelWidthMhz} MHz wide, {CsvExporter.BandName(ap.Band)}";
            InfoCard = SelectedAdapter?.Description ?? "No adapter";

            string driver = d == null ? string.Empty : string.Join("  ",
                new[] { d.DriverProvider, d.DriverVersion.Length > 0 ? "v" + d.DriverVersion : string.Empty, d.DriverDate }
                    .Where(t => t.Length > 0));
            InfoDriver = driver.Length > 0 ? driver : "unknown";

            string name = d?.ConnectionName ?? string.Empty;
            string profile = d?.ProfileName ?? string.Empty;
            InfoConnection = name.Length == 0 && profile.Length == 0
                ? "unknown"
                : profile.Length == 0 ? name : $"{name}  (profile: {profile})";

            bool seen5 = networks.Any(n => n.Band == WifiBand.Band5GHz);

            // An adapter that cannot do 5 GHz (and sees no 5 GHz network) gets no 5 GHz graph.
            bool lacks5 = d?.Supports5GHz == false && !seen5;
            if (lacks5 != _adapterLacks5GHz)
            {
                _adapterLacks5GHz = lacks5;
                Raise(nameof(Show5Chart));
                Raise(nameof(ShowNoChartNote));
            }

            if (d?.Supports5GHz == true)
            {
                Info5Ghz = seen5 ? "Supported" : "Supported (no 5 GHz networks in range right now)";
                Info5GhzBrush = GoodBrush;
            }
            else if (d?.Supports5GHz == false && !seen5)
            {
                Info5Ghz = "5 GHz disabled: this adapter is 2.4 GHz only";
                Info5GhzBrush = WeakBrush;
            }
            else if (d?.Supports5GHz == false)
            {
                Info5Ghz = "Reported as not supported, but 5 GHz networks are visible";
                Info5GhzBrush = FairBrush;
            }
            else
            {
                Info5Ghz = seen5 ? "Supported (5 GHz networks seen)" : "unknown";
                Info5GhzBrush = seen5 ? GoodBrush : NoneBrush;
            }
        }

        private void UpdateMeter(WifiNetwork? connected)
        {
            if (connected == null)
            {
                ConnectedRssi = null;
                ConnectedSsid = "Not connected";
                ConnectedText = "-";
                ConnectedQuality = 0;
                MeterBrush = NoneBrush;
            }
            else
            {
                ConnectedRssi = connected.RssiDbm;
                ConnectedSsid = connected.DisplayName;
                ConnectedText = $"{connected.RssiDbm} dBm  {CongestionAnalyzer.DescribeSignal(connected.RssiDbm)}";
                ConnectedQuality = Math.Clamp(2 * (connected.RssiDbm + 100), 0, 100);
                MeterBrush = connected.RssiDbm >= -60 ? GoodBrush : connected.RssiDbm >= -70 ? FairBrush : WeakBrush;
            }

            Raise(nameof(ConnectedRssi));
        }

        private static void AppendLog(ConnectionEvent e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConnectionLogPath)!);
                File.AppendAllText(ConnectionLogPath, $"{e.Time:yyyy-MM-dd HH:mm:ss}\t{e.Kind}\t{e.Message}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The on-screen log still works.
            }
        }

        // ---- Snapshots -------------------------------------------------------------------------

        private void SaveSnapshot()
        {
            List<WifiNetwork> all = Rows.Select(r => r.Network).ToList();
            if (all.Count == 0) { Status = "Nothing to save yet."; return; }

            string? path = _dialogs.AskSavePath($"wifi-snapshot-{DateTime.Now:yyyyMMdd-HHmmss}.json", "Snapshot (*.json)|*.json");
            if (path == null) return;

            try
            {
                SnapshotStore.Save(path, all, DateTime.Now);
                Status = $"Snapshot of {all.Count} network(s) saved to {path}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ErrorLog.Write(ex);
                ShowError($"Could not save the snapshot: {ex.Message}", false);
            }
        }

        private void CompareSnapshot()
        {
            string? path = _dialogs.AskOpenPath("Snapshot (*.json)|*.json");
            if (path == null) return;

            try
            {
                ScanSnapshot old = SnapshotStore.Load(path);
                var changes = SnapshotDiff.Compare(old.Networks, Rows.Select(r => r.Network));
                Changes.Clear();
                foreach (NetworkChange c in changes) Changes.Add(c);

                ChangesSummary = $"Compared with snapshot from {old.TakenAt:g}: " +
                                 $"{changes.Count(c => c.Kind == ChangeKind.Added)} new, " +
                                 $"{changes.Count(c => c.Kind == ChangeKind.Removed)} gone, " +
                                 $"{changes.Count(c => c.Kind == ChangeKind.Changed)} changed.";
                Status = "Snapshot compared. See the Changes tab.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {
                ErrorLog.Write(ex);
                ShowError($"Could not read the snapshot: {ex.Message}", false);
            }
        }

        // ---- Heatmap ---------------------------------------------------------------------------

        private void LoadPlan()
        {
            string? path = _dialogs.AskOpenPath("Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp");
            if (path == null) return;

            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad; // do not keep the file locked
                image.UriSource = new Uri(path);
                image.EndInit();
                image.Freeze();
                HeatPlan = image;
                Status = "Floor plan loaded.";
            }
            catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or
                                        ArgumentException or InvalidOperationException)
            {
                ErrorLog.Write(ex);
                ShowError($"Could not open the image: {ex.Message}", false);
            }
        }

        private async Task MeasureAsync(Point spot)
        {
            if (_heatBusy) return;
            WifiAdapter? adapter = SelectedAdapter;
            string? key = _heatKey;
            if (key == null || adapter == null)
            {
                Status = "Pick a network for the heatmap first.";
                return;
            }

            _heatBusy = true;
            Status = "Measuring...";
            try
            {
                IReadOnlyList<WifiNetwork> networks = await _scanner.ScanAsync(adapter, _shutdown.Token);
                if (adapter.Id != SelectedAdapter?.Id) return;

                WifiNetwork? target = networks.FirstOrDefault(n => n.Key == key);
                ApplyNetworks(networks);
                if (target == null) { Status = "That network was not seen in this scan; try again."; return; }

                if (!_heat.TryGetValue(key, out List<HeatPoint>? list)) _heat[key] = list = new List<HeatPoint>();
                list.Add(new HeatPoint(spot.X, spot.Y, target.RssiDbm));
                PublishHeat();
                Status = $"Recorded {target.RssiDbm} dBm ({list.Count} point(s)).";
            }
            catch (OperationCanceledException)
            {
            }
            catch (WifiException ex)
            {
                ShowError(ex.Message, ex.Kind == WifiErrorKind.AccessDenied);
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                ShowError($"Unexpected error: {ex.Message}", false);
            }
            finally
            {
                _heatBusy = false;
            }
        }

        private void RemoveNearestHeatPoint(Point spot)
        {
            if (_heatKey == null || !_heat.TryGetValue(_heatKey, out List<HeatPoint>? list) || list.Count == 0) return;

            HeatPoint nearest = list.OrderBy(p => Math.Pow(p.X - spot.X, 2) + Math.Pow(p.Y - spot.Y, 2)).First();
            if (Math.Pow(nearest.X - spot.X, 2) + Math.Pow(nearest.Y - spot.Y, 2) > 0.0025) return; // farther than 5 %
            list.Remove(nearest);
            PublishHeat();
        }

        private void PublishHeat() =>
            HeatPoints = _heatKey != null && _heat.TryGetValue(_heatKey, out List<HeatPoint>? list)
                ? list.ToList()
                : Array.Empty<HeatPoint>();

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
