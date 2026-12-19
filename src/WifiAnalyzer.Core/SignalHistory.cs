using System;
using System.Collections.Generic;

namespace WifiAnalyzer.Core
{
    public readonly record struct SignalPoint(DateTime Time, int RssiDbm);

    /// <summary>Recent signal readings per network, bounded in size.</summary>
    public sealed class SignalHistory
    {
        public const int MaxPoints = 720;
        private static readonly TimeSpan KeepMissing = TimeSpan.FromMinutes(10);

        private readonly Dictionary<string, List<SignalPoint>> _series = new();

        public int Version { get; private set; }

        public void Add(DateTime time, IEnumerable<WifiNetwork> networks)
        {
            foreach (WifiNetwork n in networks)
            {
                if (!_series.TryGetValue(n.Key, out List<SignalPoint>? list))
                    _series[n.Key] = list = new List<SignalPoint>();
                list.Add(new SignalPoint(time, n.RssiDbm));
                if (list.Count > MaxPoints) list.RemoveRange(0, list.Count - MaxPoints);
            }

            var stale = new List<string>();
            foreach (var pair in _series)
                if (time - pair.Value[^1].Time > KeepMissing) stale.Add(pair.Key);
            foreach (string key in stale) _series.Remove(key);

            Version++;
        }

        public IReadOnlyList<SignalPoint> Get(string key) =>
            _series.TryGetValue(key, out List<SignalPoint>? list) ? list : Array.Empty<SignalPoint>();

        public void Clear()
        {
            _series.Clear();
            Version++;
        }
    }
}
