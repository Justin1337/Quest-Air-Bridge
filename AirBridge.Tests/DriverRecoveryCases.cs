using AirBridge.Core;
using System.Security.Cryptography;
using System.Text.Json;

// Synthetische Geräte, Exportdateien und Systemzustände. Kein Aufruf des Treiberhelfers.
internal static class DriverRecoveryCases
{
    private const string Instance = @"USB\VID_2001&PID_3323\TEST-A";
    private static readonly Version Older = new(1, 27, 830, 2023);
    private static readonly DriverTarget Original = new(Instance, new(DriverState.Ready, Older), "oem2.inf");
    private static readonly DriverTarget Current = new(Instance, new(DriverState.Ready, DriverSource.Version), "oem5.inf");
    private static readonly DriverTarget Missing = new(Instance, new(DriverState.Missing, null), null);
    private static readonly DriverTarget Other = Current with { InstanceId = Instance + "-B" };
    private static readonly byte[] Inf = [1, 2, 3];
    private static readonly byte[] Data = [4, 5];

    internal static void Run(string root)
    {
        CheckPlans();
        CheckSnapshot(Path.Combine(root, "no-recovery-folder"));
        CheckUpgrade(Directory.CreateDirectory(Path.Combine(root, "upgrade")).FullName);
        CheckInterruptedUpgrade(Directory.CreateDirectory(Path.Combine(root, "interrupted")).FullName);
        CheckFirstInstall(Directory.CreateDirectory(Path.Combine(root, "first")).FullName);
    }

    private static void CheckSnapshot(string root)
    {
        int reads = 0;
        IEnumerable<DriverTarget> Devices()
        {
            reads++;
            yield return Current;
        }
        var result = DriverInstallation.Check(false, Devices(), root);
        Check(reads == 1 && result.Current == Current.Info && result.Plan == null && !result.RecoveryUnavailable,
            "Aktuelle Version und Grund stammen aus einer Abfrage");
        Check(DriverInstallation.Check(false, [Current, Other], root) is { Current.State: DriverState.Multiple, Plan: null },
            "Mehrere Geräte auch ohne zweite Abfrage melden");
        Check(DriverInstallation.Check(false, [Missing], root).Plan == Plan(Missing) && !Directory.Exists(root),
            "Erstinstallation ohne vorhandenen Sicherungsordner möglich");
    }

    private static void CheckPlans()
    {
        foreach (var target in new DriverTarget?[]
        {
            null, Current, Original with { InfName = null },
            Original with { Info = new(DriverState.Ready, null) },
            Original with { Info = new(DriverState.Ready, new Version(2, 0, 0, 0)) },
            Original with { Info = new(DriverState.Unknown, Older) },
            Original with { Info = new(DriverState.Disabled, Older) },
            Original with { Info = new(DriverState.OtherProblem, Older) },
            Original with { Info = new(DriverState.Missing, null) },
            Missing with { Info = new(DriverState.Missing, Older) }
        })
            Check(DriverPlan.Create(target, false, null) == null, "Keine Änderung bei unklarem oder aktuellem Stand");

        Check(DriverPlan.Create(Current, true, null) == null, "Keine Rücknahme ohne Sicherung");
        var upgrade = Plan(Original);
        Check(upgrade.Confirmed(Current) && upgrade.Confirmed(Current with { InstanceId = Instance.ToLowerInvariant() }) &&
              !upgrade.Confirmed(Other) && !upgrade.Confirmed(null) && !upgrade.Confirmed(Original) &&
              !upgrade.Confirmed(Current with { Info = new(DriverState.OtherProblem, DriverSource.Version) }),
            "Nur der gewünschte Treiber auf demselben gestarteten Gerät bestätigt die Aktualisierung");
        var confirmation = upgrade.Confirmation();
        Check(confirmation.Length == 32 && confirmation.SequenceEqual(Plan(Original).Confirmation()) &&
              !confirmation.SequenceEqual(Plan(Original with { InstanceId = Other.InstanceId }).Confirmation()) &&
              !confirmation.SequenceEqual(Plan(Original with { InfName = "oem8.inf" }).Confirmation()) &&
              !confirmation.SequenceEqual(Plan(Original with { Info = new(DriverState.Ready, new Version(1, 0, 0, 0)) }).Confirmation()) &&
              !confirmation.SequenceEqual(Plan(Missing).Confirmation()), "Bestätigung ist an Gerät, INF, Zustand und Version gebunden");
    }

