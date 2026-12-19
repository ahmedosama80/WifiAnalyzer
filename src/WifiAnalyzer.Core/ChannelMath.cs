namespace WifiAnalyzer.Core
{
    /// <summary>Conversions between 802.11 channel numbers and frequencies.</summary>
    public static class ChannelMath
    {
        public static WifiBand GetBand(int frequencyMhz)
        {
            if (frequencyMhz >= 2400 && frequencyMhz < 2500) return WifiBand.Band24GHz;
            if (frequencyMhz >= 4900 && frequencyMhz < 5925) return WifiBand.Band5GHz;
            if (frequencyMhz >= 5925 && frequencyMhz <= 7125) return WifiBand.Band6GHz;
            return WifiBand.Unknown;
        }

        /// <summary>Returns the channel number for a 20 MHz centre frequency, or 0 if unknown.</summary>
        public static int FrequencyToChannel(int frequencyMhz)
        {
            switch (GetBand(frequencyMhz))
            {
                case WifiBand.Band24GHz:
                    return frequencyMhz == 2484 ? 14 : (frequencyMhz - 2407) / 5;
                case WifiBand.Band5GHz:
                    return (frequencyMhz - 5000) / 5;
                case WifiBand.Band6GHz:
                    return frequencyMhz == 5935 ? 2 : (frequencyMhz - 5950) / 5;
                default:
                    return 0;
            }
        }

        /// <summary>Returns the centre frequency for a channel number, or 0 if unknown.</summary>
        public static int ChannelToFrequency(int channel, WifiBand band)
        {
            if (channel <= 0) return 0;
            switch (band)
            {
                case WifiBand.Band24GHz:
                    return channel == 14 ? 2484 : 2407 + (channel * 5);
                case WifiBand.Band5GHz:
                    return 5000 + (channel * 5);
                case WifiBand.Band6GHz:
                    return channel == 2 ? 5935 : 5950 + (channel * 5);
                default:
                    return 0;
            }
        }

        /// <summary>5 GHz channels that are commonly subject to radar detection (DFS).</summary>
        public static bool IsDfsChannel(int channel) => channel >= 52 && channel <= 144;
    }
}
