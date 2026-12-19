using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace WifiAnalyzer.Core
{
    public sealed record ScanSnapshot(DateTime TakenAt, List<WifiNetwork> Networks);

    public enum ChangeKind { Added, Removed, Changed }

    public sealed record NetworkChange(ChangeKind Kind, WifiNetwork Network, string Details)
    {
        public string Ssid => Network.DisplayName;
        public string Bssid => Network.Bssid;
    }

    /// <summary>Saves scans as JSON and compares two scans.</summary>
    public static class SnapshotStore
    {
        private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

        public static void Save(string path, IEnumerable<WifiNetwork> networks, DateTime takenAt) =>
            File.WriteAllText(path, JsonSerializer.Serialize(new ScanSnapshot(takenAt, networks.ToList()), Options));

        /// <exception cref="InvalidDataException">The file is not a valid snapshot.</exception>
        public static ScanSnapshot Load(string path)
        {
            try
            {
                ScanSnapshot? snapshot = JsonSerializer.Deserialize<ScanSnapshot>(File.ReadAllText(path), Options);
                if (snapshot?.Networks == null) throw new InvalidDataException("The file contains no scan.");
                return snapshot;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("The file is not a Wi-Fi Analyzer snapshot.", ex);
            }
        }
    }

    public static class SnapshotDiff
    {
        /// <param name="rssiThreshold">Signal changes smaller than this (dB) are ignored as noise.</param>
        public static IReadOnlyList<NetworkChange> Compare(
            IEnumerable<WifiNetwork> before, IEnumerable<WifiNetwork> after, int rssiThreshold = 6)
        {
            Dictionary<string, WifiNetwork> old = before.GroupBy(n => n.Key).ToDictionary(g => g.Key, g => g.First());
            Dictionary<string, WifiNetwork> now = after.GroupBy(n => n.Key).ToDictionary(g => g.Key, g => g.First());
            var changes = new List<NetworkChange>();

            foreach (WifiNetwork n in now.Values.Where(n => !old.ContainsKey(n.Key)))
                changes.Add(new(ChangeKind.Added, n, $"New: channel {n.Channel}, {n.RssiDbm} dBm, {n.Security}"));

            foreach (WifiNetwork n in old.Values.Where(n => !now.ContainsKey(n.Key)))
                changes.Add(new(ChangeKind.Removed, n, $"Gone: was channel {n.Channel}, {n.RssiDbm} dBm"));

            foreach (WifiNetwork current in now.Values)
            {
                if (!old.TryGetValue(current.Key, out WifiNetwork? previous)) continue;

                var parts = new List<string>();
                if (previous.Channel != current.Channel) parts.Add($"channel {previous.Channel} -> {current.Channel}");
                if (previous.ChannelWidthMhz != current.ChannelWidthMhz)
                    parts.Add($"width {previous.ChannelWidthMhz} -> {current.ChannelWidthMhz} MHz");
                if (previous.Security != current.Security) parts.Add($"security {previous.Security} -> {current.Security}");
                int delta = current.RssiDbm - previous.RssiDbm;
                if (Math.Abs(delta) >= rssiThreshold)
                    parts.Add($"signal {previous.RssiDbm} -> {current.RssiDbm} dBm ({delta:+#;-#} dB)");

                if (parts.Count > 0) changes.Add(new(ChangeKind.Changed, current, string.Join("; ", parts)));
            }

            return changes.OrderBy(c => c.Kind).ThenBy(c => c.Ssid, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }
}
