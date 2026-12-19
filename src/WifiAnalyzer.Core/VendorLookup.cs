using System;
using System.Collections.Generic;
using System.IO;

namespace WifiAnalyzer.Core
{
    /// <summary>
    /// Maps the first three bytes of a MAC address (OUI) to a manufacturer name.
    /// The built-in list is small; <see cref="LoadFile"/> adds more from a "AABBCC,Vendor" text file.
    /// </summary>
    public static class VendorLookup
    {
        private static readonly Dictionary<string, string> Vendors = new(StringComparer.OrdinalIgnoreCase)
        {
            ["000393"] = "Apple", ["0017F2"] = "Apple", ["3C0754"] = "Apple",
            ["50C7BF"] = "TP-Link", ["F4F26D"] = "TP-Link", ["14CC20"] = "TP-Link", ["98DAC4"] = "TP-Link",
            ["00146C"] = "Netgear", ["A00460"] = "Netgear", ["9C3DCF"] = "Netgear",
            ["24A43C"] = "Ubiquiti", ["44D9E7"] = "Ubiquiti", ["788A20"] = "Ubiquiti",
            ["FCECDA"] = "Ubiquiti", ["802AA8"] = "Ubiquiti", ["0418D6"] = "Ubiquiti",
            ["04D4C4"] = "ASUS", ["2C56DC"] = "ASUS", ["AC220B"] = "ASUS",
            ["00055D"] = "D-Link", ["1C7EE5"] = "D-Link", ["28107B"] = "D-Link",
            ["0014BF"] = "Linksys", ["0018F8"] = "Linksys",
            ["00000C"] = "Cisco", ["00180A"] = "Cisco Meraki",
            ["000B86"] = "Aruba", ["24DEC6"] = "Aruba",
            ["001B21"] = "Intel", ["0050F2"] = "Microsoft",
            ["B827EB"] = "Raspberry Pi", ["DCA632"] = "Raspberry Pi",
            ["F4F5D8"] = "Google"
        };

        /// <summary>Returns the vendor, "Private (randomised)" for locally administered MACs, or empty if unknown.</summary>
        public static string Lookup(string mac)
        {
            string hex = Normalize(mac);
            if (hex.Length < 6) return string.Empty;

            if (Vendors.TryGetValue(hex[..6], out string? vendor)) return vendor;

            // Bit 1 of the first byte marks an address assigned locally (guest/mesh/virtual SSIDs, phones).
            return (Convert.ToInt32(hex[..2], 16) & 0x02) != 0 ? "Private (randomised)" : string.Empty;
        }

        /// <summary>Adds entries from lines like "AABBCC,Vendor name". Bad lines are skipped. Returns the count added.</summary>
        public static int LoadFile(string path)
        {
            int added = 0;
            foreach (string line in File.ReadLines(path))
            {
                int comma = line.IndexOf(',');
                if (comma != 6) continue;
                string oui = Normalize(line[..6]);
                string name = line[(comma + 1)..].Trim();
                if (oui.Length != 6 || name.Length == 0) continue;
                Vendors[oui] = name;
                added++;
            }

            return added;
        }

        private static string Normalize(string mac)
        {
            var chars = new List<char>(12);
            foreach (char c in mac) if (Uri.IsHexDigit(c)) chars.Add(char.ToUpperInvariant(c));
            return new string(chars.ToArray());
        }
    }
}
