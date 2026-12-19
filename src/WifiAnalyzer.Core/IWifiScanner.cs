using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WifiAnalyzer.Core
{
    /// <summary>Reasons a scan can fail, used by the UI to give targeted advice.</summary>
    public enum WifiErrorKind
    {
        General,
        AccessDenied,
        ServiceUnavailable,
        RadioOff,
        AdapterMissing
    }

    public sealed class WifiException : Exception
    {
        public WifiException(WifiErrorKind kind, string message, Exception? inner = null)
            : base(message, inner)
        {
            Kind = kind;
        }

        public WifiErrorKind Kind { get; }
    }

    /// <summary>Source of Wi-Fi data. Implemented by the Windows API and by the demo generator.</summary>
    public interface IWifiScanner : IDisposable
    {
        Task<IReadOnlyList<WifiAdapter>> GetAdaptersAsync(CancellationToken cancellationToken);

        /// <summary>Returns what the operating system already knows, without starting a scan.</summary>
        Task<IReadOnlyList<WifiNetwork>> ReadCachedAsync(WifiAdapter adapter, CancellationToken cancellationToken);

        /// <summary>Requests a fresh scan, waits for it to finish and returns the results.</summary>
        Task<IReadOnlyList<WifiNetwork>> ScanAsync(WifiAdapter adapter, CancellationToken cancellationToken);
    }
}
