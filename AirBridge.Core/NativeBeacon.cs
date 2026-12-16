using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace AirBridge.Core;

/// <summary>Gezielte Abfrage der Windows-Empfangsliste nur für das eigene WPA2-Netz.</summary>
internal static class NativeBeacon
{
    // Aus wlanapi.h, WLAN_BSS_LIST und WLAN_BSS_ENTRY im Windows-x64-ABI.
    // Die variablen Daten am Ende (Information Elements) werden nie gelesen.
    private const int ListHeader = 8, EntrySize = 360, BssidOffset = 40,
        HostTimeOffset = 80, FrequencyOffset = 92;

    internal static BeaconResult? Read(Guid receiver, string ssid, long startTime)
    {
        var target = Encoding.UTF8.GetBytes(ssid);
        if (target.Length is < 1 or > 32 || receiver == Guid.Empty || !Environment.Is64BitProcess)
            throw new InvalidOperationException("WLAN-Empfänger oder Name ungültig.");
        var request = new byte[36];
        BinaryPrimitives.WriteInt32LittleEndian(request, target.Length);
        target.CopyTo(request, 4);
        var error = WlanOpenHandle(2, IntPtr.Zero, out _, out var handle);
        if (error != 0) throw new Win32Exception((int)error);
        try
        {
            // Infrastruktur, verschlüsselt, exakt der vom Nutzer gewählte Name.
            error = WlanGetNetworkBssList(handle, ref receiver, request, 1, true, IntPtr.Zero, out var data);
            if (error != 0) throw new Win32Exception((int)error);
            if (data == IntPtr.Zero) return null;
            try
            {
                var size = Marshal.ReadInt32(data);
                if (size < ListHeader) return null;
                var count = Marshal.ReadInt32(data, 4);
                if (count < 1) return null;
                if (count > 1) return new(BeaconState.Unknown, "Mehrere Sender haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.");
                if (size < ListHeader + EntrySize) return null;
                var entry = new byte[EntrySize];
                Marshal.Copy(IntPtr.Add(data, ListHeader), entry, 0, EntrySize);
                return Decode(entry, target, startTime, DateTime.UtcNow.ToFileTimeUtc());
            }
            finally { WlanFreeMemory(data); }
        }
        finally { WlanCloseHandle(handle, IntPtr.Zero); }
    }

    internal static BeaconResult? Decode(ReadOnlySpan<byte> entry, ReadOnlySpan<byte> ssid,
        long startTime, long now)
    {
        if (entry.Length < EntrySize || ssid.Length is < 1 or > 32 ||
            BinaryPrimitives.ReadInt32LittleEndian(entry) != ssid.Length ||
            !entry.Slice(4, ssid.Length).SequenceEqual(ssid)) return null;
        // ullHostTimestamp ist die Empfangszeit am PC (FILETIME), nicht
        // die geräteeigene Laufzeit. Alte Treffer überleben das Abschalten.
        var seen = BinaryPrimitives.ReadInt64LittleEndian(entry[HostTimeOffset..]);
        if (seen <= 0 || seen < startTime || seen > now) return null;
        int khz = BinaryPrimitives.ReadInt32LittleEndian(entry[FrequencyOffset..]);
        var result = BeaconVerifier.Classify([khz]);
        return result.Verified
            ? result with { Bssid = Convert.ToHexString(entry.Slice(BssidOffset, 6)) }
            : result;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint used, out IntPtr handle);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetNetworkBssList(IntPtr handle, ref Guid receiver, [In] byte[] ssid,
        int type, [MarshalAs(UnmanagedType.Bool)] bool secure, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr data);
}
