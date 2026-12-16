using AirBridge.Core;
using System.Diagnostics;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;

namespace AirBridge.DriverInstall;

internal static class Program
{
    private const string HardwareId = @"USB\VID_2001&PID_3323";

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args is not ["--install" or "--restore", var name] ||
                !name.StartsWith(DriverInstallation.PipePrefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(name[DriverInstallation.PipePrefix.Length..], "N", out _) ||
                !string.Equals(Environment.ProcessPath, DriverInstallation.HelperPath, StringComparison.OrdinalIgnoreCase) ||
                !ElevatedIcsProbe.IsLocalDirectory(ElevatedIcsProbe.ClassicHelperRoot))
                return (int)DriverResult.InvalidHelper;
            using var user = WindowsIdentity.GetCurrent();
            if (!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
                return (int)DriverResult.InvalidHelper;
            // Nur eine Änderung gleichzeitig, auch bei mehreren Windows-Sitzungen.
            using var guard = new Mutex(true, @"Global\QuestAirBridge.DriverChange", out bool created);
            if (!created) return (int)DriverResult.InUse;
            return (int)HandleAsync(name, args[0] == "--restore").GetAwaiter().GetResult();
        }
        catch (Exception) { return (int)DriverResult.Failed; }
    }

    private static async Task<DriverResult> HandleAsync(string name, bool rollback)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(10000, limit.Token);
        var digest = new byte[32];
        await pipe.ReadExactlyAsync(digest, limit.Token);
        string? staged = null;
        DriverRecovery? pending = null;
        bool attempted = false;
        try
        {
            if (!rollback)
                staged = await DriverSource.Package.ReceiveAsync(pipe, ElevatedIcsProbe.ClassicHelperRoot, limit.Token);
            var target = DriverDetection.ReadTarget();
            if (target is null) return DriverResult.Changed;
            var recovery = DriverRecovery.Read(target, DriverRecovery.Root);
            var plan = DriverPlan.Create(target, rollback, recovery);
            if (plan == null || !CryptographicOperations.FixedTimeEquals(digest, plan.Confirmation()))
                return DriverResult.Changed;
            if (Connected(target)) return DriverResult.InUse;
            string? inf;
            try
            {
                if (rollback)
                {
                    // Eine spätere Änderung durch Windows oder den Nutzer gilt nicht als unsere.
                    if (target.InfName != null && !DriverSource.IsPackageInf(DriverRecovery.SystemInf(target.InfName)))
                        return DriverResult.Changed;
                    inf = recovery!.Previous == null ? null : recovery.VerifiedInf(DriverRecovery.Root);
                }
                else
                {
                    inf = Path.Combine(staged!, "netrtwlanufb.inf");
                    pending = recovery = DriverRecovery.Save(target, DriverRecovery.Root, Export,
                        oem => DriverRecovery.Hash(DriverRecovery.SystemInf(oem)));
                }
            }
            catch (Exception) { return DriverResult.NoBackup; }

            if (target != DriverDetection.ReadTarget() || !pipe.IsConnected) return DriverResult.Changed;
            if (Connected(target)) return DriverResult.InUse;
            // Nur die überprüfte eigene Sicherung darf die ältere Version zurückbringen.
            const uint installFlagForce = 1;
            bool reboot;
            if (!rollback)
            {
                try { recovery!.Activate(DriverRecovery.Root); }
                catch (Exception) { return DriverResult.NoBackup; }
            }
            attempted = true;
            bool ok = inf == null
                ? PnpNetworkAdapter.RemoveDeviceBinding(target.InstanceId, out reboot)
                : UpdateDriverForPlugAndPlayDevicesW(0, HardwareId, inf, rollback ? installFlagForce : 0, out reboot);
            if (ok && reboot)
            {
                if (rollback) recovery!.Deactivate(DriverRecovery.Root);
                return DriverResult.Reboot;
            }
            for (int attempt = 0; attempt < 10; attempt++)
            {
                var current = DriverDetection.ReadTarget();
                // Auch ein Treiber mit Startfehler soll rückgängig zu machen sein.
                if (!rollback && current?.InfName != null && recovery!.Matches(current) &&
                    DriverSource.IsPackageInf(DriverRecovery.SystemInf(current.InfName)))
                {
                    return ok && plan.Confirmed(current) ? DriverResult.Completed : DriverResult.CheckDevice;
                }
                if (rollback && ok && plan.Confirmed(current) &&
                    (recovery!.Previous == null || (current!.InfName != null &&
                     DriverRecovery.Hash(DriverRecovery.SystemInf(current.InfName)) == recovery.InfHash)))
                {
                    recovery.Deactivate(DriverRecovery.Root);
                    return DriverResult.Completed;
                }
                await Task.Delay(500);
            }
            // Bei verspäteter PnP-Meldung bleibt die Sicherung verfügbar.
            return ok ? DriverResult.CheckDevice : DriverResult.Failed;
        }
        finally
        {
            if (staged != null) DriverSource.Package.RemoveStagedFiles(staged);
            if (!attempted) pending?.DiscardPending(DriverRecovery.Root);
        }
    }

    private static bool Connected(DriverTarget target)
    {
        if (target.Info.State != DriverState.Ready) return false;
        var device = PnpNetworkAdapter.Find();
        if (device == null || device.DeviceInstanceId != target.InstanceId) return true;
        var adapter = NetworkInterface.GetAllNetworkInterfaces().SingleOrDefault(n =>
            Guid.TryParse(n.Id, out var guid) && guid == device.InterfaceGuid);
        return adapter == null || adapter.OperationalStatus != OperationalStatus.Down;
    }

    private static bool Export(string oem, string destination)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "pnputil.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { "/export-driver", oem, destination }
        };
        using var process = Process.Start(start);
        return process != null && process.WaitForExit(60000) && process.ExitCode == 0;
    }

    // Die INF enthält auch die PID 3321. Windows erhält nur die exakte ID der DWA-F18.
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("newdev.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool UpdateDriverForPlugAndPlayDevicesW(nint parent, string hardwareId,
        string fullInfPath, uint flags, out bool reboot);
}
