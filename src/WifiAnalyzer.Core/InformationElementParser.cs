using System;
using System.Collections.Generic;

namespace WifiAnalyzer.Core
{
    /// <summary>Facts decoded from the information elements of a beacon or probe response.</summary>
    public sealed record BssDetails
    {
        public int PrimaryChannel { get; init; }
        public int CenterFrequencyMhz { get; init; }
        public int ChannelWidthMhz { get; init; } = 20;
        public int? SecondCenterFrequencyMhz { get; init; }
        public string Security { get; init; } = "Open";
        public int? StationCount { get; init; }
        public int? ChannelUtilizationPercent { get; init; }
    }

    /// <summary>
    /// Decodes the 802.11 information elements needed for channel width and security.
    /// The data is received over the air, so every read is bounds checked.
    /// 320 MHz (Wi-Fi 7) operation is not decoded.
    /// </summary>
    public static class InformationElementParser
    {
        private const byte IdBssLoad = 11;
        private const byte IdRsn = 48;
        private const byte IdHtOperation = 61;
        private const byte IdVhtOperation = 192;
        private const byte IdVendor = 221;
        private const byte IdExtension = 255;
        private const byte ExtIdHeOperation = 36;
        private const ushort CapabilityPrivacy = 0x0010;

        private static readonly byte[] RsnOui = { 0x00, 0x0F, 0xAC };
        private static readonly byte[] WpaOui = { 0x00, 0x50, 0xF2 };

        public static BssDetails Parse(byte[] data, int primaryFrequencyMhz, ushort capability)
        {
            ArgumentNullException.ThrowIfNull(data);

            byte[]? rsn = null, wpa = null, ht = null, vht = null, he = null, load = null;

            // Each element is: id (1 byte), length (1 byte), payload (length bytes).
            int offset = 0;
            while (offset + 2 <= data.Length)
            {
                byte id = data[offset];
                int length = data[offset + 1];
                if (offset + 2 + length > data.Length) break; // truncated element

                byte[] body = data.AsSpan(offset + 2, length).ToArray();
                switch (id)
                {
                    case IdRsn: rsn = body; break;
                    case IdHtOperation: ht = body; break;
                    case IdVhtOperation: vht = body; break;
                    case IdBssLoad: load = body; break;
                    case IdVendor when IsWpaElement(body): wpa = body; break;
                    case IdExtension when body.Length > 0 && body[0] == ExtIdHeOperation: he = body; break;
                }

                offset += 2 + length;
            }

            WifiBand band = ChannelMath.GetBand(primaryFrequencyMhz);
            var result = new BssDetails
            {
                PrimaryChannel = ChannelMath.FrequencyToChannel(primaryFrequencyMhz),
                CenterFrequencyMhz = primaryFrequencyMhz,
                Security = DescribeSecurity(rsn, wpa, (capability & CapabilityPrivacy) != 0)
            };

            result = ApplyHt(result, ht, primaryFrequencyMhz);
            if (band == WifiBand.Band5GHz) result = ApplyVht(result, vht);
            if (band == WifiBand.Band6GHz) result = ApplyHe6GHz(result, he);

            if (load is { Length: >= 3 })
            {
                result = result with
                {
                    StationCount = load[0] | (load[1] << 8),
                    ChannelUtilizationPercent = (int)Math.Round(load[2] * 100.0 / 255.0)
                };
            }

            return result;
        }

        private static BssDetails ApplyHt(BssDetails result, byte[]? ht, int primaryMhz)
        {
            if (ht is not { Length: >= 2 }) return result;

            int secondaryOffset = ht[1] & 0x03;       // 1 = above, 3 = below
            bool anyWidthAllowed = (ht[1] & 0x04) != 0;
            if (!anyWidthAllowed || (secondaryOffset != 1 && secondaryOffset != 3)) return result;

            return result with
            {
                ChannelWidthMhz = 40,
                CenterFrequencyMhz = primaryMhz + (secondaryOffset == 1 ? 10 : -10)
            };
        }

        private static BssDetails ApplyVht(BssDetails result, byte[]? vht)
        {
            if (vht is not { Length: >= 3 }) return result;

            int widthCode = vht[0];
            int segment0 = vht[1];
            int segment1 = vht[2];
            if (widthCode == 0 || segment0 == 0) return result; // 20/40 MHz: HT element decides

            int center0 = ChannelMath.ChannelToFrequency(segment0, WifiBand.Band5GHz);
            int center1 = ChannelMath.ChannelToFrequency(segment1, WifiBand.Band5GHz);

            switch (widthCode)
            {
                case 1 when segment1 == 0:
                    return result with { ChannelWidthMhz = 80, CenterFrequencyMhz = center0 };
                case 1 when Math.Abs(segment1 - segment0) == 8:
                    return result with { ChannelWidthMhz = 160, CenterFrequencyMhz = center1 };
                case 1 when Math.Abs(segment1 - segment0) > 16:
                case 3:
                    return result with
                    {
                        ChannelWidthMhz = 160,
                        CenterFrequencyMhz = center0,
                        SecondCenterFrequencyMhz = center1
                    };
                case 1:
                    return result with { ChannelWidthMhz = 80, CenterFrequencyMhz = center0 };
                case 2:
                    return result with { ChannelWidthMhz = 160, CenterFrequencyMhz = center0 };
                default:
                    return result;
            }
        }

