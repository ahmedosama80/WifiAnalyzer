using System;
using System.IO;
using System.Linq;
using WifiAnalyzer.Core;
using Xunit;

namespace WifiAnalyzer.Core.Tests
{
    public class ChannelMathTests
    {
        [Theory]
        [InlineData(2412, 1)]
        [InlineData(2437, 6)]
        [InlineData(2484, 14)]
        [InlineData(5180, 36)]
        [InlineData(5825, 165)]
        [InlineData(5955, 1)]
        public void FrequencyToChannel_ReturnsChannel(int frequency, int channel)
        {
            Assert.Equal(channel, ChannelMath.FrequencyToChannel(frequency));
        }
    }

    public class InformationElementParserTests
    {
        [Fact]
        public void NoElements_OpenOrWepDependsOnPrivacyBit()
        {
            Assert.Equal("Open", InformationElementParser.Parse(new byte[0], 2412, 0).Security);
            Assert.Equal("WEP", InformationElementParser.Parse(new byte[0], 2412, 0x10).Security);
        }

        [Fact]
        public void HtOperation_SecondaryAbove_Gives40MHz()
        {
            byte[] data = { 61, 2, 1, 0x05 };

            BssDetails result = InformationElementParser.Parse(data, 2412, 0);

            Assert.Equal(40, result.ChannelWidthMhz);
            Assert.Equal(2422, result.CenterFrequencyMhz);
        }

        [Fact]
        public void VhtOperation_Gives80MHz()
        {
            byte[] data = { 61, 2, 36, 0x05, 192, 3, 1, 42, 0 };

            BssDetails result = InformationElementParser.Parse(data, 5180, 0);

            Assert.Equal(80, result.ChannelWidthMhz);
            Assert.Equal(5210, result.CenterFrequencyMhz);
        }

        [Theory]
        [InlineData((byte)2, "WPA2-PSK")]
        [InlineData((byte)8, "WPA3-SAE")]
        [InlineData((byte)1, "WPA2-Enterprise")]
        [InlineData((byte)18, "OWE (Enhanced Open)")]
        public void Rsn_AkmSuiteSelectsSecurityName(byte akm, string expected)
        {
            byte[] data =
            {
                48, 20,
                1, 0,                      // version
                0x00, 0x0F, 0xAC, 4,       // group cipher
                1, 0, 0x00, 0x0F, 0xAC, 4, // pairwise ciphers
                1, 0, 0x00, 0x0F, 0xAC, akm,
                0, 0                       // capabilities
            };

            Assert.Equal(expected, InformationElementParser.Parse(data, 2412, 0x10).Security);
        }

        [Fact]
        public void TruncatedElement_IsIgnored()
        {
            byte[] data = { 48, 200, 1, 0 };

            Assert.Equal("Open", InformationElementParser.Parse(data, 2412, 0).Security);
        }
    }

    public class CongestionAnalyzerTests
    {
        [Fact]
        public void RankChannels_AvoidsOccupiedChannels()
        {
            WifiNetwork[] networks = { Network(1, 2412), Network(6, 2437) };

            Assert.Equal(11, CongestionAnalyzer.RankChannels(networks, WifiBand.Band24GHz)[0].Channel);
        }

        [Fact]
        public void RecommendFor_MovesCrowdedApToFreeChannel()
        {
            WifiNetwork[] networks = { Network(1, 2412), Network(1, 2412) with { Bssid = "AA" }, Network(6, 2437) };

            ApRecommendation? rec = CongestionAnalyzer.RecommendFor(networks[0], networks);

            Assert.NotNull(rec);
            Assert.True(rec!.IsChange);
            Assert.Equal(11, rec.Channel);
        }

        [Fact]
        public void RecommendFor_KeepsApAlreadyOnBestChannel()
        {
            WifiNetwork[] networks = { Network(1, 2412), Network(6, 2437) };

            Assert.False(CongestionAnalyzer.RecommendFor(networks[0], networks)!.IsChange);
        }

        private static WifiNetwork Network(int channel, int frequency) => new()
        {
            Bssid = "00:00:00:00:00:" + channel.ToString("X2"),
            Channel = channel,
            PrimaryFrequencyMhz = frequency,
            CenterFrequencyMhz = frequency,
            RssiDbm = -50
        };
    }

    public class CsvExporterTests
    {
        [Fact]
        public void Write_EscapesDelimitersAndFormulas()
        {
            var writer = new StringWriter();

            CsvExporter.Write(writer, new[]
            {
                new WifiNetwork { Ssid = "a,\"b\"", RssiDbm = -40 },
                new WifiNetwork { Ssid = "=1+1" }
            });

            string[] lines = writer.ToString().Split("\r\n").ToArray();
            Assert.StartsWith("\"a,\"\"b\"\"\",", lines[1]);
            Assert.Contains(",-40,", lines[1]);
            Assert.StartsWith("'=1+1,", lines[2]);
        }
    }

