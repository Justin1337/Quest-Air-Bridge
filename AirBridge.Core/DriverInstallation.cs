using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace AirBridge.Core;

// Ein Prozessabbruch oder ein unbekannter Exitcode ist kein Erfolg.
public enum DriverResult
{
    Failed = 10, Changed, NoBackup, InUse, Canceled, CheckDevice, Reboot, Completed, InvalidHelper, StillRunning,
    HotspotActive, HotspotUnknown
}

public readonly record struct DriverCheck(DriverInfo Current, DriverPlan? Plan, bool RecoveryUnavailable = false);

public sealed record DriverPlan(DriverInfo Current, bool Rollback, Version? Previous)
{
    internal string Fingerprint { get; init; } = "";
    internal string? InfName { get; init; }
    internal string? RecoveryId { get; init; }
    internal bool Confirmed(DriverTarget? target)
    {
        if (target == null || Fingerprint != DriverInstallation.Id(target.InstanceId)) return false;
        if (Rollback && Previous == null)
            return target.Info.State == DriverState.Missing && target.Info.Installed == null && target.InfName == null;
        return target.Info.State == DriverState.Ready &&
            target.Info.Installed == (Rollback ? Previous : DriverSource.Version);
    }
    internal static DriverPlan? Create(DriverTarget? device, bool rollback, DriverRecovery? recovery)
    {
        if (device is null) return null;
        var current = device.Info;
        if (rollback)
        {
            if (recovery is null || !recovery.Matches(device)) return null;
        }
        else if (!current.CanInstall || recovery?.Matches(device) == true ||
            (current.State == DriverState.Ready && device.InfName is null) ||
            (current.State == DriverState.Missing && (current.Installed != null || device.InfName != null)))
            return null;
        return new(current, rollback, rollback ? recovery!.Previous : null)
        {
            Fingerprint = DriverInstallation.Id(device.InstanceId),
            InfName = device.InfName,
            RecoveryId = rollback ? recovery!.Id : null
        };
    }

    // Nach der Bestätigung dürfen weder Stick noch Version oder Rücksetzpunkt wechseln.
    internal byte[] Confirmation() => SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{Fingerprint}|{InfName}|{Current.State}|{Current.Installed}|{Rollback}|{RecoveryId}|{Previous}"));
}

