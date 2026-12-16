namespace AirBridge.Core;

internal static class AdapterSelection
{
    // Ein Funkadapter erscheint unter Windows auch als QoS-, WFP- oder
    // WLAN-Filter. Solche Einträge teilen die MAC-Adresse des Senders.
    // Eine Freigabe erfordert genau ein aktives, IP-fähiges Kind der DWA.
    internal static Guid? SelectSender(IEnumerable<(Guid Id, bool SupportsIpv4)> matches,
        Func<Guid, bool> isDwaChild)
    {
        var candidates = matches.Where(item => item.SupportsIpv4 && item.Id != Guid.Empty)
            .Select(item => item.Id).Distinct().Where(isDwaChild).Take(2).ToArray();
        return candidates.Length == 1 ? candidates[0] : null;
    }

    /// <summary>
    /// Wählt allein anhand der frisch gelesenen PnP-/WinRT-GUID. Die
    /// Aufzählungsreihenfolge und Namen anderer WLAN-Adapter sind irrelevant.
    /// Ein fehlender oder doppelter Treffer führt vor Start zum Abbruch.
    /// </summary>
    internal static int FindUniqueTargetIndex(Guid pnpGuid, IReadOnlyList<Guid> candidateGuids)
    {
        if (pnpGuid == Guid.Empty)
            throw new InvalidOperationException("DWA-F18 hat keine gültige Netzwerk-GUID.");
        var index = -1;
        for (var i = 0; i < candidateGuids.Count; i++)
        {
            if (candidateGuids[i] != pnpGuid) continue;
            if (index >= 0)
                throw new InvalidOperationException($"DWA-F18-GUID {pnpGuid} ist mehrfach in der WinRT-WLAN-Liste.");
            index = i;
        }
        if (index < 0)
            throw new InvalidOperationException($"DWA-F18-GUID {pnpGuid} fehlt in der WinRT-WLAN-Liste.");
        return index;
    }
}
