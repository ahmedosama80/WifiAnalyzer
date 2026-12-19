using System;
using System.Collections.Generic;

namespace WifiAnalyzer.Core
{
    /// <summary>Radio frequency band.</summary>
    public enum WifiBand
    {
        Unknown,
        Band24GHz,
        Band5GHz,
        Band6GHz
    }

    /// <summary>A wireless interface installed in this computer.</summary>
    public sealed record WifiAdapter(Guid Id, string Description, string MacAddress);

    /// <summary>One detected BSS (a single radio of an access point).</summary>
    public sealed record WifiNetwork
    {
        public string Ssid { get; init; } = string.Empty;

        /// <summary>Access point MAC address, formatted AA:BB:CC:DD:EE:FF.</summary>
        public string Bssid { get; init; } = string.Empty;

        /// <summary>Primary (control) channel number.</summary>
        public int Channel { get; init; }

        /// <summary>Centre frequency of the primary 20 MHz channel.</summary>
        public int PrimaryFrequencyMhz { get; init; }

        /// <summary>Centre frequency of the whole occupied block (first segment for 80+80).</summary>
        public int CenterFrequencyMhz { get; init; }

        /// <summary>Total occupied bandwidth in MHz.</summary>
        public int ChannelWidthMhz { get; init; } = 20;

        /// <summary>Centre of the second 80 MHz segment for 80+80 networks, otherwise null.</summary>
        public int? SecondCenterFrequencyMhz { get; init; }

        public int RssiDbm { get; init; }

        public string Security { get; init; } = "Unknown";

        public string Standard { get; init; } = string.Empty;

        /// <summary>
        /// MAC address of this computer's adapter, set only for the BSS it is connected to.
        /// A normal Wi-Fi scan cannot see the clients of other access points.
        /// </summary>
        public string ClientMac { get; init; } = string.Empty;

        public bool IsConnected { get; init; }

        /// <summary>Associated station count, if the AP advertises the BSS Load element.</summary>
        public int? StationCount { get; init; }

        /// <summary>Channel utilisation (0-100), if the AP advertises the BSS Load element.</summary>
        public int? ChannelUtilizationPercent { get; init; }

        public WifiBand Band => ChannelMath.GetBand(PrimaryFrequencyMhz);

        /// <summary>Identity used to track a network between scans.</summary>
        public string Key => Bssid + "|" + Ssid;

        public string DisplayName => string.IsNullOrEmpty(Ssid) ? "<hidden>" : Ssid;

        /// <summary>The frequency ranges (in MHz) occupied by this network.</summary>
        public IEnumerable<(double Low, double High, double Center)> Segments()
        {
            if (SecondCenterFrequencyMhz is int second)
            {
                yield return (CenterFrequencyMhz - 40, CenterFrequencyMhz + 40, CenterFrequencyMhz);
                yield return (second - 40, second + 40, second);
            }
            else
            {
                double half = ChannelWidthMhz / 2.0;
                yield return (CenterFrequencyMhz - half, CenterFrequencyMhz + half, CenterFrequencyMhz);
            }
        }
    }
}
