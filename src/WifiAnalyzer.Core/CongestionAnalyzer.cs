using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WifiAnalyzer.Core
{
    /// <summary>How crowded one candidate channel is. A lower score is better.</summary>
    public sealed record ChannelScore(int Channel, int FrequencyMhz, double Score, int OverlappingNetworks, bool IsDfs);

    /// <summary>Suggested channel for one access point. <see cref="Channel"/> is the primary channel.</summary>
    public sealed record ApRecommendation(int Channel, int CenterFrequencyMhz, bool IsChange, bool IsDfs, string Text);

    /// <summary>
    /// A simple, explainable heuristic: every neighbouring network adds
    /// (fraction of the 20 MHz candidate it covers) x (signal weight).
    /// It does not measure airtime or non Wi-Fi interference.
    /// </summary>
    public static class CongestionAnalyzer
    {
        private static readonly int[] Candidates24 = { 1, 6, 11 };

        private static readonly int[] Candidates5 =
        {
            36, 40, 44, 48, 52, 56, 60, 64, 100, 104, 108, 112, 116, 120,
            124, 128, 132, 136, 140, 144, 149, 153, 157, 161, 165
        };

        /// <summary>Candidate channels ordered from least to most congested.</summary>
        public static IReadOnlyList<ChannelScore> RankChannels(IEnumerable<WifiNetwork> networks, WifiBand band)
        {
            ArgumentNullException.ThrowIfNull(networks);

            int[] candidates = band switch
            {
                WifiBand.Band24GHz => Candidates24,
                WifiBand.Band5GHz => Candidates5,
                _ => Array.Empty<int>()
            };

            // The user's own connected network is not counted as interference.
            List<WifiNetwork> neighbours = networks.Where(n => n.Band == band && !n.IsConnected).ToList();

            return candidates
                .Select(channel => Score(channel, band, neighbours))
                .OrderBy(s => s.Score)
                .ThenBy(s => s.IsDfs)
                .ThenBy(s => s.Channel)
                .ToList();
        }

        private static readonly int[][] Blocks5_40 =
        {
            new[] { 36, 40 }, new[] { 44, 48 }, new[] { 52, 56 }, new[] { 60, 64 }, new[] { 100, 104 },
            new[] { 108, 112 }, new[] { 116, 120 }, new[] { 124, 128 }, new[] { 132, 136 },
            new[] { 140, 144 }, new[] { 149, 153 }, new[] { 157, 161 }
        };

        private static readonly int[][] Blocks5_80 =
        {
            new[] { 36, 48 }, new[] { 52, 64 }, new[] { 100, 112 }, new[] { 116, 128 },
            new[] { 132, 144 }, new[] { 149, 161 }
        };

        private static readonly int[][] Blocks5_160 = { new[] { 36, 64 }, new[] { 100, 128 } };

        /// <summary>
        /// Best channel for one access point, keeping its width. Every other network counts as interference.
        /// Only 2.4 and 5 GHz are supported; other bands return null.
        /// </summary>
        public static ApRecommendation? RecommendFor(WifiNetwork ap, IEnumerable<WifiNetwork> all)
        {
            ArgumentNullException.ThrowIfNull(ap);
            ArgumentNullException.ThrowIfNull(all);
            if (ap.Band is not (WifiBand.Band24GHz or WifiBand.Band5GHz)) return null;

            List<WifiNetwork> others = all.Where(n => n.Key != ap.Key && n.Band == ap.Band).ToList();
            int width = Math.Max(20, ap.ChannelWidthMhz);

            // (primary channel, centre frequency) of every candidate block
            var blocks = new List<(int Primary, int Center)>();
            if (ap.Band == WifiBand.Band24GHz)
            {
                foreach (int c in Candidates24) blocks.Add((c, ChannelMath.ChannelToFrequency(c, ap.Band)));
            }
            else
            {
                int[][] source = width switch { >= 160 => Blocks5_160, >= 80 => Blocks5_80, >= 40 => Blocks5_40, _ => null! };
                if (source == null)
                {
                    foreach (int c in Candidates5) blocks.Add((c, ChannelMath.ChannelToFrequency(c, ap.Band)));
                }
                else
                {
                    foreach (int[] b in source)
                        blocks.Add((b[0], (ChannelMath.ChannelToFrequency(b[0], ap.Band) +
                                           ChannelMath.ChannelToFrequency(b[1], ap.Band)) / 2));
                }
            }

            double Cost(int center)
            {
                double total = 0;
                foreach (WifiNetwork n in others)
                {
                    double overlap = OverlapMhz(n, center - (width / 2.0), center + (width / 2.0));
                    if (overlap > 0) total += (overlap / width) * Math.Clamp(n.RssiDbm + 100, 1, 70);
                }
                return total;
            }

            double current = Cost(ap.CenterFrequencyMhz);
            var best = blocks.Select(b => (b.Primary, b.Center, Cost: Cost(b.Center)))
                .OrderBy(b => b.Cost)
                .ThenBy(b => ap.Band == WifiBand.Band5GHz && ChannelMath.IsDfsChannel(b.Primary))
                .ThenBy(b => Math.Abs(b.Center - ap.CenterFrequencyMhz))
                .First();

            // Only suggest a move when it clearly helps (at least 20 % less interference and a real gain).
            bool change = best.Center != ap.CenterFrequencyMhz && best.Cost < current * 0.8 && current - best.Cost >= 5;
            bool dfs = ap.Band == WifiBand.Band5GHz && ChannelMath.IsDfsChannel(best.Primary);
            string text = change
                ? $"Ch {best.Primary} ({best.Center} MHz){(dfs ? ", DFS" : string.Empty)}"
                : "Keep";
            return new ApRecommendation(change ? best.Primary : ap.Channel, change ? best.Center : ap.CenterFrequencyMhz, change, dfs, text);
        }

        /// <summary>Overlap in MHz between a network and a frequency range.</summary>
        public static double OverlapMhz(WifiNetwork network, double low, double high) =>
            network.Segments().Sum(s => Math.Max(0, Math.Min(high, s.High) - Math.Max(low, s.Low)));

        public static string DescribeSignal(int rssiDbm)
        {
            if (rssiDbm >= -50) return "excellent";
            if (rssiDbm >= -60) return "good";
            if (rssiDbm >= -70) return "fair";
            return "weak";
        }

        /// <summary>Short plain text advice for the current scan.</summary>
        public static string BuildSummary(IReadOnlyCollection<WifiNetwork> networks)
        {
            ArgumentNullException.ThrowIfNull(networks);
            if (networks.Count == 0) return "No networks detected yet.";

            var text = new StringBuilder();
            foreach (WifiNetwork own in networks.Where(n => n.IsConnected))
            {
                int sharing = networks.Count(n =>
                    n.Key != own.Key &&
                    own.Segments().Any(s => OverlapMhz(n, s.Low, s.High) > 0));
                text.AppendLine(
                    $"Connected: {own.DisplayName}, channel {own.Channel}, {own.RssiDbm} dBm " +
                    $"({DescribeSignal(own.RssiDbm)}). {sharing} other network(s) overlap it.");
            }

            AppendBand(text, networks, WifiBand.Band24GHz, "2.4 GHz (of 1/6/11)");
            AppendBand(text, networks, WifiBand.Band5GHz, "5 GHz");
            return text.ToString().TrimEnd();
        }

        private static void AppendBand(StringBuilder text, IReadOnlyCollection<WifiNetwork> networks, WifiBand band, string label)
        {
            ChannelScore best = RankChannels(networks, band)[0];
            string dfs = best.IsDfs ? ", DFS channel" : string.Empty;
            text.AppendLine(
                $"{label}: least congested 20 MHz channel is {best.Channel} " +
                $"({best.OverlappingNetworks} overlapping neighbour(s){dfs}).");
        }

        private static ChannelScore Score(int channel, WifiBand band, IEnumerable<WifiNetwork> neighbours)
        {
            int frequency = ChannelMath.ChannelToFrequency(channel, band);
            double score = 0;
            int count = 0;

            foreach (WifiNetwork network in neighbours)
            {
                double overlap = OverlapMhz(network, frequency - 10, frequency + 10);
                if (overlap <= 0) continue;

                count++;
                double weight = Math.Clamp(network.RssiDbm + 100, 1, 70);
                score += (overlap / 20.0) * weight;
            }

            bool isDfs = band == WifiBand.Band5GHz && ChannelMath.IsDfsChannel(channel);
            return new ChannelScore(channel, frequency, score, count, isDfs);
        }
    }
}
