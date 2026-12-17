using System.Net.NetworkInformation;
using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

public sealed partial class BridgeController
{
    private CancellationTokenSource? _activeCheck;

    // Nur die lesende Prüfung abbrechen. Windows-Start und -Stopp bleiben
    // unter der Sitzungssperre bis zur echten Bestätigung beobachtet.
    public void CancelActiveCheck()
    {
        try { Volatile.Read(ref _activeCheck)?.Cancel(); }
        catch (ObjectDisposedException) { /* Die Abfrage war schon fertig. */ }
    }

    public Task<BridgeStatus> CheckActiveSessionAsync() => RunSessionCheckAsync(monitor: true);

    internal enum SenderCheck { Off, Unclear, AdapterChanged, RouteChanged, Measure }

    internal static SenderCheck EvaluateSenderCheck(TetheringOperationalState state,
        bool? sameDevice, uint expectedRoute, uint? currentRoute)
    {
        if (state == TetheringOperationalState.Off) return SenderCheck.Off;
        if (state != TetheringOperationalState.On) return SenderCheck.Unclear;
        if (sameDevice == false) return SenderCheck.AdapterChanged;
        if (currentRoute is null or 0) return SenderCheck.Unclear;
        if (currentRoute != expectedRoute) return SenderCheck.RouteChanged;
        return sameDevice == true ? SenderCheck.Measure : SenderCheck.Unclear;
    }

    // Nach erfolgreicher Internetprüfung genügen lokale Messwerte. Nur ein
    // notwendiger Stopp führt wie üblich zur Internetprüfung nach dem Abschalten.
    public async Task<BridgeStatus?> RecheckSenderAsync(bool monitor = true)
    {
        using var check = new CancellationTokenSource();
        if (Interlocked.CompareExchange(ref _activeCheck, check, null) != null) return null;
        try
        {
            await Task.Delay(200, check.Token).ConfigureAwait(false);
            if (!_gate.Wait(0)) return null;
            try
            {
                if (!ShouldMonitor || check.IsCancellationRequested || _initialRoute is not uint route ||
                    _senderId is not Guid expected) return null;
                PnpNetworkAdapter? adapter = null;
                bool? sameDevice = null;
                try
                {
                    adapter = PnpNetworkAdapter.Find();
                    sameDevice = SameDevice(adapter);
                }
                catch (Exception) { /* Ein Lesefehler belegt keinen USB-Verlust. */ }
                var current = ReadInternetRoute();
                if (!ShouldMonitor || check.IsCancellationRequested) return null;
                var state = ReadOwnedState();
                var result = EvaluateSenderCheck(state, sameDevice, route, current);
                // ReadOwnedState gibt bei Aus den Besitz frei. Ein späteres
                // Ein darf weder die Anzeige reaktivieren noch gestoppt werden.
                if (current != route)
                    _internet = current is null ? "Route zum Internet-Testziel nicht lesbar" :
                        "Der bisherige Internetweg ist nicht mehr verfügbar.";
                if (result == SenderCheck.Off)
                    return Status("Aus", "Keine eigene Sitzung mehr vorhanden.", sameDevice == true && current == route,
                        false, adapter, missing: adapter is null);
                if (!ShouldMonitor || check.IsCancellationRequested) return null;
                if (result is SenderCheck.AdapterChanged or SenderCheck.RouteChanged)
                {
                    var reason = result == SenderCheck.AdapterChanged
                        ? "Die DWA-F18 wurde entfernt oder neu zugeordnet." : _internet;
                    // „Erneut prüfen“ bleibt wie die erste Diagnose rein lesend.
                    if (!monitor)
                        return Status(result == SenderCheck.AdapterChanged ? "Adapter geändert" : "Internet geändert",
                            reason, false, true, adapter, missing: adapter is null);
                    try { return await RejectOwnedSessionAsync(reason); }
                    catch (Exception ex)
                    {
                        // Ein angeforderter Stopp darf nicht im alten Senderbefund verschwinden.
                        return Status("Stopfehler", $"{reason} {Explain(ex)}", false, _ownedManager is not null,
                            adapter, missing: adapter is null);
                    }
                }
                if (result == SenderCheck.Unclear)
                {
                    if (state != TetheringOperationalState.On)
                        return Status("Zustand prüfen", $"Eigene Sitzung meldet {state}; Besitz bleibt für Stop erhalten.",
                            false, true, adapter, missing: adapter is null);
                    return current is null
                        ? Status("Internet prüfen", $"Die PC-Internetprüfung ist fehlgeschlagen: {_internet}",
                            false, true, adapter, missing: adapter is null)
                        : null;
                }
                if (!ReadSenderTraffic(expected) || !ShouldMonitor || check.IsCancellationRequested) return null;
                return ActiveStatus(_ownedManager!, adapter!);
            }
            finally { _gate.Release(); }
        }
        catch (Exception) { return null; }
        finally { Interlocked.CompareExchange(ref _activeCheck, null, check); }
    }

