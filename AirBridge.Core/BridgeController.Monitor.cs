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

    private async Task<BridgeStatus> RunSessionCheckAsync(bool monitor)
    {
        using var check = new CancellationTokenSource();
        Interlocked.Exchange(ref _activeCheck, check);
        try { return await Task.Run(() => ReadSessionAsync(monitor, check.Token)); }
        finally { Interlocked.CompareExchange(ref _activeCheck, null, check); }
    }

    // Bei einer einzelnen DNS-/HTTPS-Störung genau ein kurzer Gegencheck.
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
