<p align="center"><img src="src/WifiAnalyzer.Desktop/Assets/logo.png" width="96" alt="Wi-Fi Analyzer logo"></p>

# Wi-Fi Analyzer

<p align="center">
<img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows">
<img src="https://img.shields.io/badge/.NET-7-512BD4" alt=".NET 7">
<img src="https://img.shields.io/badge/version-1.0.0-blue" alt="Version">
<img src="https://img.shields.io/badge/dependencies-none-2EA44F" alt="No dependencies">
<a href="LICENSE"><img src="https://img.shields.io/badge/license-PolyForm%20Noncommercial-orange" alt="License"></a>
</p>

A small Wi-Fi channel analyzer for Windows 10 and 11, written in C# / WPF on .NET 7 using MVVM.

> **Status:** `dotnet build` succeeds (0 errors) and all 25 `dotnet test` tests pass (checked with SDK 10.0.404
> targeting net7.0). Live scanning against a real adapter still needs the first-run checklist below.

> **.NET 7 is out of support** since 14 May 2024 and receives no security fixes
> ([Microsoft announcement](https://devblogs.microsoft.com/dotnet/dotnet-7-end-of-support/)).
> It is used because it was requested. To move to a supported release, change
> `net7.0` / `net7.0-windows` in the three `.csproj` files and the two paths in
> `.vscode/launch.json` (see the [support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)).

![Spectrum tab](docs/screenshots/spectrum.png)

*Screenshots use the built-in demo mode (`--demo`): all networks shown are simulated.*

| Networks | History | Security |
|---|---|---|
| ![Networks](docs/screenshots/networks.png) | ![History](docs/screenshots/history.png) | ![Security](docs/screenshots/security.png) |

## Setup

1. Windows 10 or 11 with a Wi-Fi adapter (not needed for demo mode).
2. Install the .NET 7 SDK. A newer SDK can also build `net7.0` targets (expect an
   end-of-support warning, NETSDK1138), but running the app and tests then still needs the
   .NET 7 Desktop Runtime.
3. Install Visual Studio Code and the C# extension (`ms-dotnettools.csharp`).
4. The first restore needs access to nuget.org (test packages and any missing targeting packs).

## Build, test, run

```powershell
dotnet build WifiAnalyzer.sln
dotnet test  tests/WifiAnalyzer.Core.Tests
dotnet run --project src/WifiAnalyzer.Desktop             # live data
dotnet run --project src/WifiAnalyzer.Desktop -- --demo   # simulated data
```

In VS Code: open this folder, then `Ctrl+Shift+B` builds and `F5` runs
(choose *Wi-Fi Analyzer* or *Wi-Fi Analyzer (demo data)*).

## Publish

```powershell
.\publish.ps1                  # small single-file build, requires the .NET 7 Desktop Runtime
.\publish.ps1 -SelfContained   # includes the runtime, much larger
```

## Location permission (important on Windows 11 24H2 and later)

Windows can return *access denied* from the Wi-Fi APIs when precise location consent is missing
([Microsoft documentation](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes)).
Enable **Settings > Privacy & security > Location**, including
**Let desktop apps access your location**. The app shows a button that opens this page.
Running as administrator is not requested by the app.

## Features

**Info box (top of the window)**
- Connected AP (SSID and BSSID), frequency/channel/width, Wi-Fi card, driver (provider, version, date),
  Windows connection name and profile, and 5 GHz support.
- If the adapter cannot do 5 GHz (and no 5 GHz network is visible) the box says so in red and the 5 GHz graph is hidden.
- The window opens maximised; the app has its own icon (`src/WifiAnalyzer.Desktop/Assets`).

**Spectrum tab**
- Separate 2.4 GHz and 5 GHz graphs of overlapping channel shapes.
- Width of a shape is the occupied bandwidth, its top is the RSSI, the dashed line is the centre frequency.
- Axes: signal strength (dBm) on Y; the X axis shows frequency (MHz) and, on a second row, the channel number.
- The *Band* filter also shows or hides the 2.4 GHz and 5 GHz graphs.
- Legend per network; click a shape, legend entry or table row to highlight it everywhere.
- Wheel zooms frequency, `Ctrl`+wheel zooms signal, drag pans, double-click resets.
  After clicking a graph: `+`/`-` zoom, arrows pan, `Home` resets.
- Hover shows every network covering that frequency.

**Networks tab**
- SSID, BSSID, channel, band, centre and primary frequency, width, RSSI, security, standard,
  client MAC, connected flag, station count and channel utilisation.
- Every column sorts. The sort order is kept across refreshes.

**Filtering and export**
- Band (all, 2.4, 5, 6 GHz), minimum RSSI, SSID/BSSID search.
- CSV export of the filtered rows in the current sort order, UTF-8 with BOM.
  Text that a spreadsheet could treat as a formula is prefixed with an apostrophe.

**Scanning**
- Cached results first, then a real scan; automatic refresh every 5, 10, 30 or 60 seconds.
- Waits for the Windows scan-complete notification with a timeout
  ([WlanScan](https://learn.microsoft.com/windows/desktop/api/wlanapi/nf-wlanapi-wlanscan)).
- Adapter selection and re-detection of plugged or unplugged adapters.
- Messages for: no adapter, access denied, WLAN AutoConfig stopped, radio off, missing wlanapi.dll.
- Unexpected errors are logged to `%LOCALAPPDATA%\WifiAnalyzer\error.log`.

**Per-AP recommendation**
- The *Recommended channel* column suggests a better channel for each access point, keeping its width.
  It says `Keep` unless the move cuts estimated interference by at least 20 %. 2.4 GHz: channels 1/6/11 only.

**History tab**: smooth curves of signal (dBm) over time for the visible networks, last 720 scans, click to highlight.

**Vendor column**: manufacturer from the BSSID prefix. The built-in list is small; add more lines
`AABBCC,Vendor` to an `oui.csv` next to the exe. Locally administered MACs show *Private (randomised)*.

**Security tab**: flags open, WEP, WPA-1 and mixed WPA/WPA2 networks with advice. Your connected network is listed first.

**Snapshots / Changes tab**: *Save snapshot...* writes JSON; *Compare snapshot...* lists new, gone and
changed networks (channel, width, security, signal change of 6 dB or more) against the current scan.

**Connection log tab**: connect, disconnect, roam, channel change, weak signal (-75 dBm) and drops of 15 dB or more,
also appended to `%LOCALAPPDATA%\WifiAnalyzer\connection.log`.

**Tray and mini meter**: a tray icon shows the live signal number; *Mini meter* opens a small always-on-top
window. It updates once per scan, so choose the 5 s interval while moving a router. *Minimise to tray* hides the window.

**Heatmap tab**: optionally load a floor plan image, pick a network, click where you stand; each click runs a scan
and records the signal there. Colours are interpolated and only drawn within about 30 % of the plan width of a measurement.

**Advice panel**
- Shows your connection and the least congested channel per band.

## Limitations

- **Client MAC addresses:** a normal scan lists access points, not the devices connected to them.
  The column shows this PC's adapter MAC on the network it is connected to. Listing other clients
  would need monitor-mode capture, which this app does not do.
- **Stations / utilisation** appear only if the access point advertises the BSS Load element.
- **6 GHz** networks appear in the table but have no graph. **320 MHz** widths are not decoded.
- **RSSI accuracy** depends on the adapter and driver.
- **Channel advice** is a heuristic (overlap weighted by signal strength). It does not measure
  airtime or non-Wi-Fi interference, and does not know your country's permitted channels.
- Signal ratings (excellent >= -50, good >= -60, fair >= -70 dBm, otherwise weak) are rules of thumb.
- Graph shapes are schematic, not a measured spectrum mask.
- Heatmap points and history are kept in memory only (snapshots and the connection log are saved).
- CPU, RAM, startup time and package size have not been measured.

## Design for low resource use

- No third-party runtime packages; NuGet is used only for the test project.
- The graph is a single custom-drawn element that redraws on data or user input.
- Native calls run on a worker thread, one at a time; no polling between scans.

## Layout

```
src/WifiAnalyzer.Core/        platform-independent logic
  Models, ChannelMath         data types and channel/frequency conversion
  InformationElementParser    channel width, security, BSS load
  CongestionAnalyzer          channel ranking and advice
  CsvExporter                 CSV output
  VendorLookup, SecurityAuditor, Snapshots, ConnectionTracker, SignalHistory, Heatmap
  IWifiScanner, DemoWifiScanner
src/WifiAnalyzer.Desktop/     WPF application (Assets: logo)
  Native/WlanNative           P/Invoke declarations (wlanapi.dll)
  Services/                   live scanner, dialogs, error log
  ViewModels/                 MVVM base classes, main and row view models
  Controls/                   SpectrumChart, HistoryChart, HeatmapView
  Services/TrayService        tray icon; Views/MiniMeterWindow
  Views/MainWindow            XAML view
tests/WifiAnalyzer.Core.Tests xUnit tests
```

## First-run checklist

1. `dotnet build` finishes without errors.
2. `dotnet test` passes.
3. Demo mode: both graphs draw; zoom, pan, sort, filter and export work.
4. Live mode: compare channels, BSSIDs and security with `netsh wlan show networks mode=bssid`.

Screenshots in `docs/screenshots` are taken in demo mode only, so no real network data is published.

## License

[PolyForm Noncommercial 1.0.0](LICENSE). Free for noncommercial use.
