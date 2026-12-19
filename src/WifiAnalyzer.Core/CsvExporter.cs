using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WifiAnalyzer.Core
{
    /// <summary>Writes networks as RFC 4180 style CSV.</summary>
    public static class CsvExporter
    {
        private static readonly string[] Header =
        {
            "SSID", "BSSID", "Channel", "Band", "PrimaryFrequencyMHz", "CenterFrequencyMHz",
            "SecondCenterFrequencyMHz", "ChannelWidthMHz", "RSSIdBm", "Security", "Standard",
            "ClientMAC", "Connected", "Stations", "ChannelUtilizationPercent"
        };

        public static void Write(TextWriter writer, IEnumerable<WifiNetwork> networks)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(networks);

            writer.Write(string.Join(",", Header) + "\r\n");
            foreach (WifiNetwork n in networks)
            {
                string[] fields =
                {
                    Text(n.Ssid), Text(n.Bssid), Number(n.Channel), Text(BandName(n.Band)),
                    Number(n.PrimaryFrequencyMhz), Number(n.CenterFrequencyMhz),
                    Number(n.SecondCenterFrequencyMhz), Number(n.ChannelWidthMhz), Number(n.RssiDbm),
                    Text(n.Security), Text(n.Standard), Text(n.ClientMac),
                    n.IsConnected ? "Yes" : "No",
                    Number(n.StationCount), Number(n.ChannelUtilizationPercent)
                };
                writer.Write(string.Join(",", fields) + "\r\n");
            }
        }

        /// <summary>Saves a UTF-8 (with BOM) file so Excel detects non-Latin SSIDs.</summary>
        public static void Save(string path, IEnumerable<WifiNetwork> networks)
        {
            using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
            Write(writer, networks);
        }

        public static string BandName(WifiBand band) => band switch
        {
            WifiBand.Band24GHz => "2.4 GHz",
            WifiBand.Band5GHz => "5 GHz",
            WifiBand.Band6GHz => "6 GHz",
            _ => "Unknown"
        };

        private static string Number(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        /// <summary>
        /// Escapes a text field. SSIDs are chosen by strangers, so values that a spreadsheet
        /// could run as a formula are prefixed with an apostrophe.
        /// </summary>
        private static string Text(string value)
        {
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;

            bool needsQuotes = value.Any(c => c == ',' || c == '"' || c == '\r' || c == '\n');
            return needsQuotes ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }
    }
}
