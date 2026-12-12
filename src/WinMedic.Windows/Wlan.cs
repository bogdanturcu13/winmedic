using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using WinMedic.Core.Models;

namespace WinMedic.Windows;

/// <summary>
/// Reads the current Wi-Fi connection through the native WLAN API (wlanapi.dll).
/// Unlike parsing `netsh wlan show interfaces`, this does not depend on the Windows display language.
/// </summary>
[SupportedOSPlatform("windows")]
public static partial class Wlan
{
    private const int OpcodeCurrentConnection = 7;
    private const int OpcodeChannelNumber = 8;
    private const int OpcodeRssi = 0x10000102;
    private const int InterfaceInfoSize = 16 + 512 + 4; // GUID + WCHAR[256] + state
    private const int StateConnected = 1;

    public static WifiInfo? GetCurrentConnection()
    {
        if (WlanOpenHandle(2, IntPtr.Zero, out _, out var handle) != 0)
        {
            return null; // WLAN service not running or no Wi-Fi hardware
        }

        try
        {
            if (WlanEnumInterfaces(handle, IntPtr.Zero, out var list) != 0)
            {
                return null;
            }

            try
            {
                var count = Marshal.ReadInt32(list, 0);
                for (var i = 0; i < count; i++)
                {
                    var item = list + 8 + (i * InterfaceInfoSize);
                    var state = Marshal.ReadInt32(item, 16 + 512);
                    if (state != StateConnected)
                    {
                        continue;
                    }

                    var guid = Marshal.PtrToStructure<Guid>(item);
                    return ReadConnection(handle, guid);
                }
            }
            finally
            {
                WlanFreeMemory(list);
            }
        }
        finally
        {
            _ = WlanCloseHandle(handle, IntPtr.Zero);
        }

        return null;
    }

    private static WifiInfo? ReadConnection(IntPtr handle, Guid guid)
    {
        if (WlanQueryInterface(handle, ref guid, OpcodeCurrentConnection, IntPtr.Zero, out _, out var data, IntPtr.Zero) != 0)
        {
            return null;
        }

        try
        {
            // WLAN_CONNECTION_ATTRIBUTES, read by offset to avoid marshalling surprises:
            //   0 isState, 4 mode, 8 profile WCHAR[256], 520 WLAN_ASSOCIATION_ATTRIBUTES:
            //   520 SSID length, 524 SSID[32], 556 BSS type, 560 BSSID[6] (+2 pad), 568 PHY type,
            //   572 PHY index, 576 signal quality, 580 RX rate (kbps), 584 TX rate (kbps)
            var ssidLength = Math.Clamp(Marshal.ReadInt32(data, 520), 0, 32);
            var ssidBytes = new byte[ssidLength];
            Marshal.Copy(data + 524, ssidBytes, 0, ssidLength);
            var bssid = new byte[6];
            Marshal.Copy(data + 560, bssid, 0, 6);
            var phy = Marshal.ReadInt32(data, 568);
            var quality = Marshal.ReadInt32(data, 576);
            var rx = (uint)Marshal.ReadInt32(data, 580);
            var tx = (uint)Marshal.ReadInt32(data, 584);

            return new WifiInfo(
                System.Text.Encoding.UTF8.GetString(ssidBytes),
                string.Join(":", bssid.Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture))),
                PhyName(phy),
                quality,
                QueryInt(handle, guid, OpcodeRssi),
                QueryInt(handle, guid, OpcodeChannelNumber),
                rx / 1000.0,
                tx / 1000.0);
        }
        finally
        {
            WlanFreeMemory(data);
        }
    }

    private static int? QueryInt(IntPtr handle, Guid guid, int opcode)
    {
        if (WlanQueryInterface(handle, ref guid, opcode, IntPtr.Zero, out var size, out var data, IntPtr.Zero) != 0)
        {
            return null;
        }

        try
        {
            return size >= 4 ? Marshal.ReadInt32(data) : null;
        }
        finally
        {
            WlanFreeMemory(data);
        }
    }

    private static string PhyName(int phy) => phy switch
    {
        4 => "802.11a",
        5 => "802.11b",
        6 => "802.11g",
        7 => "802.11n (Wi-Fi 4)",
        8 => "802.11ac (Wi-Fi 5)",
        10 => "802.11ax (Wi-Fi 6/6E)",
        11 => "802.11be (Wi-Fi 7)",
        _ => $"PHY {phy}",
    };

    [LibraryImport("wlanapi.dll")]
    private static partial uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);

    [LibraryImport("wlanapi.dll")]
    private static partial uint WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);

    [LibraryImport("wlanapi.dll")]
    private static partial uint WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);

    [LibraryImport("wlanapi.dll")]
    private static partial uint WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, int opCode, IntPtr reserved,
        out int dataSize, out IntPtr data, IntPtr opcodeValueType);

    [LibraryImport("wlanapi.dll")]
    private static partial void WlanFreeMemory(IntPtr memory);
}