public static class DriverInstallation
{
    internal const string HelperName = "AirBridge.DriverInstall.exe";
    internal const string PipePrefix = "QuestAirBridge-Driver-";
    internal static string HelperPath => Path.Combine(ElevatedIcsProbe.ClassicHelperRoot, HelperName);
    internal static string Id(string instance) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instance.ToUpperInvariant())));

    public static DriverCheck Check(bool rollback) =>
        Check(rollback, PnpNetworkAdapter.PresentUsbTargets(), DriverRecovery.Root);

    internal static DriverCheck Check(bool rollback, IEnumerable<DriverTarget> targets, string root)
    {
        // Plan und Hinweis beziehen sich auf dieselbe Geräteaufnahme.
        var current = DriverDetection.Read(targets, out var target);
        if (target == null) return new(current, null);
        DriverRecovery? recovery = null;
        if (rollback || current.State == DriverState.Missing)
        {
            recovery = DriverRecovery.Read(target, root, out var unavailable);
            if (unavailable) return new(current, null, RecoveryUnavailable: true);
            // Bei Code 28 hat eine passende Sicherung Vorrang vor der Erstinstallation.
            if (current.State == DriverState.Missing && recovery?.Previous != null) rollback = true;
        }
        return new(current, DriverPlan.Create(target, rollback, recovery));
    }

    public static DriverPlan? Prepare(bool rollback)
    {
        // Nach der Bestätigung neu einlesen und nur die gewählte Aktion zulassen.
        var plan = Check(rollback).Plan;
        return plan?.Rollback == rollback ? plan : null;
    }

    public static DriverResult? CheckHotspot(DriverPlan plan) =>
        CheckHotspot(plan.Current.State, BridgeController.FindTetheringConflict);

    internal static DriverResult? CheckHotspot(DriverState state, Func<string?> readConflict)
    {
        // Code 28 ohne Treiberbindung hat keine aktive Netzwerkschnittstelle.
        if (state == DriverState.Missing) return null;
        try { return readConflict() == null ? null : DriverResult.HotspotActive; }
        catch (Exception) { return DriverResult.HotspotUnknown; }
    }

    internal static async Task<bool> IsTrustedHelperAsync(CancellationToken token)
    {
        var expected = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(a => a.Key == "DriverHelperHash")?.Value;
        if (expected is not { Length: 64 } || !File.Exists(HelperPath)) return false;
        var install = ElevatedIcsProbe.ReadInstallLocation();
        if (!ElevatedIcsProbe.IsInstalledGui(install, Environment.ProcessPath) ||
            !ElevatedIcsProbe.IsLocalDirectory(install) ||
            !ElevatedIcsProbe.IsLocalDirectory(ElevatedIcsProbe.ClassicHelperRoot) ||
            (File.GetAttributes(HelperPath) & FileAttributes.ReparsePoint) != 0) return false;
        await using var file = File.OpenRead(HelperPath);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false)) == expected;
    }

    // Nur der fest installierte Helfer erhält die Daten. Kein Benutzerpfad
    // und keine frei wählbare INF werden mit Administratorrechten geöffnet.
    public static async Task<DriverResult> ApplyAsync(DriverPlan plan, string? source, CancellationToken token)
    {
        try
        {
            if (!await IsTrustedHelperAsync(token).ConfigureAwait(false)) return DriverResult.InvalidHelper;
            if (plan != Prepare(plan.Rollback) || plan.Rollback != (source is null)) return DriverResult.Changed;
            if (source != null && !await DriverSource.IsVerifiedAsync(source, token).ConfigureAwait(false))
                return DriverResult.Failed;
            // Während der Paketauswahl kann ein anderer Hotspot gestartet worden sein.
            if (CheckHotspot(plan) is { } blocked) return blocked;
            var name = PipePrefix + Guid.NewGuid().ToString("N");
            using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            var start = new ProcessStartInfo(HelperPath)
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = ElevatedIcsProbe.ClassicHelperRoot
            };
            start.ArgumentList.Add(plan.Rollback ? "--restore" : "--install");
            start.ArgumentList.Add(name);
            token.ThrowIfCancellationRequested();
            using var helper = Process.Start(start);
            if (helper == null) return DriverResult.Failed;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            var exited = helper.WaitForExitAsync();
            var connected = pipe.WaitForConnectionAsync(timeout.Token);
            if (await Task.WhenAny(exited, connected).ConfigureAwait(false) == exited)
                return (DriverResult)helper.ExitCode is DriverResult.InUse or DriverResult.InvalidHelper
                    ? (DriverResult)helper.ExitCode : DriverResult.Failed;
            await connected.ConfigureAwait(false);
            if (!ElevatedIcsProbe.IsExpectedPipeClient(pipe, helper)) return DriverResult.Failed;
            await pipe.WriteAsync(plan.Confirmation(), timeout.Token).ConfigureAwait(false);
            if (source != null)
                await DriverSource.Package.SendAsync(source, pipe, timeout.Token).ConfigureAwait(false);
            // Ein laufender Windows-Installationsvorgang wird nie gewaltsam beendet.
            try { await exited.WaitAsync(TimeSpan.FromMinutes(5)).ConfigureAwait(false); }
            catch (TimeoutException) { return DriverResult.StillRunning; }
            return Enum.IsDefined(typeof(DriverResult), helper.ExitCode)
                ? (DriverResult)helper.ExitCode : DriverResult.Failed;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { return DriverResult.Canceled; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return DriverResult.Canceled; }
        catch (Exception) { return DriverResult.Failed; }
    }
}
