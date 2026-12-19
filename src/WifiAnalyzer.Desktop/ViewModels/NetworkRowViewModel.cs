using System.Windows.Media;
using WifiAnalyzer.Core;

namespace WifiAnalyzer.Desktop.ViewModels
{
    /// <summary>One row of the table and one legend entry. Updated in place between scans.</summary>
    public sealed class NetworkRowViewModel : ObservableObject
    {
        public NetworkRowViewModel(WifiNetwork network, Color color)
        {
            Network = network;
            Color = color;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Brush = brush;
        }

        public WifiNetwork Network { get; private set; }
        public Color Color { get; }
        public Brush Brush { get; }

        public string Key => Network.Key;
        public string Ssid => Network.DisplayName;
        public string Bssid => Network.Bssid;
        public int Channel => Network.Channel;
        public string Band => CsvExporter.BandName(Network.Band);
        public int PrimaryFrequencyMhz => Network.PrimaryFrequencyMhz;
        public int CenterFrequencyMhz => Network.CenterFrequencyMhz;
        public string CenterText => Network.SecondCenterFrequencyMhz is int second
            ? $"{Network.CenterFrequencyMhz} + {second}"
            : Network.CenterFrequencyMhz.ToString();
        public int ChannelWidthMhz => Network.ChannelWidthMhz;
        public int RssiDbm => Network.RssiDbm;
        public string Security => Network.Security;
        public string Standard => Network.Standard;
        public string ClientMac => Network.ClientMac;
        public bool IsConnected => Network.IsConnected;
        public int? StationCount => Network.StationCount;
        public int? Utilization => Network.ChannelUtilizationPercent;

        /// <summary>Suggested channel for this AP, set by the main view model after each scan.</summary>
        public string Recommendation { get; private set; } = string.Empty;

        public void SetRecommendation(string text)
        {
            if (text == Recommendation) return;
            Recommendation = text;
            Raise(nameof(Recommendation));
        }

        public string Vendor => VendorLookup.Lookup(Network.Bssid);
        public string PickerText => $"{Ssid}  {Bssid}";

        public string LegendText => $"{(IsConnected ? "★ " : string.Empty)}{Ssid}  ch {Channel}, {RssiDbm} dBm";

        public void Update(WifiNetwork network)
        {
            if (network == Network) return;
            Network = network;
            Raise(string.Empty); // every property may have changed
        }
    }
}
