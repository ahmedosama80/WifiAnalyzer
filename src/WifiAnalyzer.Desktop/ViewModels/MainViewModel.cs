using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.Services;

namespace WifiAnalyzer.Desktop.ViewModels
{
    public sealed record BandOption(string Label, WifiBand? Band);

    /// <summary>State and behaviour of the main window.</summary>
    public sealed partial class MainViewModel : ObservableObject, IDisposable
    {
        private static readonly Color[] Palette = new[]
        {
            "#1F77B4", "#FF7F0E", "#2CA02C", "#D62728", "#9467BD", "#8C564B",
            "#E377C2", "#17BECF", "#BCBD22", "#393B79", "#637939", "#843C39"
        }.Select(hex => (Color)ColorConverter.ConvertFromString(hex)).ToArray();

        private readonly IWifiScanner _scanner;
        private readonly IDialogService _dialogs;
        private readonly DispatcherTimer _timer = new();
        private readonly CancellationTokenSource _shutdown = new();
        private readonly Dictionary<string, NetworkRowViewModel> _rowsByKey = new();

        private WifiAdapter? _selectedAdapter;
        private BandOption _selectedBand;
        private int _minimumRssi = -100;
        private string _searchText = string.Empty;
        private bool _autoRefresh = true;
        private int _intervalSeconds = 10;
        private bool _isScanning;
        private bool _updating;
        private bool _firstRead = true;
        private string _status = "Starting...";
        private string _errorMessage = string.Empty;
        private bool _isAccessDenied;
        private string _insight = "No networks detected yet.";
        private string? _selectedKey;
        private IReadOnlyList<NetworkRowViewModel> _visibleRows = Array.Empty<NetworkRowViewModel>();
        private int _colorIndex;

        public MainViewModel(IWifiScanner scanner, IDialogService dialogs, bool isDemo)
        {
            _scanner = scanner;
            _dialogs = dialogs;
            IsDemo = isDemo;

            BandOptions = new[]
            {
                new BandOption("All bands", null),
                new BandOption("2.4 GHz", WifiBand.Band24GHz),
                new BandOption("5 GHz", WifiBand.Band5GHz),
                new BandOption("6 GHz", WifiBand.Band6GHz)
            };
            _selectedBand = BandOptions[0];

            NetworksView = CollectionViewSource.GetDefaultView(Rows);
            NetworksView.Filter = item => item is NetworkRowViewModel row && Matches(row);
            NetworksView.SortDescriptions.Add(
                new SortDescription(nameof(NetworkRowViewModel.RssiDbm), ListSortDirection.Descending));
            // Keeps the legend in step when the user sorts the table.
            ((System.Collections.Specialized.INotifyCollectionChanged)NetworksView).CollectionChanged +=
                (_, _) => { if (!_updating) PublishVisibleRows(); };

            ScanCommand = new AsyncRelayCommand(RefreshAsync);
            ExportCommand = new RelayCommand(Export);
            OpenLocationSettingsCommand = new RelayCommand(_dialogs.OpenLocationSettings);
            ResetFiltersCommand = new RelayCommand(ResetFilters);

            _timer.Tick += (_, _) => ScanCommand.Execute(null);
            InitializeFeatures();
        }

        public bool IsDemo { get; }

        public ObservableCollection<WifiAdapter> Adapters { get; } = new();
        public ObservableCollection<NetworkRowViewModel> Rows { get; } = new();
        public ICollectionView NetworksView { get; }
        public IReadOnlyList<BandOption> BandOptions { get; }
        public IReadOnlyList<int> Intervals { get; } = new[] { 5, 10, 30, 60 };

        public ICommand ScanCommand { get; }
        public ICommand ExportCommand { get; }
        public ICommand OpenLocationSettingsCommand { get; }
        public ICommand ResetFiltersCommand { get; }

        /// <summary>Rows that pass the filters; drives the charts and legend.</summary>
        public IReadOnlyList<NetworkRowViewModel> VisibleRows
        {
            get => _visibleRows;
            private set => Set(ref _visibleRows, value);
        }

        public WifiAdapter? SelectedAdapter
        {
            get => _selectedAdapter;
            set
            {
                if (Set(ref _selectedAdapter, value) && !_updating) ClearRows();
            }
        }

