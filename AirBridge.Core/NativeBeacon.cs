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

    // WLAN_NOTIFICATION_SOURCE_ACM und WLAN_NOTIFICATION_ACM aus wlanapi.h.
    private const uint Acm = 8, ScanComplete = 7, ScanFailed = 8;
    private const uint AccessDenied = 5, NotSupported = 50, InvalidParameter = 87;

    [StructLayout(LayoutKind.Sequential)]
    private struct Notification
    {
        internal uint Source, Code;
        internal Guid Interface;
        internal uint Size;
        internal IntPtr Data;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void Notify(ref Notification notification, IntPtr context);

    private static byte[] Request(Guid receiver, string ssid)
    {
        var target = Encoding.UTF8.GetBytes(ssid);
        if (target.Length is < 1 or > 32 || receiver == Guid.Empty || !Environment.Is64BitProcess)
            throw new InvalidOperationException("WLAN-Empfänger oder Name ungültig.");
        var request = new byte[36];
        BinaryPrimitives.WriteInt32LittleEndian(request, target.Length);
        target.CopyTo(request, 4);
        return request;
    }

    // Genau den gewählten Namen anfordern. Die Empfangsliste wird separat
    // geprüft, denn ein erfolgreicher Aufruf allein belegt noch kein Signal.
    internal static async Task<bool> RefreshAsync(Guid receiver, string ssid, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var request = Request(receiver, ssid);
        var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int started = 0;
        void OnNotification(ref Notification n, IntPtr context)
        {
            if (Volatile.Read(ref started) == 0 || n.Source != Acm || n.Interface != receiver) return;
            if (n.Code is ScanComplete or ScanFailed) result.TrySetResult(n.Code == ScanComplete);
        }

        Notify callback = OnNotification;
        var error = WlanOpenHandle(2, IntPtr.Zero, out _, out var handle);
        ThrowIfError(error);
        try
        {
            error = WlanRegisterNotification(handle, Acm, false, callback, IntPtr.Zero, IntPtr.Zero, out _);
            if (error == NotSupported) return false;
            ThrowIfError(error);
            cancel.ThrowIfCancellationRequested();
            var id = receiver;
            Volatile.Write(ref started, 1);
            error = WlanScan(handle, ref id, request, IntPtr.Zero, IntPtr.Zero);
            // Nur wenn kein Auftrag angenommen wurde, darf WinRT übernehmen.
            if (error is NotSupported or InvalidParameter) return false;
            ThrowIfError(error);
            if (!await result.Task.WaitAsync(TimeSpan.FromSeconds(6), cancel).ConfigureAwait(false))
                throw new OperationCanceledException("Windows hat die WLAN-Messung abgebrochen.");
            cancel.ThrowIfCancellationRequested();
            return true;
        }
        finally
        {
            // Abmelden außerhalb des Callbacks. Windows wartet dabei auf
            // laufende Aufrufe, der Delegate muss bis dahin gültig bleiben.
            Volatile.Write(ref started, 0);
            WlanRegisterNotification(handle, 0, false, null, IntPtr.Zero, IntPtr.Zero, out _);
            WlanCloseHandle(handle, IntPtr.Zero);
            GC.KeepAlive(callback);
        }
    }

    private static void ThrowIfError(uint error)
    {
        if (error == AccessDenied) throw new UnauthorizedAccessException();
        if (error != 0) throw new Win32Exception((int)error);
    }

    internal static BeaconResult? Read(Guid receiver, string ssid, long startTime)
    {
        var request = Request(receiver, ssid);
        var target = request.AsSpan(4, BinaryPrimitives.ReadInt32LittleEndian(request));
        var error = WlanOpenHandle(2, IntPtr.Zero, out _, out var handle);
        ThrowIfError(error);
        try
        {
            // Infrastruktur, verschlüsselt, exakt der vom Nutzer gewählte Name.
            error = WlanGetNetworkBssList(handle, ref receiver, request, 1, true, IntPtr.Zero, out var data);
            ThrowIfError(error);
            if (data == IntPtr.Zero) throw new InvalidDataException();
            try
            {
                var size = Marshal.ReadInt32(data);
                if (size < ListHeader) throw new InvalidDataException();
                var count = Marshal.ReadInt32(data, 4);
                if (count < 0 || count > (size - ListHeader) / EntrySize) throw new InvalidDataException();
                if (count == 0) return null;
                if (count > 1) return new(BeaconState.Unknown, "Mehrere Sender haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.");
                var entry = new byte[EntrySize];
                Marshal.Copy(IntPtr.Add(data, ListHeader), entry, 0, EntrySize);
                if (BinaryPrimitives.ReadInt32LittleEndian(entry) != target.Length ||
                    !entry.AsSpan(4, target.Length).SequenceEqual(target)) throw new InvalidDataException();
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
    private static extern uint WlanRegisterNotification(IntPtr handle, uint source,
        [MarshalAs(UnmanagedType.Bool)] bool ignoreDuplicates, Notify? callback,
        IntPtr context, IntPtr reserved, out uint previousSource);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanScan(IntPtr handle, ref Guid receiver, [In] byte[] ssid, IntPtr ie, IntPtr reserved);
    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetNetworkBssList(IntPtr handle, ref Guid receiver, [In] byte[] ssid,
        int type, [MarshalAs(UnmanagedType.Bool)] bool secure, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr data);
}