    private static void CheckUpgrade(string root)
    {
        var saved = DriverRecovery.Save(Original, root, Export, OriginalHash);
        var pending = Path.Combine(root, saved.Id + ".tmp");
        Check(File.Exists(pending) && DriverRecovery.Read(Current, root) == null, "Vorgemerkte Sicherung noch inaktiv");
        saved.Activate(root);
        var active = DriverRecovery.Read(Current, root) ?? throw new InvalidOperationException("Aktive Sicherung fehlt");
        Check(!File.Exists(pending) && active.Id == saved.Id && active.Previous == Older &&
              active.Files.Count == 2 && active.VerifiedInf(root) == Path.Combine(root, saved.Id, "test.inf"),
            "Aktiver Rücksetzpunkt enthält die bisherige INF und alle Unterordner");
        Check(DriverRecovery.Read(Other, root) == null && DriverRecovery.Read(Original, root) == null &&
              DriverPlan.Create(Other, true, active) == null && DriverPlan.Create(Current with { InfName = null }, true, active) == null,
            "Keine Rücknahme bei anderer Instanz, anderer Version oder unklarer Bindung");
        foreach (var invalid in new[]
        {
            active with { Previous = DriverSource.Version }, active with { Previous = new Version(2, 0, 0, 0) },
            active with { Previous = new Version(1, 0) }, active with { Previous = null },
            active with { Id = "ungueltig" }, active with { InfHash = null }, active with { Files = [] }
        })
            Check(DriverPlan.Create(Current, true, invalid) == null, "Unplausibler Rücksetzpunkt abgelehnt");

        var rollback = Plan(Current, active);
        Check(rollback.Rollback && rollback.Previous == Older && rollback.Confirmed(Original) &&
              !rollback.Confirmed(Current) && !rollback.Confirmed(Missing) &&
              !rollback.Confirmed(Original with { InstanceId = Other.InstanceId }),
            "Rückkehr zur vorherigen Version nur für die ursprüngliche Instanz");
        Check(Plan(Current with { Info = new(DriverState.OtherProblem, DriverSource.Version) }, active).Confirmed(Original),
            "Rücknahme nach fehlgeschlagenem Gerätestart");
        Check(!rollback.Confirmation().SequenceEqual(Plan(Current, active with { Id = Guid.NewGuid().ToString("N") }).Confirmation()),
            "Anderer Rücksetzpunkt erfordert neue Bestätigung");

        // Fehler erst nach dem Schreiben simulieren. Der aktive Stand muss erhalten bleiben.
        var before = Directory.GetFileSystemEntries(root).Order().ToArray();
        var canceled = DriverRecovery.Save(Original, root, Export, OriginalHash);
        canceled.DiscardPending(root);
        Check(before.SequenceEqual(Directory.GetFileSystemEntries(root).Order()), "Verworfener Export bereinigt");
        saved.DiscardPending(root);
        Check(DriverRecovery.Read(Current, root)?.Id == saved.Id, "Aktive Sicherung bleibt bestehen");
        Reject(() => DriverRecovery.Save(Original, root, (name, path) => { Export(name, path); return false; }, OriginalHash));
        Reject(() => DriverRecovery.Save(Original, root, Export, _ => Convert.ToHexString(SHA256.HashData(Data))));
        Check(before.SequenceEqual(Directory.GetFileSystemEntries(root).Order()) &&
              DriverRecovery.Read(Current, root)?.Id == active.Id, "Kein Teilbestand und kein Verlust bei Exportfehlern");
        var extra = Path.Combine(root, active.Id, "extra.dat");
        var data = Path.Combine(root, active.Id, "files", "test.dat");
        File.WriteAllBytes(extra, Data);
        Reject(() => active.VerifiedInf(root));
        File.Delete(extra);
        File.WriteAllBytes(data, [4, 6]);
        Reject(() => active.VerifiedInf(root));
        File.Delete(data);
        Reject(() => active.VerifiedInf(root));
        File.WriteAllBytes(data, Data);
        _ = active.VerifiedInf(root);

        var record = Path.Combine(root, active.Device + ".json");
        var original = File.ReadAllBytes(record);
        File.WriteAllText(record, "{");
        Check(DriverRecovery.Read(Current, root) == null, "Unlesbare Sicherungsdaten abgelehnt");
        File.WriteAllBytes(record, original);
        var next = DriverRecovery.Save(Original, root, Export, OriginalHash);
        Check(DriverRecovery.Read(Current, root)?.Id == active.Id, "Vorgemerkter Export ersetzt keine aktive Sicherung");
        next.Activate(root);
        active.Deactivate(root);
        Check(DriverRecovery.Read(Current, root)?.Id == next.Id, "Veraltete Rücknahme lässt jüngere Sicherung bestehen");
        next.Deactivate(root);
        Check(DriverRecovery.Read(Current, root) == null, "Nach Rücknahme ist die Sicherung inaktiv");
    }

