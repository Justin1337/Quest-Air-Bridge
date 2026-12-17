using System.Diagnostics;
using PowerPlanReason = AirBridge.Core.PowerPlanReason;
using Tuning = AirBridge.Core.PerformanceTuning;

// Alle Windows-Zugriffe einschließlich Journal werden im Speicher simuliert.
public static class PerformanceCases
{
    private static readonly Guid Original = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Ultimate = new("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Manual = new("33333333-3333-4333-8333-333333333333");
    private const ProcessPriorityClass Normal = ProcessPriorityClass.Normal;
    private const ProcessPriorityClass Up = ProcessPriorityClass.AboveNormal;
    private const ProcessPriorityClass Down = ProcessPriorityClass.BelowNormal;

    public static void Run()
    {
        Require(Tuning.Classify("vrserver", false, null, false) == Up &&
                Tuning.Classify("steamwebhelper", false, null, false) == Down &&
                Tuning.Classify("steamwebhelper", true, null, false) == null &&
                Tuning.Classify("game", true, @"D:\steamapps\common\demo\game.exe", false) == Up &&
                Tuning.Classify("game", false, @"D:\steamapps\common\demo\game.exe", false) == null &&
                Tuning.Classify("service", true, @"C:\Windows\service.exe", false) == null,
            "Prozessauswahl");
        DesktopProfile();
        FocusChanges();
        FocusRecovery();
        StopWhileSaving();
        RecoverAfterClockChange();
        BatchRecovery();
        RecoveryFailures();
        IdleWithoutPlan();
        PlanChangedBeforeWrite();
        var fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            tuning.Refresh();
            Require(tuning.UltimateActive && tuning.PlanReason == PowerPlanReason.Unknown &&
                    tuning.BoostedCount == 1 && tuning.LoweredCount == 1 &&
                    fake.Selections == 1 && fake.Edits == 3 && !tuning.HadErrors, "Anwendung");
            Require(fake.Log is { Processes.Length: 2, Power.Before: var before } && before == Original,
                "Sicherungswerte");
        }
        Require(fake.Active == Original && fake.Log == null && fake.Running[10].Priority == Normal &&
                fake.Running[20].Priority == Normal, "Wiederherstellung");

        fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            fake.Active = Manual;
            fake.Running[10] = fake.Running[10] with { Priority = Normal };
            fake.Running[20] = fake.Running[20] with { Born = 999 };
            tuning.Refresh();
            tuning.Refresh();
            Require(!tuning.RestorePending && !tuning.UltimateActive &&
                    tuning.PlanReason == PowerPlanReason.ChangedExternally, "Fremdänderungen erkannt");
        }
        Require(fake.Active == Manual && fake.Edits == 3 && fake.Running[20].Priority == Down, "PID-Wechsel");