    private async Task<BridgeStatus> RunSessionCheckAsync(bool monitor, bool preview = false)
    {
        using var check = new CancellationTokenSource();
        Interlocked.Exchange(ref _activeCheck, check);
        try { return await Task.Run(() => ReadSessionAsync(monitor, check.Token, preview)); }
        finally { Interlocked.CompareExchange(ref _activeCheck, null, check); }
    }

    // Bei einer einzelnen Profil-, DNS- oder HTTPS-Störung genau ein kurzer Gegencheck.
    // Das gemeinsame Acht-Sekunden-Budget läuft weiter. Kein Hotspot-Neustart.
    internal static async Task<InternetCheck> ConfirmTransientAsync(InternetCheck first,
        uint? expected, CancellationToken token, Func<bool> stillActive,
        Func<Task<InternetCheck>> check)
    {
        if (first.Ok || !first.Transient || !expected.HasValue || first.RouteIndex != expected ||
            token.IsCancellationRequested || !stillActive()) return first;
        try
        {
            await Task.Delay(200, token).ConfigureAwait(false);
            if (token.IsCancellationRequested || !stillActive()) return first;
            var next = await check().ConfigureAwait(false);
            if (token.IsCancellationRequested) return first;
            // Ein Routenwechsel bleibt auch bei erfolgreichem HTTPS ein Fehler.
            if (next.RouteIndex != expected && next.Ok)
                return new(false, "Der bisherige Internetweg ist nicht mehr verfügbar.", next.RouteIndex);
            return next;
        }
        catch (OperationCanceledException) { return first; }
    }

    // Aufruf nur unter _gate. Ein Signal allein genügt nicht zur Bestätigung.
    private bool HasActiveSenderCore()
    {
        try
        {
            if (ShouldMonitor && _senderId is Guid expected &&
                ReadOwnedState() == TetheringOperationalState.On)
                return ReadSenderTraffic(expected);
            ResetTraffic();
            return false;
        }
        catch
        {
            ResetTraffic();
            throw;
        }
    }

    // Schnellprüfung und Internetprüfung nutzen dieselbe bestätigte GUID.
    // Nur bei unklarer Antwort auf die Windows-Adapterliste zurückfallen.
    private bool ReadSenderTraffic(Guid expected, NetworkInterface[]? adapters = null)
    {
        bool? active = TryMeasureSender(expected, out var measured) ? measured : null;
        return ResolveSenderTraffic(expected, active, adapters);
    }

    internal bool ResolveSenderTraffic(Guid expected, bool? active, NetworkInterface[]? adapters)
    {
        if (active == true) return true;
        NetworkInterface? sender = null;
        try
        {
            if (active is null)
                sender = CurrentSender(expected, adapters ?? NetworkInterface.GetAllNetworkInterfaces());
        }
        finally
        {
            // Ohne bestätigten Sender können die nächsten Zähler bereits
            // zu einer neuen Verbindung mit derselben GUID gehören.
            if (sender is null) ResetTraffic();
        }
        if (sender is null) return false;
        MeasureTraffic(sender, expected);
        return true;
    }
}