        private static BssDetails ApplyHe6GHz(BssDetails result, byte[]? he)
        {
            // ext id (1), HE operation parameters (3), BSS colour (1), basic MCS set (2)
            if (he is not { Length: >= 7 }) return result;

            int parameters = he[1] | (he[2] << 8) | (he[3] << 16);
            int position = 7;
            if ((parameters & (1 << 14)) != 0) position += 3; // VHT operation information
            if ((parameters & (1 << 15)) != 0) position += 1; // co-hosted BSS indicator
            if ((parameters & (1 << 17)) == 0 || position + 4 > he.Length) return result;

            int widthCode = he[position + 1] & 0x03;
            int segment0 = he[position + 2];
            int segment1 = he[position + 3];
            int width = 20 << widthCode;
            int segment = segment0;

            if (widthCode == 3 && segment1 != 0)
            {
                if (Math.Abs(segment1 - segment0) == 8)
                {
                    segment = segment1;
                }
                else
                {
                    return result with
                    {
                        ChannelWidthMhz = 160,
                        CenterFrequencyMhz = ChannelMath.ChannelToFrequency(segment0, WifiBand.Band6GHz),
                        SecondCenterFrequencyMhz = ChannelMath.ChannelToFrequency(segment1, WifiBand.Band6GHz)
                    };
                }
            }

            if (segment == 0) return result;
            return result with
            {
                ChannelWidthMhz = width,
                CenterFrequencyMhz = ChannelMath.ChannelToFrequency(segment, WifiBand.Band6GHz)
            };
        }

        private static bool IsWpaElement(byte[] body) =>
            body.Length >= 4 && Matches(body, 0, WpaOui) && body[3] == 1;

        private static bool Matches(byte[] data, int offset, byte[] oui) =>
            offset + 3 <= data.Length &&
            data[offset] == oui[0] && data[offset + 1] == oui[1] && data[offset + 2] == oui[2];

        private static string DescribeSecurity(byte[]? rsn, byte[]? wpa, bool privacy)
        {
            if (rsn != null)
            {
                // RSN layout starts with a 2 byte version.
                var (suites, capabilities) = ReadAkmSuites(rsn, 0, RsnOui);
                bool sae = suites.Overlaps(new[] { 8, 9, 24, 25 });
                bool psk = suites.Overlaps(new[] { 2, 4, 6 });
                bool suiteB = suites.Overlaps(new[] { 11, 12, 13 });
                bool enterprise = suites.Overlaps(new[] { 1, 3, 5 });
                bool managementFrameProtectionRequired = (capabilities & 0x0040) != 0;
                bool hasWpa = wpa != null;

                if (sae && psk) return "WPA2/WPA3-Personal";
                if (sae) return "WPA3-SAE";
                if (suites.Contains(18)) return "OWE (Enhanced Open)";
                if (suiteB) return "WPA3-Enterprise";
                if (enterprise)
                {
                    if (suites.Contains(5) && !suites.Contains(1) && managementFrameProtectionRequired)
                        return "WPA3-Enterprise";
                    return hasWpa ? "WPA/WPA2-Enterprise" : "WPA2-Enterprise";
                }
                if (psk) return hasWpa ? "WPA/WPA2-PSK" : "WPA2-PSK";
                return "RSN (other)";
            }

            if (wpa != null)
            {
                // WPA vendor element: OUI (3) + type (1), then the same layout as RSN.
                var (suites, _) = ReadAkmSuites(wpa, 4, WpaOui);
                if (suites.Contains(2)) return "WPA-PSK";
                if (suites.Contains(1)) return "WPA-Enterprise";
                return "WPA";
            }

            return privacy ? "WEP" : "Open";
        }

        private static (HashSet<int> Suites, int Capabilities) ReadAkmSuites(byte[] body, int start, byte[] oui)
        {
            var suites = new HashSet<int>();
            int position = start + 2 + 4; // version + group cipher suite
            if (position + 2 > body.Length) return (suites, 0);

            int pairwiseCount = body[position] | (body[position + 1] << 8);
            position += 2 + (pairwiseCount * 4);
            if (position + 2 > body.Length) return (suites, 0);

            int akmCount = body[position] | (body[position + 1] << 8);
            position += 2;
            for (int i = 0; i < akmCount && position + 4 <= body.Length; i++, position += 4)
            {
                if (Matches(body, position, oui)) suites.Add(body[position + 3]);
            }

            int capabilities = position + 2 <= body.Length ? body[position] | (body[position + 1] << 8) : 0;
            return (suites, capabilities);
        }
    }
}
