using System.Net.NetworkInformation;
using AirBridge.Core;

public static class LifecycleCases
{
    public static void Run()
    {
        var sender = Guid.Parse("56565656-5656-4656-8656-565656565656");
        var filter = Guid.Parse("78787878-7878-4878-8878-787878787878");
        var active = new TestAdapter(sender, OperationalStatus.Up, true);
        var inactive = new TestAdapter(sender, OperationalStatus.Down, true);
        var noIpv4 = new TestAdapter(sender, OperationalStatus.Up, false);
        var other = new TestAdapter(filter, OperationalStatus.Up, true);

        if (!BridgeController.SenderIsUp(sender, [other, active]) ||
            BridgeController.SenderIsUp(sender, [other, noIpv4]) ||
            BridgeController.SenderIsUp(sender, [other, inactive]))
            throw new InvalidOperationException("Eine fremde oder nicht IP-fähige Schnittstelle verfälscht das Funksymbol.");

        // Ein USB-Adapter kann zwischen der Routenprüfung und dem Lesen
        // der Namensinformation verschwinden. Das ist kein Internetausfall.
        if (BridgeController.RouteDisplayName(5, () => [active]) != "unbekannt" ||
            BridgeController.RouteDisplayName(5, () => throw new NetworkInformationException()) != "unbekannt")
            throw new InvalidOperationException("Fehlende Adapternamen müssen toleriert werden.");

        CheckLateCompletionAsync().GetAwaiter().GetResult();
    }

    private static async Task CheckLateCompletionAsync()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var old = Task.FromException(new InvalidOperationException("Alter Windows-Aufruf"));
        var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? current = old;
        var completed = 0;
        Task Finish()
        {
            completed++;
            current = null;
            return Task.CompletedTask;
        }

        // Der alte Fehler liegt schon vor, aber die Sperre gehört noch
        // dem Aufrufer, der inzwischen den nächsten Vorgang einträgt.
        var stale = BridgeController.ObserveAfterTimeoutAsync(old, gate, () => current, Finish);
        current = next.Task;
        gate.Release();
        await stale.WaitAsync(TimeSpan.FromSeconds(2));
        if (completed != 0 || current != next.Task)
            throw new InvalidOperationException("Ein alter Fehler hat den neuen Vorgang überschrieben.");

        var pending = BridgeController.ObserveAfterTimeoutAsync(next.Task, gate, () => current, Finish);
        if (completed != 0) throw new InvalidOperationException("Ein offener Aufruf wurde vorzeitig abgeschlossen.");
        next.SetCanceled();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        await BridgeController.ObserveAfterTimeoutAsync(next.Task, gate, () => current, Finish)
            .WaitAsync(TimeSpan.FromSeconds(2));
        if (completed != 1 || current is not null || gate.CurrentCount != 1)
            throw new InvalidOperationException("Verspäteter Abbruch wurde nicht genau einmal verarbeitet.");
    }

    private sealed class TestAdapter(Guid id, OperationalStatus status, bool ipv4) : NetworkInterface
    {
        public override string Id => id.ToString();
        public override OperationalStatus OperationalStatus => status;
        public override bool Supports(NetworkInterfaceComponent component) =>
            component == NetworkInterfaceComponent.IPv4 && ipv4;
        public override IPInterfaceProperties GetIPProperties() => throw new NetworkInformationException();
    }
}
