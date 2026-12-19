using System;
using System.Collections.Generic;
using System.Linq;

namespace WifiAnalyzer.Core
{
    public sealed record ConnectionEvent(DateTime Time, string Kind, string Message);

    /// <summary>Watches successive scans and reports changes of the connected access point.</summary>
    public sealed class ConnectionTracker
    {
        public const int WeakSignalDbm = -75;
        public const int BigDropDb = 15;

        private WifiNetwork? _last;
        private bool _started;

        public IReadOnlyList<ConnectionEvent> Observe(IEnumerable<WifiNetwork> networks, DateTime now)
        {
            WifiNetwork? current = networks.FirstOrDefault(n => n.IsConnected);
            WifiNetwork? previous = _last;
            bool first = !_started;
            _started = true;
            _last = current;

            var events = new List<ConnectionEvent>();
            void Add(string kind, string message) => events.Add(new ConnectionEvent(now, kind, message));

            if (previous == null && current == null) return events;
            if (previous == null) { Add("Connected", $"Connected to {Describe(current!)}"); return events; }
            if (current == null) { Add("Disconnected", $"Disconnected from {Describe(previous)}"); return events; }
            if (first) return events;

            if (previous.Ssid != current.Ssid)
            {
                Add("Switched", $"Switched network: {Describe(previous)} -> {Describe(current)}");
            }
            else if (previous.Bssid != current.Bssid)
            {
                Add("Roamed", $"Roamed from {previous.Bssid} (ch {previous.Channel}, {previous.RssiDbm} dBm) " +
                              $"to {current.Bssid} (ch {current.Channel}, {current.RssiDbm} dBm)");
            }
            else
            {
                if (previous.Channel != current.Channel)
                    Add("Channel", $"Access point changed channel {previous.Channel} -> {current.Channel}");

                int delta = current.RssiDbm - previous.RssiDbm;
                if (previous.RssiDbm > WeakSignalDbm && current.RssiDbm <= WeakSignalDbm)
                    Add("Weak signal", $"Signal fell to {current.RssiDbm} dBm");
                else if (previous.RssiDbm <= WeakSignalDbm && current.RssiDbm > WeakSignalDbm)
                    Add("Recovered", $"Signal recovered to {current.RssiDbm} dBm");
                else if (delta <= -BigDropDb)
                    Add("Signal drop", $"Signal dropped {-delta} dB ({previous.RssiDbm} -> {current.RssiDbm} dBm)");
            }

            return events;
        }

        private static string Describe(WifiNetwork n) =>
            $"{n.DisplayName} [{n.Bssid}] ch {n.Channel}, {n.RssiDbm} dBm";
    }
}