        fake = new FakeSystem { OnAc = false };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(fake.Selections == 0 && fake.Active == Original, "Akkubetrieb");
        }

        fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            fake.OnAc = false;
            tuning.Refresh();
            Require(fake.Active == Original && !tuning.UltimateActive &&
                    tuning.PlanReason == PowerPlanReason.NoAcConfirmed, "Netzteil entfernt");
        }

        fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            fake.OnAc = false;
            fake.FailRestore = true;
            tuning.Refresh();
            Require(fake.Log?.Power?.Before == Original && tuning.PlanReason == PowerPlanReason.Failed,
                "Fehlgeschlagener Akkuwechsel bleibt gesichert");
            fake.OnAc = true;
            fake.FailRestore = false;
            tuning.Refresh();
            Require(fake.Active == Original, "Rückkehr ans Netz nach fehlgeschlagenem Akkuwechsel");
        }

        fake = new FakeSystem();
        new Tuning(fake).Refresh();
        fake.PlanRenamed = true;
        using (var recovery = new Tuning(fake))
        {
            recovery.RestoreStale();
            Require(fake.Running[10].Priority == Normal && fake.Log is { Processes.Length: 0, Power: not null },
                "Prozesse bei verändertem Plan wiederhergestellt");
            fake.Active = Manual;
        }
        Require(fake.Log == null && fake.Active == Manual, "Manuell gewählter Plan bleibt erhalten");

        fake = new FakeSystem { Active = Ultimate };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(tuning.UltimateActive && fake.Log?.Power == null, "Bereits aktiven Plan behalten");
        }
        Require(fake.Active == Ultimate, "Vorhandenen Leistungsplan beibehalten");

        fake = new FakeSystem { FailSave = true };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(tuning.HadErrors && fake.Edits == 0, "Ohne Journal keine Änderungen");
        }

        fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            var saved = fake.Log;
            fake.FailSave = true;
            fake.Running[10] = fake.Running[10] with { Born = 999, Priority = Normal };
            tuning.Refresh();
            Require(tuning.Finished && tuning.HadErrors && tuning.RestorePending &&
                    !tuning.UltimateActive && fake.Active == Original && fake.Running[20].Priority == Normal &&
                    saved is not null && ReferenceEquals(saved, fake.Log), "Schreibfehler nach aktiver Sitzung");
            fake.OnAc = false;
            fake.FailSave = false;
            tuning.Refresh();
            Require(fake.Active == Original && fake.Edits == 5 && fake.Running[10].Priority == Normal,
                "Keine neuen Änderungen nach Schreibfehler und Akkuwechsel");
        }
        Require(fake.Log == null && fake.PlanRestoreAttempts == 1, "Journal nach Rücknahme bereinigen");

        fake = new FakeSystem();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            fake.FailSave = true;
            fake.OnAc = false;
            fake.PlanRestoreFailures = 1;
            fake.Running[40] = new(40, 1000, Normal, Up);
            tuning.Refresh();
            Require(tuning.Finished && tuning.RestorePending && fake.Active == Original &&
                    fake.PlanRestoreAttempts == 2 && fake.Running[40].Priority == Normal &&
                    fake.Running[10].Priority == Normal && fake.Running[20].Priority == Normal,
                "Akkuwechsel und Schreibfehler beim Hinzufügen eines Prozesses");
            fake.FailSave = false;
        }
        Require(fake.Log == null && fake.Edits == 6, "Keine ungesicherte Prioritätsänderung");

        fake = new FakeSystem();
        new Tuning(fake).Refresh(); // Ausfall des Wächters vor Dispose simulieren.
        fake.FailRestore = true;
        var retry = new Tuning(fake);
        retry.RestoreStale();
        Require(retry.HadErrors && retry.RestorePending && fake.Log != null, "Fehlgeschlagener Rückbau");
        fake.FailRestore = false;
        retry.Dispose();
        retry.Dispose();
        Require(!retry.RestorePending && fake.Log == null && fake.Active == Original, "Rückbau wiederholen");

        fake = new FakeSystem { Log = new(1, null, [new(10, 123, Normal, ProcessPriorityClass.RealTime)]) };
        using (var invalid = new Tuning(fake))
        {
            invalid.Refresh();
            Require(invalid.RestorePending && invalid.HadErrors && fake.Edits == 0, "Ungültiges Journal");
        }
    }

    private static void StopWhileSaving()
    {
        // Stopp vor dem ersten Eingriff oder während einer der drei Sicherungen.
        for (int stopAt = 0; stopAt <= 3; stopAt++)
        {
            var fake = new FakeSystem();
            using var tuning = new Tuning(fake);
            bool stop = stopAt == 0;
            fake.AfterSave = () =>
            {
                if (fake.SavesAfterEdits.Count != stopAt) return;
                stop = true;
                if (stopAt == 2) fake.Running[10] = fake.Running[10] with { Priority = Up };
            };
            tuning.Refresh(() => stop);
            tuning.Refresh();
            Require(tuning.Finished && !tuning.RestorePending && !tuning.HadErrors &&
                    fake.Active == Original && fake.Log == null && fake.Edits == Math.Max(0, stopAt - 1) * 2 &&
                    fake.Running[10].Priority == (stopAt == 2 ? Up : Normal) && fake.Running[20].Priority == Normal,
                $"Stopp bei Sicherung {stopAt} darf eine fremde Änderung nicht übernehmen");
        }

        var lost = new FakeSystem();
        using var session = new Tuning(lost);
        session.Refresh();
        session.Refresh(() => throw new IOException());
        Require(session.Finished && session.HadErrors && !session.RestorePending &&
                lost.Active == Original && lost.Log == null && lost.Running[10].Priority == Normal,
            "Fehler der Besitzerprüfung löst ebenfalls die Rücknahme aus");
    }

    private static void RecoverAfterClockChange()
    {
        var fake = new FakeSystem();
        long later = DateTime.UtcNow.AddMinutes(10).ToFileTimeUtc();
        fake.Running[10] = fake.Running[10] with { Born = later };
        fake.Running[20] = fake.Running[20] with { Born = later };
        new Tuning(fake).Refresh();
        fake.Running[20] = fake.Running[20] with { Born = later + 1 };
        using var recovery = new Tuning(fake);
        recovery.RestoreStale();
        Require(!recovery.RestorePending && !recovery.HadErrors && fake.Log == null && fake.Active == Original &&
                fake.Running[10].Priority == Normal && fake.Running[20].Priority == Down &&
                !Tuning.Valid(new(1, null, [new(10, long.MaxValue, Normal, Up)])),
            "Nach einer Uhrkorrektur den Plan und nur dieselben Prozessinstanzen wiederherstellen");
    }

    private static void BatchRecovery()
    {
        var fake = new FakeSystem();
        fake.Running.Clear();
        for (int pid = 1; pid <= 64; pid++)
            fake.Running[pid] = new(pid, 1000 + pid, Normal, pid % 2 == 0 ? Up : Down);

        var tuning = new Tuning(fake);
        tuning.Refresh();
        // Vor jedem Eingriff einzeln sichern.
        Require(fake.Edits == 65 && fake.SavesAfterEdits.SequenceEqual(Enumerable.Range(0, 65)) &&
                fake.Log is { Processes.Length: 64, Power: not null } && fake.Active == Ultimate,
            "Einzelsicherung für Plan und 64 Prozesse");
        tuning.Refresh();
        Require(fake.CandidateScans == 1, "Bei voller Liste nur die vorhandenen Prozesse prüfen");
        // Die Hälfte ist beendet, die andere Hälfte durch neue Instanzen mit
        // gleicher PID und zufällig gleicher Priorität ersetzt.
        for (int pid = 1; pid <= 64; pid++)
        {
            if (pid % 2 == 0) fake.Running[pid] = fake.Running[pid] with { Born = 2000 + pid };
            else fake.Running.Remove(pid);
        }
        tuning.Dispose();
        Require(!tuning.RestorePending && !tuning.HadErrors && fake.Log == null &&
                fake.Edits == 66 && fake.SavesAfterEdits.Count == 66 && fake.SavesAfterEdits[^1] == 66 &&
                fake.Active == Original && fake.Running.Values.All(p => p.Priority == p.Target),
            "Beendete und ersetzte Prozesse gemeinsam mit dem Plan bereinigen");

        fake = new FakeSystem { Log = new(1, null, []) };
        using (var empty = new Tuning(fake))
        {
            empty.RestoreStale();
            Require(!empty.RestorePending && !empty.HadErrors && fake.Log == null, "Leeres Altjournal entfernen");
        }
        Require(fake.Edits == 0 && fake.SavesAfterEdits is [0], "Leeres Altjournal nur einmal bereinigen");

        fake = new FakeSystem { Log = new(1, null, []), FailSave = true };
        var pending = new Tuning(fake);
        pending.RestoreStale();
        Require(pending.RestorePending && pending.Finished && fake.Log != null, "Fehlgeschlagene Löschung sichtbar");
        fake.FailSave = false;
        pending.Dispose();
        Require(!pending.RestorePending && fake.Log == null && fake.Edits == 0, "Leeres Altjournal beim zweiten Versuch entfernt");
    }

    private static void RecoveryFailures()
    {
        var fake = new FakeSystem();
        new Tuning(fake).Refresh(); // Vorige Sitzung vor dem Abschluss unterbrochen.
        fake.UnreadablePid = 10;
        var retry = new Tuning(fake);
        retry.RestoreStale();
        Require(retry.RestorePending && retry.HadErrors && fake.Active == Original &&
                fake.Running[10].Priority == Up && fake.Running[20].Priority == Normal &&
                fake.Log is { Power: null, Processes: [{ Pid: 10, Born: 123 }] } &&
                fake.SavesAfterEdits is [0, 1, 2, 4, 5], "Lebende Instanz vor der Planrücknahme einzeln austragen");
        fake.UnreadablePid = null;
        retry.Dispose();
        Require(!retry.RestorePending && fake.Log == null && fake.Running[10].Priority == Normal &&
                fake.Edits == 6 && fake.SavesAfterEdits is [0, 1, 2, 4, 5, 6], "Nur den offenen Prozess nachholen");

        fake = new FakeSystem();
        var tuning = new Tuning(fake);
        tuning.Refresh();
        var saved = fake.Log;
        fake.Running.Clear();
        fake.FailSave = true;
        tuning.Dispose();
        Require(tuning.RestorePending && tuning.HadErrors && saved != null && ReferenceEquals(saved, fake.Log) &&
                fake.Active == Original && fake.Edits == 4, "Bei fehlgeschlagener Bereinigung bleibt das Journal intakt");
        fake.FailSave = false;
        tuning.Dispose();
        Require(!tuning.RestorePending && fake.Log == null && fake.Edits == 4,
            "Bereinigung ohne erneute Systemänderung wiederholen");
    }

    private static void PlanChangedBeforeWrite()
    {
        var fake = new FakeSystem();
        fake.Running.Clear();
        // Jemand anderes wählt zwischen Sicherung und Umstellung denselben Zielplan.
        fake.AfterSave = () => { fake.AfterSave = null; fake.Active = Ultimate; };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(tuning.UltimateActive && !tuning.RestorePending && fake.Edits == 0,
                "Externer Zielplan bereits aktiv");
        }
        Require(fake.Active == Ultimate && fake.Log is null && fake.Edits == 0,
            "Fremder Plan wurde beim Beenden zurückgesetzt");

        fake = new FakeSystem();
        fake.Running.Clear();
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            fake.OnPlanCheck = () => fake.Active = Manual;
        }
        Require(fake.Active == Manual && fake.Log is null && fake.Edits == 1 && fake.PlanRestoreAttempts == 0,
            "Externe Planwahl während der Rücknahme");
    }

    internal static void PlanDecisions()
    {
        void CheckBeforeWrite(Action<FakeSystem> interrupt, PowerPlanReason expected)
        {
            var fake = new FakeSystem();
            fake.Running.Clear();
            fake.AfterSave = () => { fake.AfterSave = null; interrupt(fake); };
            using var tuning = new Tuning(fake);
            tuning.Refresh();
            var reads = fake.PowerReads;
            fake.OnAc = true;
            for (int i = 0; i < 450; i++) tuning.Refresh();
            Require(!tuning.UltimateActive && tuning.PlanReason == expected &&
                    tuning.HadErrors == (expected == PowerPlanReason.Failed) &&
                    fake.PowerReads == reads && fake.Log is null && fake.Edits == 0,
                "Planwahl vor dem Schreiben unterbrochen, Grund " + expected);
        }
        CheckBeforeWrite(f => f.OnAc = false, PowerPlanReason.NoAcConfirmed);
        CheckBeforeWrite(f => f.Active = Manual, PowerPlanReason.ChangedExternally);
        CheckBeforeWrite(f => f.FailActiveRead = true, PowerPlanReason.Failed);
        CheckBeforeWrite(f => f.IgnorePlanWrite = true, PowerPlanReason.Failed);

        var fake = new FakeSystem { NoUltimate = true, UnreadablePid = 10 };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(tuning.HadErrors && tuning.PlanReason == PowerPlanReason.NoEligiblePlan &&
                    tuning.LoweredCount == 1, "Prozessfehler überschreibt keine Planmeldung");
        }
        fake = new FakeSystem { FailRestore = true };
        using (var tuning = new Tuning(fake))
        {
            fake.Running.Clear();
            tuning.Refresh();
            Require(tuning.HadErrors && tuning.PlanReason == PowerPlanReason.Failed &&
                    tuning.RestorePending, "Unklarer Schreibfehler bleibt bis zur Prüfung gesichert");
            fake.FailRestore = false;
            tuning.Refresh();
            Require(tuning.PlanReason == PowerPlanReason.Failed && !tuning.RestorePending &&
                    fake.Edits == 0, "Unveränderten Plan nicht als externe Wahl melden");
        }
    }

    private static void IdleWithoutPlan()
    {
        foreach (bool onAc in new[] { true, false })
        {
            var fake = new FakeSystem { OnAc = onAc, NoUltimate = onAc };
            fake.Running.Clear();
            using var tuning = new Tuning(fake);
            for (int i = 0; i < 450; i++) tuning.Refresh();
            Require(fake.Edits == 0 && fake.SavesAfterEdits.Count == 0, "Leerlauf ohne Eingriffe");
            fake.Running[40] = new(40, 1000, Normal, Up);
            tuning.Refresh();
            Require(fake.PowerReads == (onAc ? 2 : 1) && fake.Selections == (onAc ? 1 : 0) &&
                    tuning.PlanReason == (onAc ? PowerPlanReason.NoEligiblePlan : PowerPlanReason.NoAcConfirmed) &&
                    !tuning.UltimateActive && fake.Running[40].Priority == Up && fake.Edits == 1,
                "Späteren Prozess auch ohne weitere Abfragen zu Netzbetrieb und Energieplan erkennen");
        }
    }

    private static void FocusChanges()
    {
        var fake = new FakeSystem { Active = Ultimate };
        fake.Running[40] = new(40, 1000, Normal, Up); // VR-Host bleibt unabhängig vom Fokus aktiv.
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(fake.Running[10].Priority == Up && fake.Running[20].Priority == Down &&
                    fake.Running[40].Priority == Up, "Spiel im Vordergrund, WebHelper im Hintergrund");
            fake.FocusGame(false);
            tuning.Refresh();
            Require(fake.Running[10].Priority == Normal && fake.Running[20].Priority == Normal &&
                    fake.Running[40].Priority == Up && fake.Log?.Processes is [{ Pid: 40 }],
                "Fokuswechsel zum WebHelper lässt nur den VR-Host bevorzugt");
            fake.FocusGame(true);
            tuning.Refresh();
            Require(fake.Running[10].Priority == Up && fake.Running[20].Priority == Down &&
                    fake.Running[40].Priority == Up && fake.Edits == 7, "Fokuswechsel zurück zum Spiel");

            // Auch manuell gewähltes Normal respektieren, wenn im selben Takt der Fokus wechselt.
            fake.Running[10] = fake.Running[10] with { Priority = Normal };
            fake.Running[20] = fake.Running[20] with { Priority = ProcessPriorityClass.High };
            fake.FocusGame(false);
            tuning.Refresh();
            fake.FocusGame(true);
            tuning.Refresh();
            Require(fake.Edits == 7 && fake.Log?.Processes is [{ Pid: 40 }] &&
                    fake.Running[10].Priority == Normal && fake.Running[20].Priority == ProcessPriorityClass.High,
                "Manuelle Priorität über Fokuswechsel hinweg beibehalten");

            fake.Running[10] = fake.Running[10] with { Born = 2000 };
            tuning.Refresh();
            Require(fake.Running[10].Priority == Up && fake.Edits == 8,
                "Neue Spielinstanz mit gleicher PID übernimmt keine manuelle Sperre");
        }
        Require(fake.Log == null && fake.Running[40].Priority == Normal && fake.Running[10].Priority == Normal &&
                fake.Running[20].Priority == ProcessPriorityClass.High, "Rückbau nach Fokuswechsel");

        fake = new FakeSystem { Active = Ultimate, LoseFocusBeforeWrite = true };
        using (var tuning = new Tuning(fake))
        {
            tuning.Refresh();
            Require(fake.Running[10].Priority == Normal && fake.Running[20].Priority == Normal &&
                    fake.Log == null && fake.Edits == 0, "Fokuswechsel unmittelbar vor der Änderung");
            fake.FocusGame(true);
            tuning.Refresh();
            Require(fake.Running[10].Priority == Up && fake.Running[20].Priority == Down &&
                    fake.Edits == 2, "Verlorener Fokus beim Schreiben erzeugt keine manuelle Sperre");
        }
    }

    internal static void FocusPriorityOverrides()
    {
        // Erst prüfen, dann beim Schreiben prüfen, zuletzt die Rücknahme nachlesen.
        foreach (var pid in new[] { 10, 20 })
        foreach (var (changeAt, manual) in new[] { (2, Normal), (3, ProcessPriorityClass.High), (3, pid == 10 ? Up : Down) })
        {
            var fake = new FakeSystem { Active = Ultimate };
            using var tuning = new Tuning(fake);
            tuning.Refresh();
            fake.FocusGame(false);
            int reads = 0;
            fake.BeforeRead = id =>
            {
                if (id == pid && ++reads == changeAt)
                    fake.Running[pid] = fake.Running[pid] with { Priority = manual };
            };
            tuning.Refresh();
            fake.BeforeRead = null;
            Require(fake.Log == null && !tuning.HadErrors && fake.Running[pid].Priority == manual,
                "Fremde Prioritätswahl darf die Rücknahme der anderen Instanz nicht blockieren");

            // Auch manuell erneut gewählte Zielwerte gehören nicht mehr der App.
            fake.Running[pid] = fake.Running[pid] with { Priority = Normal };
            fake.FocusGame(true);
            tuning.Refresh();
            int other = pid == 10 ? 20 : 10;
            Require(fake.Running[pid].Priority == Normal && fake.Log?.Processes is [{ Pid: var tracked }] &&
                    tracked == other && fake.Running[other].Priority == fake.Running[other].Target,
                $"Manuelle Wahl bleibt beim erneuten Fokus erhalten (PID {pid}, Lesung {changeAt})");
            fake.Running[pid] = fake.Running[pid] with { Born = 5000 };
            tuning.Refresh();
            Require(fake.Running[pid].Priority == fake.Running[pid].Target,
                "Die manuelle Wahl gilt ausschließlich für die bisherige Instanz");
            tuning.Dispose();
            Require(fake.Log == null && fake.Running[pid].Priority == Normal && fake.Running[other].Priority == Normal,
                "Stopp nach Prozesswechsel stellt die eigenen Werte wieder her");
        }

        var ending = new FakeSystem { Active = Ultimate };
        var closing = new Tuning(ending);
        closing.Refresh();
        int checks = 0;
        ending.BeforeRead = id => { if (id == 10) checks++; };
        closing.Dispose();
        Require(checks == 2 && !closing.RestorePending && ending.Log == null &&
                ending.Running[10].Priority == Normal, "Keine doppelte Kontrolle nach bestätigter Rücknahme beim Stopp");

        var lostAccess = new FakeSystem { Active = Ultimate };
        using (var afterWrite = new Tuning(lostAccess))
        {
            afterWrite.Refresh();
            lostAccess.FocusGame(false);
            int calls = 0;
            lostAccess.BeforeRead = pid =>
            {
                if (pid == 10 && ++calls == 3) throw new IOException();
            };
            afterWrite.Refresh();
            Require(afterWrite.HadErrors && !afterWrite.RestorePending && lostAccess.Log == null &&
                    lostAccess.Running[10].Priority == Normal,
                "Später Lesefehler öffnet eine bereits bestätigte Rücknahme nicht wieder");
        }

        var retry = new FakeSystem { Active = Ultimate };
        using var session = new Tuning(retry);
        session.Refresh();
        retry.FocusGame(false);
        retry.IgnorePriorityRestore = true;
        session.Refresh();
        Require(session.HadErrors && retry.Log is { Processes.Length: 2 },
            "Abgelehnte Rücknahme mit unveränderten Werten bleibt offen");
        retry.IgnorePriorityRestore = false;
        session.Refresh();
        Require(!session.RestorePending && retry.Log == null, "Ausstehende Rücknahme nachholen");
        retry.FocusGame(true);
        session.Refresh();
        Require(session.BoostedCount == 1 && session.LoweredCount == 1,
            "Fehlgeschlagener Schreibversuch allein ist keine manuelle Wahl");
    }

    private static void FocusRecovery()
    {
        var fake = new FakeSystem { Active = Ultimate };
        using var tuning = new Tuning(fake);
        tuning.Refresh();
        fake.FocusGame(false);
        fake.FailRestore = true;
        tuning.Refresh();
        Require(tuning.HadErrors && fake.Log is { Processes.Length: 2 } &&
                fake.Running[10].Priority == Up && fake.Running[20].Priority == Down,
            "Fehlgeschlagene Rücknahme nach Fokusverlust bleibt gesichert");

        fake.FailRestore = false;
        fake.UnreadablePid = 10;
        tuning.Refresh();
        Require(fake.Log?.Processes is [{ Pid: 10, Born: 123 }] && fake.Running[10].Priority == Up &&
                fake.Running[20].Priority == Normal, "Unlesbares Spiel blockiert die WebHelper-Rücknahme nicht");
        fake.UnreadablePid = null;
        tuning.Refresh();
        Require(!tuning.RestorePending && fake.Log == null && fake.Running[10].Priority == Normal,
            "Rücknahme nach erneut lesbarer Prozesszuordnung");
    }

    internal static FakeSystem DesktopSystem()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var fake = new FakeSystem { Desktop = true, Front = 10 };
        fake.Running.Clear();
        void Add(int pid, string file, ProcessPriorityClass priority = Normal)
        {
            fake.Paths[pid] = Path.Combine(root, file);
            fake.Running[pid] = new(pid, 1000 + pid, priority, pid == 20 ? Down : Up);
        }
        const string meta = @"Meta Horizon\Support\oculus-remote-desktop\RemoteDesktopCompanion.exe";
        const string link = @"WindowsApps\Microsoft.MixedRealityLink_26.12010.11111.0_x64__8wekyb3d8bbwe\Platform\MrBackgroundHost.exe";
        const string streamer = @"Virtual Desktop Streamer\VirtualDesktop.Streamer.exe";
        Add(10, @"Steam\steamapps\common\demo\game.exe");
        Add(20, @"Steam\bin\steamwebhelper.exe");
        Add(30, @"Steam\steam.exe");
        Add(40, link);
        Add(50, meta);
        Add(60, streamer);
        Add(70, meta, ProcessPriorityClass.High);
        Add(80, link, Down);
        Add(90, streamer, Up);
        return fake;
    }

    private static void DesktopProfile()
    {
        var fake = DesktopSystem();
        var link = fake.Paths[40];
        var meta = fake.Paths[50];
        var streamer = fake.Paths[60];
        Require(Tuning.IsListed("mrbackgroundhost", true) && Tuning.IsListed("RemoteDesktopCompanion", true) &&
                Tuning.IsListed("VirtualDesktop.Streamer", true) && !Tuning.IsListed("steam", true) &&
                !Tuning.IsListed("steamwebhelper", true) && !Tuning.IsListed("MrBackgroundHost"),
            "Vorauswahl für den Arbeitsplatz");
        bool Allowed(string path) => Tuning.Classify(Path.GetFileNameWithoutExtension(path), true, path,
            restore: false, desktop: true) == Up;
        Require(Allowed(link.Replace("26.12010.11111.0", "27.1.2.3")) &&
                Allowed(meta.ToLowerInvariant()) && Allowed(streamer), "Installierte Desktop-Programme");
        foreach (var path in new[] {
            link.Replace("26.12010.11111.0", "27.1.2"), link.Replace("26.12010", "26.99999"),
            link.Replace("26.12010", "26.+12010"), link.Replace("8wekyb3d8bbwe", "other"),
            link.Replace("_x64__", "_x86__"), link.Replace("Platform", "Other"),
            meta.Replace("Meta Horizon", "Other"), meta + ".com", @"D:\Temp\RemoteDesktopCompanion.exe",
            streamer.Replace("Virtual Desktop Streamer", "Copy"), fake.Paths[10], fake.Paths[20], fake.Paths[30] })
            Require(!Allowed(path), "Fremder Installationsort oder Spieleprozess im Arbeitsprofil");

        var original = fake.Running.ToArray();
        using (var desktop = new Tuning(fake))
        {
            desktop.Refresh();
            fake.Front = 20;
            desktop.Refresh();
            Require(desktop.BoostedCount == 3 && desktop.LoweredCount == 0 && desktop.UltimateActive &&
                    !desktop.HadErrors && fake.Edits == 4 && fake.Log!.Processes.Select(c => c.Pid)
                        .Order().SequenceEqual(new[] { 40, 50, 60 }), "Fokuswechsel im Arbeitsprofil");
            Require(original.All(p => fake.Running[p.Key].Priority ==
                (p.Key is 40 or 50 or 60 ? Up : p.Value.Priority)), "Abweichende Priorität verändert");
            fake.Running[40] = fake.Running[40] with { Priority = ProcessPriorityClass.High };
            desktop.Refresh();
            Require(desktop.BoostedCount == 2, "Manuelle Wahl während der Sitzung");
        }
        Require(fake.Log == null && fake.Active == Original && fake.Running[40].Priority == ProcessPriorityClass.High &&
                fake.Running[50].Priority == Normal && fake.Running[60].Priority == Normal,
            "Rücknahme respektiert manuelle Priorität");

        // Abbruch ohne Dispose. Ein Neustart im anderen Profil muss alle
        // gesicherten Werte zurücknehmen, bevor er neue Änderungen vornehmen darf.
        foreach (bool desktop in new[] { true, false })
        {
            fake = DesktopSystem();
            fake.Desktop = desktop;
            new Tuning(fake).Refresh();
            var expected = desktop ? new[] { 40, 50, 60 } : new[] { 10, 20, 30, 60 };
            Require(fake.Log!.Processes.Select(c => c.Pid).Order().SequenceEqual(expected),
                "Unabhängige Auswahl beider Profile");
            fake.Desktop = !desktop;
            fake.Front = 20;
            using var next = new Tuning(fake);
            next.RestoreStale();
            Require(!next.RestorePending && !next.HadErrors && fake.Active == Original && fake.Log == null &&
                original.All(p => fake.Running[p.Key] == p.Value), "Rücknahme nach Profilwechsel und Abbruch");
        }
    }

    private static void Require(bool ok, string step)
    {
        if (!ok) throw new InvalidOperationException("Leistungsmodus: " + step);
    }

    internal sealed class FakeSystem : Tuning.ISystem
    {
        private Guid _active = Original;
        private bool _onAc = true;
        public Guid Active
        {
            get { PowerReads++; return FailActiveRead ? throw new IOException() : _active; }
            set => _active = value;
        }
        public bool OnAc { get { PowerReads++; return _onAc; } set => _onAc = value; }
        internal int PowerReads, CandidateScans;
        internal bool NoUltimate, FailActiveRead, IgnorePlanWrite;
        internal readonly List<int> SavesAfterEdits = [];
        internal Tuning.Journal? Log;
        internal bool FailSave, FailRestore, PlanRenamed, LoseFocusBeforeWrite, IgnorePriorityRestore;
        internal int? UnreadablePid;
        internal Action<int>? BeforeRead { get; set; }
        internal Action? AfterSave { get; set; }
        internal Action? OnPlanCheck { get; set; }
        internal int Edits, Selections, PlanRestoreAttempts, PlanRestoreFailures;
        internal bool Desktop;
        internal int Front;
        internal readonly Dictionary<int, string> Paths = [];
        internal readonly Dictionary<int, Tuning.Candidate> Running = new()
        {
            [10] = new(10, 123, Normal, Up),
            [20] = new(20, 456, Normal, Down),
            [30] = new(30, 789, ProcessPriorityClass.High, Up)
        };
        internal void FocusGame(bool focused)
        {
            // Entweder ist das Spiel vorn oder der WebHelper. Beide Regeln wechseln zugleich.
            Running[10] = Running[10] with { Eligible = focused };
            Running[20] = Running[20] with { Eligible = focused };
        }
        public IEnumerable<int> Candidates() { CandidateScans++; return Running.Keys.ToArray(); }
        public Tuning.Candidate? Read(int pid, bool forRestore)
        {
            BeforeRead?.Invoke(pid);
            if (pid == UnreadablePid) throw new IOException();
            if (!Running.TryGetValue(pid, out var item)) return null;
            if (!Paths.TryGetValue(pid, out var path)) return forRestore || item.Eligible ? item : null;
            var target = Tuning.SelectPriority(path, pid, Front, forRestore, Desktop, out bool eligible);
            return target.HasValue ? item with { Target = target.Value, Eligible = eligible } : null;
        }
        public Guid? SelectUltimate(Guid active) { Selections++; return NoUltimate ? null : Ultimate; }
        public bool IsUltimate(Guid id)
        {
            OnPlanCheck?.Invoke();
            return !PlanRenamed && id == Ultimate;
        }
        public void SetPlan(Guid id)
        {
            if (id == Original && ++PlanRestoreAttempts <= PlanRestoreFailures) throw new IOException();
            if (Log?.Power == null || FailRestore) throw new IOException();
            if (IgnorePlanWrite) return;
            Active = id;
            Edits++;
        }
        public bool SetPriority(Tuning.Change c, bool restore)
        {
            if (Log == null || !Log.Processes.Contains(c) || FailRestore) throw new IOException();
            if (restore && IgnorePriorityRestore) return false;
            if (!restore && LoseFocusBeforeWrite)
            {
                LoseFocusBeforeWrite = false;
                FocusGame(false);
            }
            var current = Read(c.Pid, restore);
            if (current is null || current.Born != c.Born || current.Target != c.After ||
                current.Priority != (restore ? c.After : c.Before)) return false;
            Running[c.Pid] = Running[c.Pid] with { Priority = restore ? c.Before : c.After };
            Edits++;
            return true;
        }
        public Tuning.Journal? Load() => Log;
        public void Save(Tuning.Journal? journal)
        {
            SavesAfterEdits.Add(Edits);
            if (FailSave) throw new IOException();
            Log = journal;
            AfterSave?.Invoke();
        }
    }
}
