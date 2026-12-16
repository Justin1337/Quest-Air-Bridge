using System.Buffers;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace AirBridge.Core;

public sealed partial class BridgeController
{
    private static uint? ReadInternetRoute() =>
        GetBestInterface(0x01010101, out var route) == 0 && route != 0 ? route : null;

    // Ein fehlendes Windows-Profil allein beweist noch keinen Routenwechsel.
    // Nur der erste Monitoraufruf darf die bestehende Gegenprüfung anfordern.
    internal static InternetCheck MissingInternetProfile(bool retryAllowed, uint? expected, Func<uint?> readRoute)
    {
        const string missing = "kein Windows-Internetprofil";
        if (!retryAllowed || expected is null or 0) return new(false, missing, null);
        var current = readRoute();
        if (current is null or 0) return new(false, "Route zum Internet-Testziel nicht lesbar", null);
        if (current != expected)
            return new(false, "Der bisherige Internetweg ist nicht mehr verfügbar.", current);
        return new(false, missing, current, Transient: true);
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint ConvertInterfaceIndexToLuid(uint index, out ulong luid);

    [DllImport("iphlpapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint ConvertInterfaceLuidToAlias(in ulong luid, [Out] char[] buffer, nuint length);

    // Nur für die Anzeige. Nach einem Adapterwechsel kann Windows denselben
    // Index neu vergeben. Deshalb den Namen jedes Mal frisch lesen.
    internal static string? TryReadRouteAlias(uint route)
    {
        if (route == 0) return null;
        try
        {
            if (ConvertInterfaceIndexToLuid(route, out var luid) != 0 || luid == 0) return null;
            const int capacity = 257; // IF_MAX_STRING_SIZE + abschließendes Nullzeichen
            var buffer = ArrayPool<char>.Shared.Rent(capacity);
            try
            {
                if (ConvertInterfaceLuidToAlias(in luid, buffer, capacity) != 0) return null;
                int length = Array.IndexOf(buffer, '\0', 0, capacity);
                return length > 0 ? new string(buffer, 0, length) : null;
            }
            finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
        }
        catch (EntryPointNotFoundException) { return null; }
        catch (DllNotFoundException) { return null; }
    }

    // Die VPN-Diagnose braucht auch Typ und Beschreibung. Nur sie und der
    // Rückfall bei fehlendem Alias fordern die vollständige Liste an.
    internal static (string Name, NetworkInterface[]? Adapters) ReadRouteDetails(
        uint route, bool includeAdapters, Func<uint, string?> readAlias, Func<NetworkInterface[]> enumerate)
    {
        if (!includeAdapters)
        {
            try
            {
                var name = readAlias(route);
                if (!string.IsNullOrWhiteSpace(name)) return (name, null);
            }
            catch (Exception) { /* Ein Anzeigefehler darf keine Sitzung beenden. */ }
        }

        NetworkInterface[]? snapshot = null;
        try
        {
            snapshot = enumerate();
            foreach (var adapter in snapshot)
            {
                if (adapter.Supports(NetworkInterfaceComponent.IPv4) &&
                    adapter.GetIPProperties().GetIPv4Properties()?.Index == route)
                    return (adapter.Name, snapshot);
            }
        }
        catch (Exception) { /* Das Gerät kann inzwischen entfernt worden sein. */ }
        return ("unbekannt", snapshot);
    }
}