    private static void CheckInterruptedUpgrade(string root)
    {
        var saved = DriverRecovery.Save(Original, root, Export, OriginalHash);
        Check(DriverRecovery.Read(Missing, root) == null, "Vor dem Windows-Aufruf ist kein Rücksetzpunkt aktiv");

        // Windows hat die alte Bindung entfernt, der neue Treiber fehlt noch (Code 28).
        saved.Activate(root);
        var active = DriverRecovery.Read(Missing, root) ?? throw new InvalidOperationException("Sicherung nach Abbruch fehlt");
        var restore = Plan(Missing, active);
        Check(DriverInstallation.Check(false, [Missing], root).Plan == restore &&
              DriverInstallation.Check(true, [Missing], root).Plan == restore,
            "Beide Schaltflächen bieten nach einem Abbruch die gesicherte Version an");
        Check(active.Id == saved.Id && active.Previous == Older && restore.Previous == Older &&
              restore.Rollback && restore.Confirmed(Original) && !restore.Confirmed(Missing) && !restore.Confirmed(Current),
            "Nach unterbrochenem Update nur zur gesicherten Version zurückkehren");
        Check(DriverPlan.Create(Missing, false, active) == null, "Erstinstallation darf die Sicherung nicht verdrängen");
        Reject(() => DriverRecovery.Save(Missing, root, Export, OriginalHash));
        var record = Path.Combine(root, saved.Device + ".json");
        var metadata = File.ReadAllBytes(record);
        File.WriteAllText(record, "{");
        Reject(() => DriverRecovery.Save(Missing, root, Export, OriginalHash));
        Check(File.ReadAllText(record) == "{", "Auch unlesbare Rücksetzdaten bleiben erhalten");
        // Gültiges JSON kann trotzdem die Versionsangabe eines echten Exports verloren haben.
        foreach (var damaged in new[]
        {
            JsonSerializer.SerializeToUtf8Bytes(new { saved.Id, saved.Device, saved.InfHash, saved.Files }),
            JsonSerializer.SerializeToUtf8Bytes(saved with { Previous = null }),
            JsonSerializer.SerializeToUtf8Bytes(saved with { Previous = null, InfHash = null, Files = [] })
        })
        {
            File.WriteAllBytes(record, damaged);
            Check(DriverRecovery.Read(Current, root) == null, "Beschädigter Export ist keine Erstinstallation");
            foreach (bool rollback in new[] { false, true })
                Check(DriverInstallation.Check(rollback, [Missing], root) is { Plan: null, RecoveryUnavailable: true },
                    "Unklare Rücksetzdaten vor Ordnerauswahl und Adminabfrage melden");
            Reject(() => DriverRecovery.Save(Missing, root, Export, OriginalHash));
            Check(File.ReadAllBytes(record).SequenceEqual(damaged) && !Directory.EnumerateFiles(root, "*.tmp").Any(),
                "Kein neuer Rücksetzpunkt bei unvollständiger Sicherung");
        }
        File.WriteAllBytes(record, metadata);
        Check(DriverRecovery.Read(Missing, root)?.VerifiedInf(root) == Path.Combine(root, saved.Id, "test.inf"),
            "Der ursprüngliche Export bleibt vollständig erhalten");
        Check(!restore.Confirmation().SequenceEqual(Plan(Current, active).Confirmation()) &&
              !restore.Confirmation().SequenceEqual(Plan(Missing).Confirmation()),
            "Fehlende Bindung, vorhandene Bindung und Erstinstallation getrennt bestätigen");

        foreach (var target in new[]
        {
            Missing with { InstanceId = Other.InstanceId }, Missing with { InfName = "oem2.inf" },
            Missing with { Info = new(DriverState.Missing, Older) },
            Missing with { Info = new(DriverState.Missing, DriverSource.Version), InfName = Current.InfName },
            Missing with { Info = new(DriverState.Unknown, null) },
            Missing with { Info = new(DriverState.OtherProblem, null) },
            Missing with { Info = new(DriverState.Disabled, null) },
            Current with { Info = new(DriverState.Disabled, DriverSource.Version) },
            Current with { Info = new(DriverState.Ready, null) }, Current with { InfName = null }
        })
            Check(DriverRecovery.Read(target, root) == null && DriverPlan.Create(target, true, active) == null,
                "Keine Ersatzzuordnung bei fremdem, deaktiviertem oder unklarem Gerät");

        // Windows nimmt die Rücknahme an und fordert einen Neustart. Danach kann die
        // gleiche Version anderweitig erneut mit dem Gerät verknüpft worden sein.
        active.Deactivate(root);
        var rebound = Current with { InfName = "oem7.inf" };
        Check(DriverRecovery.Read(Missing, root) == null && DriverRecovery.Read(Current, root) == null &&
              DriverRecovery.Read(rebound, root) == null && DriverPlan.Create(rebound, true, null) == null,
            "Nach Rücknahme mit Neustart gilt der alte Rücksetzpunkt auch bei neuer Zuordnung nicht mehr");
    }