    public class FeatureTests
    {
        private static WifiNetwork Net(string bssid, int rssi, string ssid = "Home", int channel = 6, bool connected = false,
            string security = "WPA2-PSK") => new()
        {
            Ssid = ssid, Bssid = bssid, Channel = channel, RssiDbm = rssi, IsConnected = connected, Security = security,
            PrimaryFrequencyMhz = 2437, CenterFrequencyMhz = 2437
        };

        [Fact]
        public void Vendor_KnownAndRandomised()
        {
            Assert.Equal("TP-Link", VendorLookup.Lookup("50:C7:BF:11:22:33"));
            Assert.Equal("Private (randomised)", VendorLookup.Lookup("02:11:22:33:44:55"));
            Assert.Equal(string.Empty, VendorLookup.Lookup("00:11:22:33:44:55"));
            Assert.Equal(string.Empty, VendorLookup.Lookup("bad"));
        }

        [Fact]
        public void Security_FlagsOpenAndWepFirstForConnected()
        {
            var list = SecurityAuditor.Audit(new[]
            {
                Net("A", -50, "Cafe", security: "Open"),
                Net("B", -50, "Mine", connected: true, security: "WPA/WPA2-PSK"),
                Net("C", -50, "Good", security: "WPA3-SAE")
            });

            Assert.Equal(2, list.Count);
            Assert.Equal("Mine", list[0].Ssid);
            Assert.Equal(Severity.High, list[1].Severity);
        }

        [Fact]
        public void Diff_ReportsAddedRemovedChanged()
        {
            var before = new[] { Net("A", -50), Net("B", -60, "Gone") };
            var after = new[] { Net("A", -70, channel: 11), Net("C", -40, "New") };

            var changes = SnapshotDiff.Compare(before, after);

            Assert.Contains(changes, c => c.Kind == ChangeKind.Added && c.Bssid == "C");
            Assert.Contains(changes, c => c.Kind == ChangeKind.Removed && c.Bssid == "B");
            Assert.Contains(changes, c => c.Kind == ChangeKind.Changed && c.Details.Contains("channel 6 -> 11"));
        }

        [Fact]
        public void Snapshot_RoundTrips()
        {
            string path = System.IO.Path.GetTempFileName();
            try
            {
                SnapshotStore.Save(path, new[] { Net("A", -55) }, new DateTime(2026, 1, 2));
                ScanSnapshot loaded = SnapshotStore.Load(path);
                Assert.Equal("A", loaded.Networks[0].Bssid);
                Assert.Equal(-55, loaded.Networks[0].RssiDbm);

                System.IO.File.WriteAllText(path, "not json");
                Assert.Throws<System.IO.InvalidDataException>(() => SnapshotStore.Load(path));
            }
            finally { System.IO.File.Delete(path); }
        }

        [Fact]
        public void Tracker_DetectsRoamAndDisconnect()
        {
            var tracker = new ConnectionTracker();
            var t = new DateTime(2026, 1, 1);
            Assert.Single(tracker.Observe(new[] { Net("A", -50, connected: true) }, t));
            var roam = tracker.Observe(new[] { Net("B", -52, connected: true) }, t);
            Assert.Equal("Roamed", Assert.Single(roam).Kind);
            Assert.Equal("Signal drop", Assert.Single(tracker.Observe(new[] { Net("B", -68, connected: true) }, t)).Kind);
            Assert.Equal("Disconnected", Assert.Single(tracker.Observe(new[] { Net("B", -68) }, t)).Kind);
        }

        [Fact]
        public void History_KeepsBoundedSeries()
        {
            var history = new SignalHistory();
            var start = new DateTime(2026, 1, 1);
            for (int i = 0; i < SignalHistory.MaxPoints + 50; i++)
                history.Add(start.AddSeconds(i), new[] { Net("A", -50) });

            Assert.Equal(SignalHistory.MaxPoints, history.Get("A|Home").Count);
            Assert.Empty(history.Get("missing"));
        }

        [Fact]
        public void Heatmap_InterpolatesAndLeavesFarAreasEmpty()
        {
            var points = new[] { new HeatPoint(0.2, 0.5, -40), new HeatPoint(0.4, 0.5, -60) };

            Assert.Equal(-40, HeatmapMath.Interpolate(points, 0.2, 0.5, 1.5));
            double mid = HeatmapMath.Interpolate(points, 0.3, 0.5, 1.5)!.Value;
            Assert.InRange(mid, -60, -40);
            Assert.Null(HeatmapMath.Interpolate(points, 0.95, 0.95, 1.5));
        }
    }
}
