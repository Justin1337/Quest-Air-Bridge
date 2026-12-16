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
        CheckProfileLossAsync().GetAwaiter().GetResult();
    }

    private static async Task CheckProfileLossAsync()
    {
        const uint route = 4;
        int reads = 0, checks = 0;
        uint? ReadRoute() { reads++; return route; }
        var success = new BridgeController.InternetCheck(true, "OK", route);
        Task<BridgeController.InternetCheck> Confirm() { checks++; return Task.FromResult(success); }

        foreach (var expected in new uint?[] { null, 0 })
            Check(!BridgeController.MissingInternetProfile(true, expected, ReadRoute).Transient, "Keine bekannte Route");
        var second = BridgeController.MissingInternetProfile(false, route, ReadRoute);
        Check(!second.Ok && !second.Transient && reads == 0, "Kein weiterer Versuch außerhalb des ersten Monitortests");
        foreach (var other in new uint?[] { null, 0, 5 })
        {
            var changed = BridgeController.MissingInternetProfile(true, route, () => other);
            Check(!changed.Ok && !changed.Transient && changed.RouteIndex != route, "Abweichende oder fehlende Route");
        }

        var first = BridgeController.MissingInternetProfile(true, route, ReadRoute);
        Check(!first.Ok && first.Transient && first.RouteIndex == route && reads == 1, "Profil fehlt bei gleicher Route");
        await BridgeController.ConfirmTransientAsync(first, route, default, () => false, Confirm);
        await BridgeController.ConfirmTransientAsync(first, route, new CancellationToken(true), () => true, Confirm);
        Check(checks == 0, "Keine Gegenprüfung nach Senderverlust oder Stopp");
        var recovered = await BridgeController.ConfirmTransientAsync(first, route, default, () => true, Confirm);
        Check(recovered == success && checks == 1, "Profil beim einzigen Gegencheck zurück");
        var absent = await BridgeController.ConfirmTransientAsync(first, route, default, () => true, () => Task.FromResult(second));
        Check(absent == second && !absent.Ok && !absent.Transient, "Anhaltender Profilverlust bleibt ein Fehler");
    }

    private static void Check(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
    }
}
