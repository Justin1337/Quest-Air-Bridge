using System.Diagnostics;
using System.Net.NetworkInformation;
using AirBridge.Core;
using Windows.Networking.NetworkOperators;
using SenderCheck = AirBridge.Core.BridgeController.SenderCheck;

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

        var dongle = new PnpNetworkAdapter("test", "usb", "DWA-F18", sender, "driver", true, null);
        if (BridgeController.CanStartWithAdapter(true, null) ||
            BridgeController.CanStartWithAdapter(true, dongle with { IsStarted = false }) ||
            BridgeController.CanStartWithAdapter(true, dongle with { IsStarted = false, ProblemCode = 22 }) ||
            BridgeController.CanStartWithAdapter(true, dongle with { ProblemCode = 10 }) ||
            BridgeController.CanStartWithAdapter(false, dongle) ||
            !BridgeController.CanStartWithAdapter(true, dongle))
            throw new InvalidOperationException("Neustart erst bei freier und betriebsbereiter DWA-F18.");
        if (!BridgeText.English(BridgeController.MissingDriverMessage).Contains("backup"))
            throw new InvalidOperationException("Hinweis zur Treibersicherung fehlt.");

        if (BridgeController.CurrentSender(sender, [other, active]) != active ||
            BridgeController.CurrentSender(sender, [other, noIpv4]) is not null ||
            BridgeController.CurrentSender(sender, [other, inactive]) is not null)
            throw new InvalidOperationException("Eine fremde oder nicht IP-fähige Schnittstelle verfälscht das Funksymbol.");

        // Ein USB-Adapter kann zwischen der Routenprüfung und dem Lesen
        // der Namensinformation verschwinden. Das ist kein Internetausfall.
        if (BridgeController.ReadRouteDetails(5, true, _ => null, () => [active]).Name != "unbekannt" ||
            BridgeController.ReadRouteDetails(5, true, _ => null, () => throw new NetworkInformationException()).Name != "unbekannt")
            throw new InvalidOperationException("Fehlende Adapternamen müssen toleriert werden.");

        var bridge = new BridgeController();
        if (bridge.ResolveSenderTraffic(sender, false, [active]) ||
            !bridge.ResolveSenderTraffic(sender, true, [inactive]) ||
            !bridge.ResolveSenderTraffic(sender, null, [other, active]) ||
            bridge.ResolveSenderTraffic(sender, null, [other, noIpv4, inactive]))
            throw new InvalidOperationException("Der aktuelle Senderbefund hat Vorrang vor einer älteren Adapterliste.");

        CheckSenderTraffic(sender, active, inactive, noIpv4, other);
        CheckSenderReadsAsync().GetAwaiter().GetResult();
        CheckSenderRecheckAsync().GetAwaiter().GetResult();
        CheckReadOnlyWaitAsync().GetAwaiter().GetResult();
        CheckLateCompletionAsync().GetAwaiter().GetResult();
        CheckInternetFailuresAsync().GetAwaiter().GetResult();
    }

    private static async Task CheckSenderRecheckAsync()
    {
        static SenderCheck Check(TetheringOperationalState state, bool? sameDevice, uint? route) =>
            BridgeController.EvaluateSenderCheck(state, sameDevice, 5, route);
        const TetheringOperationalState on = TetheringOperationalState.On;
        if (Check(TetheringOperationalState.Off, true, 5) != SenderCheck.Off ||
            Check(TetheringOperationalState.Off, false, 6) != SenderCheck.Off ||
            Check(TetheringOperationalState.Off, null, null) != SenderCheck.Off)
            throw new InvalidOperationException("Bestätigtes Aus muss den älteren Senderbefund ersetzen.");
        if (Check(on, false, 5) != SenderCheck.AdapterChanged ||
            Check(on, true, 6) != SenderCheck.RouteChanged ||
            Check(on, true, 5) != SenderCheck.Measure)
            throw new InvalidOperationException("Nur bei unveränderter Route und DWA-F18 darf der Sender erneut bestätigt werden.");
        if (Check(TetheringOperationalState.InTransition, false, 6) != SenderCheck.Unclear ||
            Check(on, null, 5) != SenderCheck.Unclear || Check(on, true, null) != SenderCheck.Unclear ||
            Check(on, true, 0) != SenderCheck.Unclear)
            throw new InvalidOperationException("Ein unklarer Gegencheck darf weder stoppen noch den Sender bestätigen.");

        var bridge = new BridgeController();
        var first = bridge.RecheckSenderAsync();
        var concurrent = bridge.RecheckSenderAsync();
        bridge.CancelActiveCheck();
        if (!concurrent.IsCompletedSuccessfully || await concurrent != null || await first != null)
            throw new InvalidOperationException("Gleichzeitige oder abgebrochene Gegenprüfung hat einen Sender bestätigt.");
        var afterStop = bridge.RecheckSenderAsync();
        bridge.InterruptForSleep();
        if (await afterStop != null || await bridge.RecheckSenderAsync() != null)
            throw new InvalidOperationException("Ohne eigene Sitzung darf keine Bestätigung entstehen.");
    }

    private static void CheckSenderTraffic(Guid sender, TestAdapter active, TestAdapter inactive,
        TestAdapter noIpv4, TestAdapter other)
    {
        long second = Stopwatch.Frequency;
        using var gate = new SemaphoreSlim(1, 1);
        BridgeController WithRate()
        {
            var bridge = new BridgeController();
            long now = Stopwatch.GetTimestamp();
            bridge.RecordTraffic(sender, now - 4 * second, 0, 0);
            bridge.RecordTraffic(sender, now - 2 * second, 1_000_000, 500_000);
            // Auch den zwischengespeicherten Anzeigetext vor jedem Ausfall füllen.
            if (bridge.ReadTraffic() is null || bridge.ReadHistory()?.Samples is not [{ Up: 4, Down: 2 }])
                throw new InvalidOperationException("Ausgangsmessung für den Sender fehlt.");
            return bridge;
        }

        void CheckLoss(bool? native, TestAdapter adapter, string reason)
        {
            var bridge = WithRate();
            var confirmed = BridgeController.ReadSenderIfAvailable(gate,
                () => bridge.ResolveSenderTraffic(sender, native, [adapter]));
            if (confirmed != false || bridge.ReadTraffic() != null || bridge.ReadHistory() != null)
                throw new InvalidOperationException($"Veraltete Messung nach Senderverlust: {reason}.");

            // Auch bei derselben GUID und weiterlaufenden Zählern neu beginnen.
            long now = Stopwatch.GetTimestamp();
            bridge.RecordTraffic(sender, now, 2_000_000, 1_000_000);
            if (bridge.ReadTraffic() != null || bridge.ReadHistory() != null)
                throw new InvalidOperationException($"Senderverlust überbrückt: {reason}.");
            bridge.RecordTraffic(sender, now + second, 2_125_000, 1_250_000);
            if (bridge.ReadHistory()?.Samples is not [{ Up: 1, Down: 2, Missing: false }] ||
                bridge.ReadTraffic() is null)
                throw new InvalidOperationException($"Neue Messbasis fehlt: {reason}.");
        }

        CheckLoss(false, active, "Windows meldet den Sender als inaktiv");
        CheckLoss(null, other, "fremde GUID");
        CheckLoss(null, inactive, "inaktiv");
        CheckLoss(null, noIpv4, "ohne IPv4");
        CheckLoss(null, new TestAdapter(sender, OperationalStatus.Up, true) { FailId = true }, "Lesefehler");

        var failed = WithRate();
        if (!failed.ResolveSenderTraffic(sender, null, [other, active]) || failed.ReadTraffic() != null ||
            failed.ReadHistory()?.Samples is not [{ Up: 4, Down: 2, Missing: false }, { Missing: true }])
            throw new InvalidOperationException("Ein Zählerfehler muss bei aktivem Sender eine Messlücke hinterlassen.");

        var fallback = WithRate();
        var idle = new TestAdapter(sender, OperationalStatus.Up, true) { Statistics = new IdleStatistics() };
        if (!fallback.ResolveSenderTraffic(sender, null, [other, idle]) ||
            fallback.ReadHistory()?.Samples is not [{ Up: 4, Down: 2 }, { Up: 0, Down: 0, Missing: false }] ||
            fallback.ReadTraffic()?.Replace(',', '.') != "↑ 0.0 Mbit/s    ↓ 0.0 Mbit/s")
            throw new InvalidOperationException("Die erfolgreiche Ersatzmessung muss den Verlauf fortsetzen.");
    }

    private static async Task CheckSenderReadsAsync()
    {
        using var gate = new SemaphoreSlim(0, 1);
        var calls = 0;
        var busy = await Task.Run(() => BridgeController.ReadSenderIfAvailable(gate, () => ++calls == 1))
            .WaitAsync(TimeSpan.FromSeconds(2));
        if (busy is not null || calls != 0 || gate.CurrentCount != 0)
            throw new InvalidOperationException("Eine belegte Sitzung darf weder gelesen noch als Senderverlust gewertet werden.");

        gate.Release();
        if (BridgeController.ReadSenderIfAvailable(gate, () => throw new NetworkInformationException()) != false ||
            BridgeController.ReadSenderIfAvailable(gate, () => false) != false ||
            BridgeController.ReadSenderIfAvailable(gate, () => true) != true || gate.CurrentCount != 1)
            throw new InvalidOperationException("Die Senderabfrage meldet den falschen Zustand oder hält die Sperre fest.");

        // Nach einem bestätigten Aus kann das nächste Ein ein fremder Hotspot sein.
        var releases = 0;
        foreach (var state in Enum.GetValues<TetheringOperationalState>().Where(s => s != TetheringOperationalState.Off))
            if (BridgeController.ObserveOwnedState(state, () => releases++) != state || releases != 0)
                throw new InvalidOperationException("Die eigene Sitzung wurde ohne bestätigtes Aus freigegeben.");

        var off = BridgeController.ObserveOwnedState(TetheringOperationalState.Off, () => releases++);
        if (off != TetheringOperationalState.Off || releases != 1)
            throw new InvalidOperationException("Die Senderabfrage hat den Besitz beim Ausschalten nicht sofort freigegeben.");
        var on = BridgeController.ObserveOwnedState(TetheringOperationalState.On, () => releases++);
        if (on != TetheringOperationalState.On || releases != 1 ||
            StartOwnership.MayOwn(TetheringOperationStatus.AlreadyOn, on))
            throw new InvalidOperationException("Ein späteres Ein darf keinen alten Sitzungsbesitz übernehmen.");
    }

    private static async Task CheckReadOnlyWaitAsync()
    {
        var limit = TimeSpan.FromSeconds(2);
        const string name = "Testabfrage";
        var delayed = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var timedOut = BridgeController.AwaitReadOnlyAsync(delayed.Task, TimeSpan.Zero, name, default);
        try
        {
            await timedOut.WaitAsync(limit);
            throw new InvalidOperationException("Die offene Abfrage hat ihr Zeitlimit ignoriert.");
        }
        catch (TimeoutException) when (timedOut.IsFaulted) { }

        // Erst nach dem Zeitlimit trifft der Fehler aus Windows ein.
        var next = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fresh = BridgeController.AwaitReadOnlyAsync(next.Task, limit, name, default);
        delayed.SetException(new NetworkInformationException());
        next.SetResult(42);
        if (await fresh != 42 || timedOut.Exception?.InnerException is not TimeoutException)
            throw new InvalidOperationException("Ein verspäteter Fehler hat eine andere Abfrage beeinflusst.");

        using var stop = new CancellationTokenSource();
        var pending = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceled = BridgeController.AwaitReadOnlyAsync(pending.Task, limit, name, stop.Token);
        stop.Cancel();
        try
        {
            await canceled.WaitAsync(limit);
            throw new InvalidOperationException("Die Abfrage hat den Abbruch ignoriert.");
        }
        catch (OperationCanceledException) { }
        pending.SetResult(7);
        if (!canceled.IsCanceled)
            throw new InvalidOperationException("Ein verspäteter Erfolg hat den Abbruch überschrieben.");

        var error = new NetworkInformationException();
        try
        {
            await BridgeController.AwaitReadOnlyAsync(Task.FromException<int>(error), limit, name, default);
            throw new InvalidOperationException("Ein rechtzeitiger Fehler ging verloren.");
        }
        catch (NetworkInformationException ex) when (ReferenceEquals(ex, error)) { }
    }

    private static async Task CheckInternetFailuresAsync()
    {
        var failure = new BridgeController.InternetCheck(false, "DNS", 4, Transient: true);
        var success = new BridgeController.InternetCheck(true, "OK", 4);
        var calls = 0;
        Task<BridgeController.InternetCheck> Read(BridgeController.InternetCheck result)
        {
            calls++;
            return Task.FromResult(result);
        }
        foreach (var reason in new[] { failure with { RouteIndex = 5 }, failure with { RouteIndex = null },
                     failure with { Transient = false }, success })
        {
            var result = await BridgeController.ConfirmTransientAsync(reason, 4, default, () => true, () => Read(success));
            if (result != reason || calls != 0) throw new InvalidOperationException("Unzulässige Nachprüfung.");
        }
        await BridgeController.ConfirmTransientAsync(failure, 4, default, () => false, () => Read(success));
        using var stop = new CancellationTokenSource();
        var pending = BridgeController.ConfirmTransientAsync(failure, 4, stop.Token, () => true, () => Read(success));
        stop.Cancel();
        if (await pending != failure || calls != 0)
            throw new InvalidOperationException("Trotz Stop oder Senderverlust erneut geprüft.");

        var reads = 0;
        var interrupted = await BridgeController.ConfirmTransientAsync(failure, 4, default,
            () => ++reads == 1, () => Read(success));
        if (interrupted != failure || reads != 2 || calls != 0)
            throw new InvalidOperationException("Senderverlust während der Wartezeit wurde ignoriert.");

        // Erst nach Beginn der Gegenprüfung stoppen. Der Netzaufruf selbst
        // ignoriert den Abbruch und meldet anschließend dieselbe Route als gesund.
        using var duringCheck = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<BridgeController.InternetCheck>(TaskCreationOptions.RunContinuationsAsynchronously);
        var checking = BridgeController.ConfirmTransientAsync(failure, 4, duringCheck.Token, () => true, () =>
        {
            started.SetResult();
            return late.Task;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        duringCheck.Cancel();
        late.SetResult(success);
        if (await checking.WaitAsync(TimeSpan.FromSeconds(2)) != failure)
            throw new InvalidOperationException("Verspäteter Interneterfolg nach Stopp wurde übernommen.");

        var changed = new BridgeController.InternetCheck(false, "Route gewechselt", 5);
        var lost = new BridgeController.InternetCheck(false, "Route fehlt", null);
        foreach (var observation in new[] { success, failure, changed, lost, success with { RouteIndex = 5 } })
        {
            calls = 0;
            var result = await BridgeController.ConfirmTransientAsync(failure, 4, default,
                () => true, () => Read(observation));
            if (calls != 1 || result.Ok != (observation == success))
                throw new InvalidOperationException("Gegenprüfung hat eine abweichende Route oder einen Fehler übersehen.");
            if (!observation.Ok && result != observation)
                throw new InvalidOperationException("Der alte DNS-Fehler verdeckt die Ursache der fehlgeschlagenen Gegenprüfung.");
        }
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

        // Die frühere Windows-Antwort kommt erst nach Abschluss des Nachfolgers.
        var superseded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        current = superseded.Task;
        var observer = BridgeController.ObserveAfterTimeoutAsync(superseded.Task, gate, () => current, Finish);
        current = Task.CompletedTask;
        await BridgeController.ObserveAfterTimeoutAsync(current, gate, () => current, Finish)
            .WaitAsync(TimeSpan.FromSeconds(2));
        superseded.SetResult();
        await observer.WaitAsync(TimeSpan.FromSeconds(2));
        if (completed != 2 || current is not null || gate.CurrentCount != 1)
            throw new InvalidOperationException("Ein überholter Starterfolg hat eine abgeschlossene Sitzung verändert.");
    }

    private sealed class TestAdapter(Guid id, OperationalStatus status, bool ipv4) : NetworkInterface
    {
        internal bool FailId { get; init; }
        internal IPInterfaceStatistics? Statistics { get; init; }
        public override string Id => FailId ? throw new NetworkInformationException() : id.ToString();
        public override OperationalStatus OperationalStatus => status;
        public override bool Supports(NetworkInterfaceComponent component) =>
            component == NetworkInterfaceComponent.IPv4 && ipv4;
        public override IPInterfaceProperties GetIPProperties() => throw new NetworkInformationException();
        public override IPInterfaceStatistics GetIPStatistics() => Statistics ?? throw new NetworkInformationException();
    }

    // Unveränderte Zähler bedeuten echten Leerlauf, keine fehlende Messung.
    private sealed class IdleStatistics : IPInterfaceStatistics
    {
        public override long BytesSent => 1_000_000;
        public override long BytesReceived => 500_000;
        public override long IncomingPacketsDiscarded => 0;
        public override long IncomingPacketsWithErrors => 0;
        public override long IncomingUnknownProtocolPackets => 0;
        public override long NonUnicastPacketsReceived => 0;
        public override long NonUnicastPacketsSent => 0;
        public override long OutgoingPacketsDiscarded => 0;
        public override long OutgoingPacketsWithErrors => 0;
        public override long OutputQueueLength => 0;
        public override long UnicastPacketsReceived => 0;
        public override long UnicastPacketsSent => 0;
    }
}
