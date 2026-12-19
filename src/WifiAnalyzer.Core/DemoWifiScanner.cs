using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace WifiAnalyzer.Core
{
    /// <summary>Generates made-up networks so the UI can be tried without a Wi-Fi adapter.</summary>
    public sealed class DemoWifiScanner : IWifiScanner
    {
        private static readonly WifiAdapter Adapter =
            new(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Demo adapter (simulated data)", "02:00:00:00:00:01");

        private readonly Random _random = new(7);

        private readonly WifiNetwork[] _networks =
        {
            Make("Demo-Home", 1, 6, 2437, 2437, 20, -45, "WPA2-PSK") with { IsConnected = true, ClientMac = "02:00:00:00:00:01" },
            Make("Demo-Neighbour", 2, 6, 2437, 2437, 20, -63, "WPA2-PSK"),
            Make("Demo-Cafe", 3, 3, 2422, 2432, 40, -71, "Open"),
            Make("Demo-Office", 4, 11, 2462, 2462, 20, -57, "WPA2-Enterprise"),
            Make("", 5, 1, 2412, 2412, 20, -80, "WEP"),
            Make("Demo-Home-5G", 6, 36, 5180, 5210, 80, -52, "WPA2/WPA3-Personal"),
            Make("Demo-Lab", 7, 44, 5220, 5230, 40, -68, "WPA3-SAE"),
            Make("Demo-Wide", 8, 100, 5500, 5570, 160, -74, "WPA2-PSK"),
            Make("Demo-Guest", 9, 149, 5745, 5775, 80, -66, "OWE (Enhanced Open)")
        };

        public Task<AdapterDetails> GetDetailsAsync(WifiAdapter adapter, CancellationToken cancellationToken) =>
            Task.FromResult(new AdapterDetails("Wi-Fi", "Demo Corp", "1.0.0.0", "2026-01-01", true, "Demo-Home"));

        public Task<IReadOnlyList<WifiAdapter>> GetAdaptersAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WifiAdapter>>(new[] { Adapter });

        public Task<IReadOnlyList<WifiNetwork>> ReadCachedAsync(WifiAdapter adapter, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<WifiNetwork>>(_networks.ToList());

        public async Task<IReadOnlyList<WifiNetwork>> ScanAsync(WifiAdapter adapter, CancellationToken cancellationToken)
        {
            await Task.Delay(700, cancellationToken).ConfigureAwait(false);
            return _networks
                .Select(n => n with { RssiDbm = Math.Clamp(n.RssiDbm + _random.Next(-3, 4), -95, -30) })
                .ToList();
        }

        public void Dispose()
        {
            // Nothing to release.
        }

        private static WifiNetwork Make(string ssid, int id, int channel, int primary, int center, int width, int rssi, string security) =>
            new()
            {
                Ssid = ssid,
                Bssid = $"02:AA:BB:CC:DD:{id:X2}",
                Channel = channel,
                PrimaryFrequencyMhz = primary,
                CenterFrequencyMhz = center,
                ChannelWidthMhz = width,
                RssiDbm = rssi,
                Security = security,
                Standard = primary < 3000 ? "802.11n" : "802.11ax"
            };
    }
}
