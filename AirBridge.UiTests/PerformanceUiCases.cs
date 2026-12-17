using AirBridge.App;
using AirBridge.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Result = AirBridge.App.PerformanceGuard.Result;

internal static class PerformanceUiCases
{
    internal static async Task RunAsync()
    {
        var session = new OfflineSession();
        var calls = new Queue<GuardCall>();
        bool journal = false;
        var window = new MainWindow(false, false, session)
        {
            HasPerformanceJournal = () => journal,
            RunPerformance = (restoreOnly, progress, token, desktop) =>
            {
                var call = new GuardCall(restoreOnly, progress, token, desktop);
                calls.Enqueue(call);
                return call.Done.Task;
            }
        };
        var toggle = window.PerformanceSwitch;
        bool Warning() => window.RecoveryWarning.Visibility == Visibility.Visible;

        void Switch(bool on)
        {
            Check(toggle.IsEnabled && toggle.IsChecked == !on, "Schalter bedienbar");
            toggle.IsChecked = on;
            Click(toggle);
        }

        GuardCall Enable(bool restoreOnly = false)
        {
            Switch(true);
            Check(calls.Count == 1, "Genau ein sofortiger Wächteraufruf pro Klick");
            var call = calls.Dequeue();
            Check(call.RestoreOnly == restoreOnly && !call.Stop.IsCancellationRequested,
                restoreOnly ? "Nur Rücknahme angefordert" : "Leistungsmodus sofort angefordert");
            if (restoreOnly) Check(!toggle.IsEnabled && toggle.IsChecked == false && !Warning(),
                "Während der Rücknahme ist der Schalter aus und gesperrt");
            else Check(toggle.IsChecked == true && !Warning(), "Aktivierung ohne Rücknahmewarnung");
            return call;
        }

        async Task WaitForOffAsync(bool warning = false)
        {
            // Der simulierte Wächter liefert sein Ergebnis direkt an den WPF-Dispatcher.
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(calls.Count == 0 && toggle.IsEnabled && toggle.IsChecked == false &&
                  Warning() == warning, "Schalter wieder frei, kein unerwarteter Folgestart");
        }

        async Task RoundTripAsync()
        {
            var call = Enable();
            Check(!call.Desktop && !window.DesktopProfile.IsEnabled, "Standardprofil bleibt bei laufendem Wächter fest");
            call.Progress.Report(new(2, 1, false, false));
            await Dispatcher.Yield(DispatcherPriority.Background);
            Check(toggle.IsChecked == true && !Warning() && window.PerformanceInfo.Text.Contains('2'),
                "Laufende Optimierung meldet Zähler ohne Warnung");
            Switch(false);
            Check(call.Stop.IsCancellationRequested && !toggle.IsEnabled && !Warning(),
                "Ausschalten fordert Rücknahme an");
            call.Done.SetResult(Result.Restored);
            await WaitForOffAsync();
        }

        async Task CheckPlanReasonsAsync()
        {
            var menu = new TrayMenu(new StartupSettings(new StartupCases.MemoryStore(), () => @"C:\Test\AirBridge.Quest3.exe"));
            var call = Enable();
            void CheckHint(string expected)
            {
                window.PopulateQuickMenu(menu);
                Check(!Warning() && window.PerformanceInfo.Text == expected &&
                      (string)menu.Performance.ToolTip == expected &&
                      AutomationProperties.GetHelpText(menu.Performance) == expected,
                    "Energieplan im Fenster und im Kurzmenü, ohne Rücknahmewarnung");
            }

            try
            {
                // Auch wenn sich nur der Grund ändert, muss die Anzeige nachziehen.
                foreach (var (reason, de, en) in new[]
                {
                    (PowerPlanReason.Unknown, "Energieplan unverändert", "Power plan unchanged"),
                    (PowerPlanReason.NoAcConfirmed, "Netzstrom nicht bestätigt", "AC power not confirmed"),
                    (PowerPlanReason.NoEligiblePlan, "Kein passender Energieplan", "No suitable power plan"),
                    (PowerPlanReason.ChangedExternally, "Energieplan extern geändert", "Power plan changed externally"),
                    (PowerPlanReason.Failed, "Fehler beim Energieplan", "Power plan error")
                })
                {
                    bool limited = reason == PowerPlanReason.Failed;
                    call.Progress.Report(new(2, 1, false, limited, reason));
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    CheckHint("Priorität erhöht: 2 · gesenkt: 1 · " + de + (limited ? " · teilweise eingeschränkt" : ""));
                    window.SetLanguage(true);
                    CheckHint("Raised: 2 · lowered: 1 · " + en + (limited ? " · partially limited" : ""));
                    window.SetLanguage(false);
                }
                call.Progress.Report(new(2, 1, true, false));
                await Dispatcher.Yield(DispatcherPriority.Background);
                CheckHint("Priorität erhöht: 2 · gesenkt: 1 · Ultimative Leistung");
                Check(!call.Stop.IsCancellationRequested && calls.Count == 0, "Planmeldung ohne Wächterneustart");
                Switch(false);
                call.Done.SetResult(Result.Restored);
                await WaitForOffAsync();
                CheckHint((string)window.FindResource("UiPerfHint"));
            }
            finally { menu.Finish(); }
        }

        window.SsidBox.Text = "Quest-Test";
        window.PasswordBox.Password = new string('x', 20);
        Click(window.DiagnoseButton);
        Click(window.MenuButton);
        await RoundTripAsync();
        var desktop = window.DesktopProfile;
        Check(desktop.IsChecked == false && desktop.IsEnabled, "Arbeitsprofil ist optional");
        AssistiveInput.Toggle(desktop);
        foreach (bool english in new[] { true, false })
        {
            window.SetLanguage(english);
            var hint = (string)window.FindResource("UiDesktopHint");
            Check(desktop.IsChecked == true && calls.Count == 0 && window.PerformanceInfo.Text == hint &&
                  (string)toggle.ToolTip == hint, "Profilwahl und Sprachwechsel ohne Systemänderung");
        }
        window.RunQuickAction(TrayMenu.Action.Performance);
        var work = calls.Dequeue();
        Check(work.Desktop && !work.RestoreOnly && !desktop.IsEnabled, "Kurzmenü beachtet Arbeitsprofil");
        work.Progress.Report(new(1, 0, false, false));
        await Dispatcher.Yield(DispatcherPriority.Background);
        Check(window.PerformanceInfo.Text.StartsWith("Desktop · Priorität erhöht: 1"), "Aktives Arbeitsprofil");
        Switch(false);
        Check(!desktop.IsEnabled && work.Stop.IsCancellationRequested, "Kein Wechsel während der Rücknahme");
        work.Done.SetResult(Result.Restored);
        await WaitForOffAsync();
        Check(desktop.IsEnabled && desktop.IsChecked == true, "Arbeitsprofil bleibt bis zum Schließen wählbar");
        var again = Enable();
        Check(again.Desktop, "Zweiter Start verwendet dasselbe Arbeitsprofil");
        Switch(false);
        again.Done.SetResult(Result.Restored);
        await WaitForOffAsync();
        AssistiveInput.Toggle(desktop);
        Check(desktop.IsChecked == false && calls.Count == 0, "Rückkehr zum Standardprofil");
        Check(session.Starts == 0 && session.Stops == 0, "Leistungsmodus vor dem ersten WLAN-Start");
        AssistiveInput.Toggle(toggle);
        var accessible = calls.Dequeue();
        Check(toggle.IsChecked == true && !accessible.RestoreOnly && !accessible.Stop.IsCancellationRequested,
            "Bedienhilfe startet den Wächter");
        AssistiveInput.Toggle(toggle);
        Check(accessible.Stop.IsCancellationRequested && !toggle.IsEnabled, "Bedienhilfe beendet den Wächter");
        accessible.Done.SetResult(Result.Restored);
        await WaitForOffAsync();
        window.RunQuickAction(TrayMenu.Action.Performance);
        var quick = calls.Dequeue();
        Check(toggle.IsChecked == true && !quick.RestoreOnly, "Kurzmenü aktiviert sofort");
        window.RunQuickAction(TrayMenu.Action.Performance);
        Check(quick.Stop.IsCancellationRequested, "Kurzmenü fordert Rücknahme an");
        quick.Done.SetResult(Result.Restored);
        await WaitForOffAsync();

        Click(window.MenuCloseButton);
        Click(window.StartButton);
        Check(session.Starts == 1 && window.StopButton.IsEnabled, "Simulierte aktive WLAN-Sitzung");
        Click(window.MenuButton);
        await CheckPlanReasonsAsync();
        await RoundTripAsync();

        // Ein Startfehler ohne offene Änderungen darf den nächsten Versuch nicht sperren.
        var unavailable = Enable();
        unavailable.Done.SetResult(Result.Unavailable);
        await WaitForOffAsync();
        var failed = Enable();
        failed.Done.SetException(new InvalidOperationException("Simulierter Wächterfehler"));
        await WaitForOffAsync();

        var lost = Enable();
        journal = true;
        lost.Done.SetResult(Result.Unavailable);
        await WaitForOffAsync(warning: true);
        var repair = Enable(restoreOnly: true);
        journal = false;
        repair.Done.SetResult(Result.Restored);
        await WaitForOffAsync();

        var pending = Enable();
        Switch(false);
        Check(pending.Stop.IsCancellationRequested, "Rücknahme beim Ausschalten");
        journal = true;
        pending.Done.SetResult(Result.RestorePending);
        await WaitForOffAsync(warning: true);
        Check(window.RecoveryWarning.Foreground.ToString() == "#FFFFB887", "Offene Rücknahme orange markiert");
        foreach (bool english in new[] { true, false })
        {
            window.SetLanguage(english);
            var hint = (string)window.FindResource("UiPerfRetry");
            Check(Warning() && window.RecoveryWarning.Text == hint && window.PerformanceInfo.Text == hint &&
                  (string)toggle.ToolTip == hint, "Offene Rücknahme im Sprachwechsel");
        }
        var recovery = Enable(restoreOnly: true);
        // Ein zweiter, bereits eingereihter Klick darf keine parallele Anpassung auslösen.
        toggle.IsChecked = true;
        Click(toggle);
        window.SetLanguage(true);
        Check(calls.Count == 0 && !toggle.IsEnabled && toggle.IsChecked == false && !recovery.Stop.IsCancellationRequested,
            "Doppelklick und Sprachwechsel lassen genau eine Rücknahme laufen");
        journal = false;
        recovery.Done.SetResult(Result.Restored);
        await WaitForOffAsync();
        Check((string)toggle.ToolTip == (string)window.FindResource("UiPerfHint"), "Normaler Hinweis nach Rücknahme");

        var stop = Enable();
        Click(window.MenuCloseButton);
        Click(window.StopButton);
        Check(session.Stops == 1 && stop.Stop.IsCancellationRequested, "WLAN-Stopp beendet Leistungsmodus");
        stop.Done.SetResult(Result.Restored);
        await WaitForOffAsync();

        Click(window.StartButton);
        Click(window.MenuButton);
        var sleep = Enable();
        window.SuspendSession();
        Check(sleep.Stop.IsCancellationRequested && !toggle.IsEnabled && toggle.IsChecked == false,
            "Standby beendet Leistungsmodus");
        sleep.Done.SetResult(Result.Restored);
        await window.ResumeSessionAsync();
        await WaitForOffAsync();
        Check(session.Starts == 2 && session.Stops == 1 && session.Interruptions == 1 &&
              window.StartButton.IsEnabled, "Kein automatischer Neustart nach Standby");

        // Beim Schließen darf die laufende Rücknahme weder abgebrochen noch doppelt gestartet werden.
        if (window.MenuOverlay.Visibility != Visibility.Visible) Click(window.MenuButton);
        var interrupted = Enable();
        Switch(false);
        journal = true;
        interrupted.Done.SetResult(Result.Unavailable);
        await WaitForOffAsync(warning: true);
        var closing = Enable(restoreOnly: true);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Close();
        await Dispatcher.Yield(DispatcherPriority.Background);
        bool waited = !closed.Task.IsCompleted && !closing.Stop.IsCancellationRequested;
        journal = false;
        closing.Done.SetResult(Result.Restored);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Check(waited && calls.Count == 0 && session.Stops == 1, "Schließen wartet auf die eine Rücknahme");
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("WPF-Leistungsmodus: " + step);
    }

