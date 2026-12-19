# Changelog

## 1.0.0 (2026-12-19)

First release.

### New

- **Spectrum tab:** separate 2.4 GHz and 5 GHz graphs of overlapping channel shapes. The X axis shows frequency (MHz) and channel number. The Band filter shows or hides each graph, and the 5 GHz graph is hidden when the adapter has no 5 GHz.
- **Info box:** connected AP, frequency, Wi-Fi card, driver, Windows connection and profile, and 5 GHz support.
- **Networks tab:** every column sorts; vendor from the BSSID, channel width, security, standard, station count and utilisation, and a **recommended channel** for each access point.
- **History tab:** smooth signal-over-time curves.
- **Security tab:** flags open, WEP, old WPA and mixed WPA/WPA2 networks.
- **Changes tab:** save a snapshot and compare it with a later scan.
- **Connection log tab:** connects, disconnects, roams, channel changes and weak signal, also saved to `connection.log`.
- **Heatmap tab:** measure signal on a floor plan and see an interpolated coverage map.
- **Tray icon and mini meter** showing the live signal.
- CSV export, demo mode (`--demo`), adapter selection, automatic refresh, and an app logo.
