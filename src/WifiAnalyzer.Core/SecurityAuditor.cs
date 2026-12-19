using System;
using System.Collections.Generic;
using System.Linq;

namespace WifiAnalyzer.Core
{
    public enum Severity { Info, Low, Medium, High }

    public sealed record SecurityFinding(WifiNetwork Network, Severity Severity, string Issue, string Advice)
    {
        public string Ssid => Network.DisplayName;
        public string Bssid => Network.Bssid;
    }

    /// <summary>Flags weak or missing Wi-Fi encryption using the security text decoded by the parser.</summary>
    public static class SecurityAuditor
    {
        public static IReadOnlyList<SecurityFinding> Audit(IEnumerable<WifiNetwork> networks)
        {
            ArgumentNullException.ThrowIfNull(networks);
            var findings = new List<SecurityFinding>();

            foreach (WifiNetwork n in networks)
            {
                switch (n.Security)
                {
                    case "Open":
                        findings.Add(new(n, Severity.High, "No encryption",
                            "Anyone nearby can read the traffic. If this is your network, enable WPA2 or WPA3; on a public network use a VPN."));
                        break;
                    case "WEP":
                        findings.Add(new(n, Severity.High, "WEP is broken",
                            "WEP can be cracked in minutes. Switch the access point to WPA2-AES or WPA3."));
                        break;
                    case "WPA-PSK":
                    case "WPA-Enterprise":
                    case "WPA":
                        findings.Add(new(n, Severity.High, "Old WPA (TKIP)",
                            "WPA version 1 is obsolete. Use WPA2-AES or WPA3."));
                        break;
                    case "WPA/WPA2-PSK":
                    case "WPA/WPA2-Enterprise":
                        findings.Add(new(n, Severity.Medium, "Mixed WPA/WPA2 mode",
                            "Legacy WPA clients are still accepted. Set the access point to WPA2-only or WPA2/WPA3."));
                        break;
                    case "RSN (other)":
                        findings.Add(new(n, Severity.Low, "Unrecognised security mode",
                            "The app could not classify the key management type."));
                        break;
                }

                if (string.IsNullOrEmpty(n.Ssid))
                {
                    findings.Add(new(n, Severity.Low, "Hidden SSID",
                        "Hiding the name does not add security and can make devices probe for it. Rely on strong encryption instead."));
                }
            }

            return findings
                .OrderByDescending(f => f.Network.IsConnected)
                .ThenByDescending(f => f.Severity)
                .ThenBy(f => f.Ssid, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static string Summarize(IReadOnlyCollection<SecurityFinding> findings)
        {
            if (findings.Count == 0) return "No weak security found in the networks seen.";
            int high = findings.Count(f => f.Severity == Severity.High);
            int medium = findings.Count(f => f.Severity == Severity.Medium);
            int low = findings.Count(f => f.Severity == Severity.Low);
            return $"{high} high, {medium} medium, {low} low. Connected network findings are listed first.";
        }
    }
}
