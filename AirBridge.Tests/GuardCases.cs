using AirBridge.App;
using AirBridge.Core;
using System.Diagnostics;

// Testläufer → Testfenster ohne GUI → echter Wächter mit simulierten Einstellungen.
internal static class GuardCases
{
    private const string TestId = "QUEST_AIR_BRIDGE_GUARD_TEST";
    private const string TestMode = "QUEST_AIR_BRIDGE_GUARD_CASE";
    private const int CrashCode = 37;

    internal static void Run()
    {
        foreach (var mode in new[] { "cancel", "stop", "async-stop", "crash", "crash-save", "retry",
                     "restore", "blocked", "restore-blocked", "unavailable",
                     "desktop-stop", "desktop-crash", "desktop-restore" })
        {
            var id = Guid.NewGuid();
            using var verified = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(id));
            var info = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, CreateNoWindow = true
            };
            info.ArgumentList.Add("--guard-test-owner");
            // Nur die beiden Testprozesse erhalten diese Kennung.
            info.Environment[TestId] = id.ToString("N");
            info.Environment[TestMode] = mode;
            using var owner = Process.Start(info) ?? throw new IOException();
            bool crash = mode is "crash" or "crash-save" or "desktop-crash";
            if (!owner.WaitForExit(20_000) || owner.ExitCode != (crash ? CrashCode : 0))
                throw new InvalidOperationException($"Wächtertest: Elternprozess {mode}");
            if (mode == "cancel" ? verified.WaitOne(0) : !verified.WaitOne(10_000))
                throw new InvalidOperationException($"Wächtertest: Rücknahme {mode}");
        }
    }

    private static string EventName(Guid id) => $@"Local\QuestAirBridge.Test.{id:N}";

    internal static bool TryRunChild(string[] args, out int guardCode)
    {
        guardCode = 1;
        if (args.Length == 0 || args[0] is not ("--guard-test-owner" or "--session-guard")) return false;
        if (!Guid.TryParseExact(Environment.GetEnvironmentVariable(TestId), "N", out var id)) return true;
        var mode = Environment.GetEnvironmentVariable(TestMode);
        if (mode is null) return true;
        using var verified = EventWaitHandle.OpenExisting(EventName(id));
        if (args is ["--guard-test-owner"])
        {
            guardCode = RunOwner(mode, id);
        }
        else if (args is ["--session-guard", var pid, var birth] &&
                 int.TryParse(pid, out var owner) && long.TryParse(birth, out var started))
        {
            // Im asynchronen WPF-Pfad fehlt die Bestätigung des Netzbetriebs.
            // Nur die beiden simulierten Prozessprioritäten dürfen sich ändern.
            bool noAc = mode == "async-stop";
            bool desktopTest = mode.StartsWith("desktop-", StringComparison.Ordinal);
            var fake = desktopTest ? PerformanceCases.DesktopSystem() : new PerformanceCases.FakeSystem { OnAc = !noAc };
            var originalPlan = fake.Active;
            var originalProcesses = fake.Running.ToArray();
            bool exitedDuringSave = false;
            if (mode == "crash-save")
            {
                // Der Plan ist aktiv, die erste Prioritätsänderung erst vorgemerkt.
                // Den Abbruch exakt hier auslösen, ohne vom Scheduler abzuhängen.
                fake.AfterSave = () =>
                {
                    if (fake.Log is not { Processes.Length: 1 }) return;
                    fake.AfterSave = null;
                    using var parent = Process.GetProcessById(owner);
                    using var saved = EventWaitHandle.OpenExisting(EventName(id) + ".Saved");
                    saved.Set();
                    exitedDuringSave = parent.WaitForExit(10_000);
                };
            }
            // Bei reiner Rücknahme stammt das Journal von einer unterbrochenen Sitzung.
            if (mode is "restore" or "restore-blocked" or "desktop-restore") new PerformanceTuning(fake).Refresh();
            fake.PlanRestoreFailures = mode switch
            {
                "retry" or "restore" => 1,
                "blocked" or "restore-blocked" => 2,
                _ => 0
            };
            guardCode = PerformanceGuard.Watch(owner, started, desktop =>
            {
                if (mode == "unavailable" || desktop != (desktopTest && mode != "desktop-restore"))
                    throw new InvalidOperationException("Simulierter Startfehler oder falsches Leistungsprofil");
                fake.Desktop = desktop;
                return new PerformanceTuning(fake);
            });
            if (mode == "unavailable")
            {
                if (guardCode == 1 && fake.Edits == 0 && fake.Log is null) verified.Set();
                return true;
            }
            if (mode == "crash-save" && !exitedDuringSave) return true;
            int expectedEdits = desktopTest ? 8 : mode == "crash-save" ? 2 : noAc ? 4 : 6;
            // Nach zwei Fehlschlägen muss nur der ursprüngliche Plan im Journal bleiben.
            var expected = mode is "blocked" or "restore-blocked"
                ? guardCode == 3 && fake.Edits == 5 && fake.Log is { Processes.Length: 0, Power: { } plan } &&
                  plan.Before == originalPlan && fake.Active == plan.After
                : guardCode == 0 && fake.Edits == expectedEdits && fake.Log is null && fake.Active == originalPlan;
            bool planVerified = noAc ? fake.Selections == 0 && fake.PlanRestoreAttempts == 0
                                     : fake.PlanRestoreAttempts == (fake.PlanRestoreFailures == 0 ? 1 : 2);
            if (expected && planVerified &&
                originalProcesses.All(pair => fake.Running[pair.Key] == pair.Value))
                verified.Set();
        }
        return true;
    }

    private static int RunOwner(string mode, Guid id)
    {
        using var saved = mode == "crash-save"
            ? new EventWaitHandle(false, EventResetMode.ManualReset, EventName(id) + ".Saved") : null;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        if (mode == "cancel") stop.Cancel();
        var report = new SessionReport(mode, stop);
        bool restoreOnly = mode is "restore" or "restore-blocked" or "desktop-restore";
        // Derselbe Elternpfad wie in WPF. Der Stopp erfolgt auch einmal asynchron
        // über Progress, während RunAsync auf die nächste Pipe-Zeile wartet.
        var task = mode is "async-stop" or "crash-save"
            ? Task.Run(() => PerformanceGuard.RunAsync(false,
                new Progress<PerformanceGuard.Snapshot>(report.Report), stop.Token))
            : PerformanceGuard.RunAsync(restoreOnly, report, stop.Token, desktop: mode.StartsWith("desktop-", StringComparison.Ordinal));
        if (saved?.WaitOne(10_000) == true) Environment.Exit(CrashCode);
        if (mode == "cancel" && !task.IsCompletedSuccessfully) return 2;
        var result = task.GetAwaiter().GetResult();
        var expected = mode switch
        {
            "blocked" or "restore-blocked" => PerformanceGuard.Result.RestorePending,
            "unavailable" => PerformanceGuard.Result.Unavailable,
            _ => PerformanceGuard.Result.Restored
        };
        int expectedReports = restoreOnly || mode is "cancel" or "unavailable" ? 0 : 1;
        return result == expected && report.Count == expectedReports ? 0 : 3;
    }

    private sealed class SessionReport(string mode, CancellationTokenSource stop)
        : IProgress<PerformanceGuard.Snapshot>
    {
        internal int Count { get; private set; }

        public void Report(PerformanceGuard.Snapshot snapshot)
        {
            var expected = mode switch
            {
                "async-stop" => new PerformanceGuard.Snapshot(1, 1, false, false, PowerPlanReason.NoAcConfirmed),
                "desktop-stop" or "desktop-crash" => new PerformanceGuard.Snapshot(3, 0, true, false),
                _ => new PerformanceGuard.Snapshot(1, 1, true, false)
            };
            if (snapshot != expected)
                throw new InvalidOperationException("Unerwarteter Leistungsstatus im Test");
            Count++;
            // Nur der eigens gestartete Test-Elternprozess endet ohne Cancel oder Dispose.
            if (mode is "crash" or "desktop-crash") Environment.Exit(CrashCode);
            stop.Cancel();
        }
    }
}
