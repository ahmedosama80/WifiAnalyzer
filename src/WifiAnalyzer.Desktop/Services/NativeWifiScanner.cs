using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using WifiAnalyzer.Core;
using WifiAnalyzer.Desktop.Native;

namespace WifiAnalyzer.Desktop.Services
{
    /// <summary>Reads live data through the Windows Native Wi-Fi API.</summary>
    public sealed class NativeWifiScanner : IWifiScanner
    {
        // Windows logo certified drivers must finish a scan within 4 seconds.
        private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(4.5);

        private readonly SemaphoreSlim _gate = new(1, 1);

        // Held in a field so the garbage collector cannot free it while Windows may call it.
        private readonly WlanNative.NotificationCallback _callback;

        private WlanClientHandle? _handle;
        private volatile PendingScan? _pending;
        private bool _disposed;

        public NativeWifiScanner()
        {
            _callback = OnNotification;
        }

        public Task<IReadOnlyList<WifiAdapter>> GetAdaptersAsync(CancellationToken cancellationToken) =>
            RunExclusiveAsync(() => Task.FromResult(EnumerateAdapters()), cancellationToken);

        public Task<IReadOnlyList<WifiNetwork>> ReadCachedAsync(WifiAdapter adapter, CancellationToken cancellationToken) =>
            RunExclusiveAsync(() => Task.FromResult(ReadNetworks(adapter)), cancellationToken);

        public Task<IReadOnlyList<WifiNetwork>> ScanAsync(WifiAdapter adapter, CancellationToken cancellationToken) =>
            RunExclusiveAsync(async () =>
            {
                var pending = new PendingScan(adapter.Id);
                _pending = pending;
                try
                {
                    Guid id = adapter.Id;
                    Check(WlanNative.WlanScan(EnsureHandle(), ref id, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero), "start a scan");

                    // On timeout or scan failure the operating system's latest list is still returned.
                    Task delay = Task.Delay(ScanTimeout, cancellationToken);
                    await Task.WhenAny(pending.Completion.Task, delay).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    return ReadNetworks(adapter);
                }
                finally
                {
                    _pending = null;
                }
            }, cancellationToken);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_handle is { IsInvalid: false, IsClosed: false })
            {
                WlanNative.WlanRegisterNotification(
                    _handle, WlanNative.NotificationSourceNone, false, null, IntPtr.Zero, IntPtr.Zero, out _);
            }