    private static void CheckFirstInstall(string root)
    {
        Check(Plan(Missing).Confirmed(Current), "Erstinstallation bestätigt");
        var saved = DriverRecovery.Save(Missing, root,
            (_, _) => throw new InvalidOperationException("Unerwarteter Export"),
            _ => throw new InvalidOperationException("Unerwarteter INF-Zugriff"));
        Check(DriverRecovery.Read(Current, root) == null && !Directory.EnumerateDirectories(root).Any(),
            "Erstinstallation erfordert keine Exportdateien");
        saved.Activate(root);
        var active = DriverRecovery.Read(Current, root) ?? throw new InvalidOperationException("Rücksetzpunkt fehlt");
        Check(DriverRecovery.Read(Missing, root) == null && DriverPlan.Create(Missing, true, active) == null,
            "Ohne vorherigen Treiber gibt es bei Code 28 keine alte Version zum Wiederherstellen");
        var rollback = Plan(Current, active);
        Check(rollback.Rollback && rollback.Previous == null && rollback.Confirmed(Missing) &&
              !rollback.Confirmed(null) && !rollback.Confirmed(Original) && !rollback.Confirmed(Current) &&
              !rollback.Confirmed(Missing with { InstanceId = Other.InstanceId }) &&
              !rollback.Confirmed(Missing with { InfName = "oem2.inf" }) &&
              !rollback.Confirmed(Missing with { Info = new(DriverState.Missing, Older) }),
            "Nur dasselbe Gerät ohne Treiberbindung bestätigt die Rücknahme der Erstinstallation");
        // Eine abgebrochene Erstinstallation ohne alten Treiber lässt sich wiederholen.
        var record = Path.Combine(root, saved.Device + ".json");
        var metadata = File.ReadAllBytes(record);
        File.WriteAllBytes(record, JsonSerializer.SerializeToUtf8Bytes(new { saved.Id, saved.Device, saved.InfHash, saved.Files }));
        Reject(() => DriverRecovery.Save(Missing, root, Export, OriginalHash));
        File.WriteAllBytes(record, metadata);
        Check(DriverInstallation.Check(false, [Missing], root).Plan == Plan(Missing) &&
              DriverInstallation.Check(true, [Missing], root) is { Plan: null, RecoveryUnavailable: false },
            "Gültige frühere Erstinstallation erlaubt einen neuen Versuch ohne Rücknahme");
        var retry = DriverRecovery.Save(Missing, root, Export, OriginalHash);
        Check(DriverRecovery.Read(Current, root)?.Id == saved.Id, "Erster Rücksetzpunkt bleibt bis zur Aktivierung erhalten");
        retry.Activate(root);
        Check(DriverRecovery.Read(Current, root)?.Id == retry.Id && retry.Id != saved.Id &&
              !Directory.EnumerateDirectories(root).Any(), "Erneute Erstinstallation ohne Export möglich");
        retry.Deactivate(root);
        Check(DriverRecovery.Read(Current, root) == null, "Kein zweiter Rücknahmeversuch");
    }

    private static DriverPlan Plan(DriverTarget target, DriverRecovery? recovery = null) =>
        DriverPlan.Create(target, recovery != null, recovery) ?? throw new InvalidOperationException("Treiberplan fehlt");

    private static string OriginalHash(string name)
    {
        Check(name == Original.InfName, "Unerwartete INF");
        return Convert.ToHexString(SHA256.HashData(Inf));
    }

    private static bool Export(string name, string folder)
    {
        Check(name == Original.InfName, "Falscher Export");
        File.WriteAllBytes(Path.Combine(folder, "test.inf"), Inf);
        var subfolder = Directory.CreateDirectory(Path.Combine(folder, "files"));
        File.WriteAllBytes(Path.Combine(subfolder.FullName, "test.dat"), Data);
        return true;
    }

    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException) { return; }
        throw new InvalidOperationException("Fehlerhafte Treibersicherung akzeptiert");
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Treiberrücknahme: " + step);
    }
}