        public BandOption SelectedBand
        {
            get => _selectedBand;
            set
            {
                if (value == null || !Set(ref _selectedBand, value)) return;
                ApplyFilters();
                Raise(nameof(Show24Chart));
                Raise(nameof(Show5Chart));
                Raise(nameof(ShowNoChartNote));
            }
        }

        /// <summary>The band filter also decides which spectrum graphs are shown.</summary>
        public bool Show24Chart => SelectedBand.Band is null or WifiBand.Band24GHz;
        public bool Show5Chart => !_adapterLacks5GHz && (SelectedBand.Band is null or WifiBand.Band5GHz);
        public bool ShowNoChartNote => !Show24Chart && !Show5Chart;

        public int MinimumRssi
        {
            get => _minimumRssi;
            set { if (Set(ref _minimumRssi, value)) ApplyFilters(); }
        }

        public string SearchText
        {
            get => _searchText;
            set { if (Set(ref _searchText, value ?? string.Empty)) ApplyFilters(); }
        }

        public bool AutoRefresh
        {
            get => _autoRefresh;
            set { if (Set(ref _autoRefresh, value)) RestartTimer(); }
        }

        public int IntervalSeconds
        {
            get => _intervalSeconds;
            set { if (Set(ref _intervalSeconds, value)) RestartTimer(); }
        }

        public bool IsScanning
        {
            get => _isScanning;
            private set => Set(ref _isScanning, value);
        }

        public string Status
        {
            get => _status;
            private set => Set(ref _status, value);
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            private set { if (Set(ref _errorMessage, value)) Raise(nameof(HasError)); }
        }

        public bool HasError => ErrorMessage.Length > 0;

        public bool IsAccessDenied
        {
            get => _isAccessDenied;
            private set => Set(ref _isAccessDenied, value);
        }

        public string Insight
        {
            get => _insight;
            private set => Set(ref _insight, value);
        }

        /// <summary>Key of the highlighted network, shared by charts, legend and table.</summary>
        public string? SelectedKey
        {
            get => _selectedKey;
            set
            {
                // Controls push null while their items are being rebuilt; ignore that.
                if (_updating) return;
                if (Set(ref _selectedKey, value)) Raise(nameof(SelectedRow));
            }
        }

        public NetworkRowViewModel? SelectedRow
        {
            get => _selectedKey != null && _rowsByKey.TryGetValue(_selectedKey, out var row) ? row : null;
            set => SelectedKey = value?.Key;
        }

        /// <summary>Called once the window is shown.</summary>
        public void Start()
        {
            ScanCommand.Execute(null);
        }

        public void Dispose()
        {
            _timer.Stop();
            _shutdown.Cancel();
            _scanner.Dispose();
        }

        private async Task RefreshAsync()
        {
            if (_shutdown.IsCancellationRequested) return;
            _timer.Stop();
            IsScanning = true;
            Status = "Scanning...";
            try
            {
                CancellationToken token = _shutdown.Token;
                SyncAdapters(await _scanner.GetAdaptersAsync(token));

                WifiAdapter? adapter = SelectedAdapter;
                if (adapter == null)
                {
                    ClearRows();
                    ShowError("No Wi-Fi adapter was found. Connect or enable one; the app will keep checking.", false);
                    return;
                }

                await LoadDetailsAsync(adapter, token);

                if (_firstRead)
                {
                    // Show what Windows already knows while the first scan is running.
                    _firstRead = false;
                    ApplyNetworks(await _scanner.ReadCachedAsync(adapter, token));
                }

                IReadOnlyList<WifiNetwork> networks = await _scanner.ScanAsync(adapter, token);
                if (adapter.Id != SelectedAdapter?.Id) return; // user switched adapter during the scan

                ApplyNetworks(networks);
                ErrorMessage = string.Empty;
                IsAccessDenied = false;
                Status = $"Updated {DateTime.Now:HH:mm:ss}: {networks.Count} network(s), {VisibleRows.Count} shown.";
            }
            catch (OperationCanceledException)
            {
                // The application is closing.
            }
            catch (WifiException ex)
            {
                if (ex.Kind is WifiErrorKind.AccessDenied or WifiErrorKind.AdapterMissing) ClearRows();
                ShowError(ex.Message, ex.Kind == WifiErrorKind.AccessDenied);
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
                ShowError($"Unexpected error: {ex.Message} (details in {ErrorLog.FilePath})", false);
            }
            finally
            {
                IsScanning = false;
                RestartTimer();
            }
        }