    private sealed record GuardCall(bool RestoreOnly, IProgress<PerformanceGuard.Snapshot> Progress, CancellationToken Stop, bool Desktop)
    {
        internal TaskCompletionSource<Result> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class OfflineSession : IBridgeSession
    {
        private static readonly BridgeStatus Ready = new("Bereit zum Start", "", "DWA-F18", "Test",
            "Test", "Test", "Windows", "OK", true, false);
        private static readonly BridgeStatus Active = Ready with
        {
            State = "Air Bridge aktiv", CanStart = false, CanStop = true, WifiActive = true, MonitorActive = true
        };
        internal int Starts, Stops, Interruptions;
        public Task<BridgeStatus> DiagnoseAsync() => Task.FromResult(Ready);
        public Task<BridgeStatus> StartAsync(string ssid, string password, CancellationToken cancel)
        {
            Starts++;
            return Task.FromResult(Active);
        }
        public Task<BridgeStatus> StopAsync() { Stops++; return Task.FromResult(Ready); }
        public void CancelActiveCheck() { }
        public void InterruptForSleep() => Interruptions++;
        public Task<bool?> HasActiveSenderAsync() => Task.FromResult<bool?>(true);
        public Task<BridgeStatus> CheckActiveSessionAsync() => Task.FromResult(Active);
        public string? ReadTraffic() => null;
        public TrafficHistory? ReadHistory() => null;
        public Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token) =>
            throw new NotSupportedException();
    }
}
