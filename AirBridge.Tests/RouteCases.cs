using AirBridge.Core;
using System.Net.NetworkInformation;

internal static class RouteCases
{
    internal static void Run()
    {
        const uint route = 7;
        int reads = 0, lists = 0;
        var snapshot = Array.Empty<NetworkInterface>();
        NetworkInterface[] Enumerate() { lists++; return snapshot; }
        string? Read(uint index)
        {
            reads++;
            return index == route ? "Büro ネット" : null;
        }

        // Der schnelle Weg darf keine vollständige Adapterliste erzeugen.
        var direct = BridgeController.ReadRouteDetails(route, false, Read, Enumerate);
        Check(direct == ("Büro ネット", null) && lists == 0 && reads == 1, "Direkter Anzeigename");
        var vpn = BridgeController.ReadRouteDetails(route, true, Read, Enumerate);
        Check(vpn.Adapters == snapshot && lists == 1 && reads == 1, "Vollständige Liste für VPN");
        foreach (var lookup in new Func<uint, string?>[]
                 { _ => null, _ => "", _ => "  ", _ => throw new EntryPointNotFoundException() })
        {
            int before = lists;
            var fallback = BridgeController.ReadRouteDetails(route, false, lookup, Enumerate);
            Check(fallback == ("unbekannt", snapshot) && lists == before + 1, "Genau eine Ersatzabfrage");
        }
        var missing = BridgeController.ReadRouteDetails(route, false, _ => null,
            () => throw new NetworkInformationException());
        Check(missing == ("unbekannt", null), "Fehlende Schnittstelle");
        Check(BridgeController.TryReadRouteAlias(0) == null, "Index null ist kein Adapter");
        var renamed = BridgeController.ReadRouteDetails(route, false, _ => "Neu", Enumerate);
        Check(renamed.Name == "Neu" && renamed.Adapters == null, "Kein alter Name nach Adapterwechsel");
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}