        private void ShowError(string message, bool accessDenied)
        {
            ErrorMessage = message;
            IsAccessDenied = accessDenied;
            Status = "Scan failed.";
        }

        private void RestartTimer()
        {
            _timer.Stop();
            if (!AutoRefresh || IsScanning || _shutdown.IsCancellationRequested) return;
            _timer.Interval = TimeSpan.FromSeconds(IntervalSeconds);
            _timer.Start();
        }

        private void SyncAdapters(IReadOnlyList<WifiAdapter> found)
        {
            if (found.SequenceEqual(Adapters)) return;

            Guid? previous = SelectedAdapter?.Id;
            _updating = true;
            try
            {
                Adapters.Clear();
                foreach (WifiAdapter adapter in found) Adapters.Add(adapter);
                _selectedAdapter = Adapters.FirstOrDefault(a => a.Id == previous) ?? Adapters.FirstOrDefault();
            }
            finally
            {
                _updating = false;
            }

            Raise(nameof(SelectedAdapter));
        }

        private void ApplyNetworks(IReadOnlyList<WifiNetwork> networks)
        {
            _updating = true;
            try
            {
                var seen = new HashSet<string>();
                foreach (WifiNetwork network in networks)
                {
                    if (!seen.Add(network.Key)) continue;
                    if (_rowsByKey.TryGetValue(network.Key, out NetworkRowViewModel? row))
                    {
                        row.Update(network);
                    }
                    else
                    {
                        row = new NetworkRowViewModel(network, Palette[_colorIndex++ % Palette.Length]);
                        _rowsByKey.Add(network.Key, row);
                        Rows.Add(row);
                    }
                }

                foreach (string key in _rowsByKey.Keys.Where(k => !seen.Contains(k)).ToList())
                {
                    Rows.Remove(_rowsByKey[key]);
                    _rowsByKey.Remove(key);
                }

                foreach (NetworkRowViewModel r in Rows)
                    r.SetRecommendation(CongestionAnalyzer.RecommendFor(r.Network, networks)?.Text ?? "n/a");

                NetworksView.Refresh(); // re-applies filters and the user's sort order
            }
            finally
            {
                _updating = false;
            }

            PublishVisibleRows();
            Insight = CongestionAnalyzer.BuildSummary(networks.ToList());
            OnScanApplied(networks);
        }

        private void ApplyFilters()
        {
            _updating = true;
            try
            {
                NetworksView.Refresh();
            }
            finally
            {
                _updating = false;
            }

            PublishVisibleRows();
            Status = $"{VisibleRows.Count} of {Rows.Count} network(s) shown.";
        }

        private void PublishVisibleRows()
        {
            _updating = true;
            try
            {
                VisibleRows = NetworksView.Cast<NetworkRowViewModel>().ToList();
            }
            finally
            {
                _updating = false;
            }

            // Restore the highlight after the lists were rebuilt.
            Raise(nameof(SelectedKey));
            Raise(nameof(SelectedRow));
        }

        private void ClearRows()
        {
            if (Rows.Count == 0) return;
            ApplyNetworks(Array.Empty<WifiNetwork>());
        }

        private bool Matches(NetworkRowViewModel row)
        {
            if (SelectedBand.Band is WifiBand band && row.Network.Band != band) return false;
            if (row.RssiDbm < MinimumRssi) return false;

            string search = SearchText.Trim();
            return search.Length == 0 ||
                   row.Ssid.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                   row.Bssid.Contains(search, StringComparison.OrdinalIgnoreCase);
        }

        private void ResetFilters()
        {
            SelectedBand = BandOptions[0];
            MinimumRssi = -100;
            SearchText = string.Empty;
        }

        private void Export()
        {
            // Snapshot first: a scan may update the list while the dialog is open.
            List<WifiNetwork> snapshot = NetworksView.Cast<NetworkRowViewModel>().Select(r => r.Network).ToList();
            if (snapshot.Count == 0)
            {
                Status = "Nothing to export.";
                return;
            }

            string? path = _dialogs.AskCsvPath($"wifi-scan-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            if (path == null) return;

            try
            {
                CsvExporter.Save(path, snapshot);
                Status = $"Exported {snapshot.Count} network(s) to {path}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ErrorLog.Write(ex);
                ShowError($"Could not save the file: {ex.Message}", false);
                Status = "Export failed.";
            }
        }
    }
}