            _handle?.Dispose();
        }

        /// <summary>Runs one native operation at a time on a worker thread.</summary>
        private async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_disposed) throw new OperationCanceledException();
                return await Task.Run(action, cancellationToken).ConfigureAwait(false);
            }
            catch (DllNotFoundException ex)
            {
                throw new WifiException(WifiErrorKind.ServiceUnavailable,
                    "The Windows wireless component (wlanapi.dll) is not installed on this computer.", ex);
            }
            finally
            {
                _gate.Release();
            }
        }

        private WlanClientHandle EnsureHandle()
        {
            if (_handle is { IsInvalid: false, IsClosed: false }) return _handle;

            Check(WlanNative.WlanOpenHandle(WlanNative.ClientVersion, IntPtr.Zero, out _, out WlanClientHandle handle),
                "open the wireless service");
            _handle = handle;

            // Only scan notifications (ACM) are requested. If registration fails, scans use the timeout.
            WlanNative.WlanRegisterNotification(
                handle, WlanNative.NotificationSourceAcm, false, _callback, IntPtr.Zero, IntPtr.Zero, out _);
            return handle;
        }

        private void OnNotification(IntPtr data, IntPtr context)
        {
            // Called on a Windows thread: do the minimum and never let an exception escape.
            try
            {
                PendingScan? pending = _pending;
                if (pending == null || data == IntPtr.Zero) return;

                var notification = Marshal.PtrToStructure<WlanNative.NotificationData>(data);
                if (notification.Source != WlanNative.NotificationSourceAcm ||
                    notification.InterfaceGuid != pending.AdapterId) return;

                if (notification.Code is WlanNative.AcmScanComplete or WlanNative.AcmScanFail)
                    pending.Completion.TrySetResult(true);
            }
            catch (Exception ex)
            {
                ErrorLog.Write(ex);
            }
        }

        private IReadOnlyList<WifiAdapter> EnumerateAdapters()
        {
            Check(WlanNative.WlanEnumInterfaces(EnsureHandle(), IntPtr.Zero, out IntPtr list), "list wireless adapters");
            try
            {
                int count = Marshal.ReadInt32(list);
                int size = Marshal.SizeOf<WlanNative.InterfaceInfo>();
                var adapters = new List<WifiAdapter>(count);
                for (int i = 0; i < count; i++)
                {
                    // The array follows two 32 bit fields (count and index).
                    var info = Marshal.PtrToStructure<WlanNative.InterfaceInfo>(IntPtr.Add(list, 8 + (i * size)));
                    adapters.Add(new WifiAdapter(info.InterfaceGuid, info.Description, FindMac(info.InterfaceGuid)));
                }

                return adapters;
            }
            finally
            {
                WlanNative.WlanFreeMemory(list);
            }
        }

        private IReadOnlyList<WifiNetwork> ReadNetworks(WifiAdapter adapter)
        {
            Guid id = adapter.Id;
            string? connected = ReadConnectedBssid(adapter.Id);

            Check(WlanNative.WlanGetNetworkBssList(
                    EnsureHandle(), ref id, IntPtr.Zero, WlanNative.Dot11BssTypeAny, false, IntPtr.Zero, out IntPtr list),
                "read the network list");
            try
            {
                int totalSize = Marshal.ReadInt32(list);
                int count = Marshal.ReadInt32(list, 4);
                int entrySize = Marshal.SizeOf<WlanNative.BssEntry>();
                var networks = new Dictionary<string, WifiNetwork>();

                for (int i = 0; i < count; i++)
                {
                    int entryOffset = 8 + (i * entrySize);
                    if (entryOffset + entrySize > totalSize) break;

                    IntPtr pointer = IntPtr.Add(list, entryOffset);
                    var entry = Marshal.PtrToStructure<WlanNative.BssEntry>(pointer);
                    WifiNetwork network = Convert(entry, pointer, totalSize - entryOffset, adapter, connected);

                    // Keep the strongest reading if the same network is listed twice.
                    if (!networks.TryGetValue(network.Key, out WifiNetwork? existing) || network.RssiDbm > existing.RssiDbm)
                        networks[network.Key] = network;
                }

                return networks.Values.ToList();
            }
            finally
            {
                WlanNative.WlanFreeMemory(list);
            }
        }

        private static WifiNetwork Convert(
            WlanNative.BssEntry entry, IntPtr pointer, int bytesAvailable, WifiAdapter adapter, string? connected)
        {
            byte[] elements = Array.Empty<byte>();
            if (entry.IeSize > 0 && (long)entry.IeOffset + entry.IeSize <= bytesAvailable)
            {
                elements = new byte[entry.IeSize];
                Marshal.Copy(IntPtr.Add(pointer, (int)entry.IeOffset), elements, 0, elements.Length);
            }

            int frequency = (int)(entry.CenterFrequencyKhz / 1000);
            BssDetails details = InformationElementParser.Parse(elements, frequency, entry.CapabilityInformation);
            string bssid = FormatMac(entry.Bssid);
            bool isConnected = bssid == connected;
            int ssidLength = (int)Math.Min(entry.Ssid.Length, 32u);

            return new WifiNetwork
            {
                // Hidden networks send an empty name or one filled with zero bytes.
                Ssid = Encoding.UTF8.GetString(entry.Ssid.Value, 0, ssidLength).Replace("\0", string.Empty),
                Bssid = bssid,
                Channel = details.PrimaryChannel,
                PrimaryFrequencyMhz = frequency,
                CenterFrequencyMhz = details.CenterFrequencyMhz,
                ChannelWidthMhz = details.ChannelWidthMhz,
                SecondCenterFrequencyMhz = details.SecondCenterFrequencyMhz,
                RssiDbm = entry.Rssi,
                Security = details.Security,
                Standard = DescribePhy(entry.PhyType),
                IsConnected = isConnected,
                ClientMac = isConnected ? adapter.MacAddress : string.Empty,
                StationCount = details.StationCount,
                ChannelUtilizationPercent = details.ChannelUtilizationPercent
            };
        }

        private string? ReadConnectedBssid(Guid adapterId)
        {
            Guid id = adapterId;
            int result = WlanNative.WlanQueryInterface(
                EnsureHandle(), ref id, WlanNative.OpcodeCurrentConnection, IntPtr.Zero,
                out uint size, out IntPtr data, IntPtr.Zero);

            if (result == WlanNative.ErrorAccessDenied) Check(result, "read the current connection");
            if (result != WlanNative.ErrorSuccess) return null; // typically: not connected

            try
            {
                if (size < WlanNative.ConnectionBssidOffset + 6 ||
                    Marshal.ReadInt32(data) != WlanNative.InterfaceStateConnected) return null;

                var mac = new byte[6];
                Marshal.Copy(IntPtr.Add(data, WlanNative.ConnectionBssidOffset), mac, 0, mac.Length);
                return FormatMac(mac);
            }
            finally
            {
                WlanNative.WlanFreeMemory(data);
            }
        }

        private void Check(int result, string action)
        {
            if (result == WlanNative.ErrorSuccess) return;

            if (result == WlanNative.ErrorInvalidHandle)
            {
                // The service was probably restarted: reopen on the next attempt.
                _handle?.Dispose();
                _handle = null;
            }

            throw result switch
            {
                WlanNative.ErrorAccessDenied => new WifiException(WifiErrorKind.AccessDenied,
                    "Windows denied access to Wi-Fi data. Turn on Location services and " +
                    "\"Let desktop apps access your location\", then scan again."),
                WlanNative.ErrorServiceNotActive => new WifiException(WifiErrorKind.ServiceUnavailable,
                    "The WLAN AutoConfig service (WlanSvc) is not running. Start it in services.msc."),
                WlanNative.ErrorRadioOff => new WifiException(WifiErrorKind.RadioOff,
                    "The Wi-Fi radio is off. Turn Wi-Fi on (and airplane mode off)."),
                WlanNative.ErrorNotFound => new WifiException(WifiErrorKind.AdapterMissing,
                    "The selected Wi-Fi adapter is no longer available."),
                _ => new WifiException(WifiErrorKind.General,
                    $"Could not {action} (Windows error 0x{result:X8}).")
            };
        }

        private static string FindMac(Guid adapterId)
        {
            try
            {
                NetworkInterface? match = NetworkInterface.GetAllNetworkInterfaces()
                    .FirstOrDefault(n => Guid.TryParse(n.Id, out Guid id) && id == adapterId);
                byte[]? bytes = match?.GetPhysicalAddress().GetAddressBytes();
                return bytes is { Length: 6 } ? FormatMac(bytes) : string.Empty;
            }
            catch (NetworkInformationException ex)
            {
                ErrorLog.Write(ex);
                return string.Empty;
            }
        }

        private static string FormatMac(byte[] bytes) => string.Join(":", bytes.Select(b => b.ToString("X2")));

        private static string DescribePhy(int phyType) => phyType switch
        {
            4 => "802.11a",
            5 => "802.11b",
            6 => "802.11g",
            7 => "802.11n",
            8 => "802.11ac",
            10 => "802.11ax",
            11 => "802.11be",
            _ => "Other"
        };

        private sealed class PendingScan
        {
            public PendingScan(Guid adapterId) => AdapterId = adapterId;

            public Guid AdapterId { get; }

            public TaskCompletionSource<bool> Completion { get; } =
                new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }
}
