using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WifiAnalyzer.Desktop.Native
{
    /// <summary>The subset of the Windows Native Wi-Fi API (wlanapi.dll) used by the app.</summary>
    internal static class WlanNative
    {
        public const uint ClientVersion = 2;
        public const uint NotificationSourceNone = 0;
        public const uint NotificationSourceAcm = 0x00000008;
        public const uint AcmScanComplete = 7;
        public const uint AcmScanFail = 8;
        public const int Dot11BssTypeAny = 3;
        public const int OpcodeCurrentConnection = 7;
        public const int InterfaceStateConnected = 1;

        // Byte offsets inside WLAN_CONNECTION_ATTRIBUTES:
        // state (4) + mode (4) + profile name (512) + SSID (36) + BSS type (4) = 560
        public const int ConnectionBssidOffset = 560;

        // WLAN_CONNECTION_ATTRIBUTES: state (4) + mode (4), then the profile name (256 wide characters).
        public const int ConnectionProfileOffset = 8;
        public const int ConnectionProfileChars = 256;

        // PHY types (DOT11_PHY_TYPE): 4 = 802.11a (5 GHz), 8 = 802.11ac (5 GHz only).
        public const int PhyOfdm = 4;
        public const int PhyVht = 8;

        public const int ErrorSuccess = 0;
        public const int ErrorAccessDenied = 5;
        public const int ErrorInvalidHandle = 6;
        public const int ErrorServiceNotActive = 1062;
        public const int ErrorNotFound = 1168;
        public const int ErrorRadioOff = unchecked((int)0x80342002); // ERROR_NDIS_DOT11_POWER_STATE_INVALID

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        public delegate void NotificationCallback(IntPtr data, IntPtr context);

        [StructLayout(LayoutKind.Sequential)]
        public struct NotificationData
        {
            public uint Source;
            public uint Code;
            public Guid InterfaceGuid;
            public uint DataSize;
            public IntPtr Data;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct InterfaceInfo
        {
            public Guid InterfaceGuid;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Description;

            public int State;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Dot11Ssid
        {
            public uint Length;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BssEntry
        {
            public Dot11Ssid Ssid;
            public uint PhyId;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
            public byte[] Bssid;

            public int BssType;
            public int PhyType;
            public int Rssi;
            public uint LinkQuality;
            public byte InRegDomain;
            public ushort BeaconPeriod;
            public ulong Timestamp;
            public ulong HostTimestamp;
            public ushort CapabilityInformation;
            public uint CenterFrequencyKhz;
            public uint RateSetLength;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 126)]
            public ushort[] RateSet;

            public uint IeOffset;
            public uint IeSize;
        }

        [DllImport("wlanapi.dll")]
        public static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out WlanClientHandle handle);

        [DllImport("wlanapi.dll")]
        public static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        public static extern int WlanEnumInterfaces(WlanClientHandle handle, IntPtr reserved, out IntPtr interfaceList);

        [DllImport("wlanapi.dll")]
        public static extern int WlanGetInterfaceCapability(
            WlanClientHandle handle, ref Guid interfaceGuid, IntPtr reserved, out IntPtr capability);

        [DllImport("wlanapi.dll")]
        public static extern int WlanScan(WlanClientHandle handle, ref Guid interfaceGuid, IntPtr ssid, IntPtr ieData, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        public static extern int WlanGetNetworkBssList(
            WlanClientHandle handle, ref Guid interfaceGuid, IntPtr ssid, int bssType,
            [MarshalAs(UnmanagedType.Bool)] bool securityEnabled, IntPtr reserved, out IntPtr bssList);

        [DllImport("wlanapi.dll")]
        public static extern int WlanQueryInterface(
            WlanClientHandle handle, ref Guid interfaceGuid, int opCode, IntPtr reserved,
            out uint dataSize, out IntPtr data, IntPtr opcodeValueType);

        [DllImport("wlanapi.dll")]
        public static extern int WlanRegisterNotification(
            WlanClientHandle handle, uint source, [MarshalAs(UnmanagedType.Bool)] bool ignoreDuplicate,
            NotificationCallback? callback, IntPtr context, IntPtr reserved, out uint previousSource);

        [DllImport("wlanapi.dll")]
        public static extern void WlanFreeMemory(IntPtr memory);
    }

    /// <summary>Guarantees the WLAN client handle is closed.</summary>
    internal sealed class WlanClientHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public WlanClientHandle() : base(true)
        {
        }

        protected override bool ReleaseHandle() =>
            WlanNative.WlanCloseHandle(handle, IntPtr.Zero) == WlanNative.ErrorSuccess;
    }
}
