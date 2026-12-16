using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace AirBridge.Core;

/// <summary>
/// Startet ausschließlich den installierten, lesenden ICS-Helfer. Der Helfer
/// bekommt weder WLAN-Kennwort noch einen allgemeinen Befehl. Er ist kein
/// Start-/Stop-Backend für den Hotspot.
/// </summary>
internal static class ElevatedIcsProbe
{
    private const string HelperFileName = "AirBridge.IcsProbe.exe";
    private const string ExpectedPackageName = "QuestAirBridge.Desktop";
    private const string ExpectedPublisher = "CN=Quest Air Bridge Local Test";
    private static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(25);

    internal static async Task<IcsInspection> InspectAsync(CancellationToken cancellationToken = default)
    {
        // Nur das installierte Programm darf seinen Lesehelfer anfordern.
        // Die GUI darf auf einem anderen Laufwerk liegen. Der erhöhte Helfer
        // kommt weiterhin nur aus dem festen, geschützten Programmordner.
        string helperRoot;
        string executable;
        try
        {
            var packaged = PackageIdentity.IsPackagedProcess();
            string guiRoot;
            if (packaged)
            {
                var package = Package.Current;
                if (package.IsDevelopmentMode || package.SignatureKind == PackageSignatureKind.None ||
                    package.Id.Name != ExpectedPackageName || package.Id.Publisher != ExpectedPublisher)
                    throw new InvalidOperationException();
                guiRoot = helperRoot = Path.GetFullPath(package.InstalledLocation.Path);
            }
            else
            {
                guiRoot = ReadInstallLocation();
                helperRoot = ClassicHelperRoot;
            }
            executable = Path.Combine(helperRoot, HelperFileName);
            if (!IsInstalledGui(guiRoot, Environment.ProcessPath) ||
                !IsLocalDirectory(guiRoot) || !IsLocalDirectory(helperRoot) ||
                (File.GetAttributes(Environment.ProcessPath!) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException();

            if (!packaged)
            {
                var expected = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .SingleOrDefault(a => a.Key == "IcsHelperHash")?.Value;
                if (expected is not { Length: 64 }) throw new InvalidOperationException();
                await using var file = File.OpenRead(executable);
                var actual = await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false);
                if (Convert.ToHexString(actual) != expected) throw new InvalidDataException();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new IcsInspection(IcsInspectionState.Unknown,
                $"Installationspfad oder Prüfsumme des ICS-Helfers ungültig (0x{ex.HResult:X8}). Bitte das Setup prüfen.");
        }
        cancellationToken.ThrowIfCancellationRequested();

        var pipeName = $"AirBridgeQuest3-Ics-{Guid.NewGuid():N}";
        var nonce = RandomNumberGenerator.GetBytes(IcsProbeWire.NonceLength);
        // CurrentUserOnly kann den getrennten UAC-Token aussperren. Der
        // Server akzeptiert ein Urteil ausschließlich von der gestarteten
        // Prozess-PID und nur mit dem einmaligen Nonce; fremde Clients können
        // damit allenfalls diesen Startversuch abbrechen (fail-closed).
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = helperRoot,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            ErrorDialog = false
        };
        startInfo.ArgumentList.Add("--pipe");
        startInfo.ArgumentList.Add(pipeName);
        startInfo.ArgumentList.Add("--nonce");
        startInfo.ArgumentList.Add(Convert.ToHexString(nonce));

        Process? helper = null;
        try
        {
            // ShellExecute zeigt dem Benutzer den echten UAC-Dialog. Eine
            // Ablehnung endet hier ohne Netzwerkänderung oder Wiederholung.
            helper = Process.Start(startInfo);
            if (helper is null)
                return new IcsInspection(IcsInspectionState.Unknown, "ICS-Helfer konnte nicht gestartet werden. Kein Start.");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ResponseTimeout);
            await pipe.WaitForConnectionAsync(timeout.Token);

            // Pipe-Name und Nonce allein sind keine Authentisierung, weil ein
            // anderer Prozess die Befehlszeile lesen könnte. Windows liefert
            // die echte Client-PID des verbundenen Pipe-Handles. Nur der per
            // UAC gestartete und hier offen gehaltene Prozess darf antworten.
            if (!IsExpectedPipeClient(pipe, helper))
                return new IcsInspection(IcsInspectionState.Unknown, "ICS-Pipe wurde nicht vom gestarteten Helfer verbunden. Kein Start.");

            var reply = await IcsProbeWire.ReadAsync(pipe, nonce, timeout.Token);
            await helper.WaitForExitAsync(timeout.Token);
            if ((reply.State == IcsInspectionState.Clear && helper.ExitCode == 0) ||
                (reply.State == IcsInspectionState.Conflict && helper.ExitCode == 2) ||
                (reply.State == IcsInspectionState.Unknown && helper.ExitCode == 3))
                return reply;
            return new IcsInspection(IcsInspectionState.Unknown, "ICS-Helfer meldete widersprüchliches Ergebnis/Exitcode. Kein Start.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new IcsInspection(IcsInspectionState.Unknown, "UAC-Bestätigung für die lesende ICS-Prüfung wurde abgebrochen. Kein Start.");
        }
        catch (OperationCanceledException)
        {
            return new IcsInspection(IcsInspectionState.Unknown, "ICS-Helfer antwortete nicht rechtzeitig. Kein Start.");
        }
        catch (Exception ex)
        {
            return new IcsInspection(IcsInspectionState.Unknown, $"ICS-Helfer/IPC fehlgeschlagen: {ex.GetType().Name} (0x{ex.HResult:X8}). Kein Start.");
        }
        finally
        {
            // Dispose schließt nur unser Prozess-Handle. Der Helfer hat einen
            // eigenen kurzen Selbst-Timeout und beendet sich selbst; ein
            // fehlgeschlagener Leseversuch verändert keine Freigabe.
            helper?.Dispose();
        }
    }

    internal static string ClassicHelperRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Quest Air Bridge Desktop");

    // InstallLocation wird vom x64-Setup für den gewählten GUI-Pfad gesetzt.
    // Aus diesem Wert entsteht niemals ein Pfad für einen erhöhten Prozess.
    internal static string ReadInstallLocation()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{879ED633-21CE-4C95-A572-013E67007A58}_is1");
        return key?.GetValue("InstallLocation", null, RegistryValueOptions.DoNotExpandEnvironmentNames)
            as string ?? throw new InvalidOperationException();
    }

    internal static bool IsLocalDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        if (new DriveInfo(directory.Root.FullName).DriveType != DriveType.Fixed) return false;
        for (var current = directory; current.Parent != null; current = current.Parent)
            if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    internal static bool IsInstalledGui(string root, string? process) =>
        !string.IsNullOrWhiteSpace(process) && Path.IsPathFullyQualified(process) &&
        Path.IsPathFullyQualified(root) && root.Length > 3 && root[1] == ':' &&
        string.Equals(Path.GetFullPath(process), Path.Combine(root, "AirBridge.Quest3.exe"),
            StringComparison.OrdinalIgnoreCase);

    internal static bool IsExpectedPipeClient(NamedPipeServerStream pipe, Process helper) =>
        GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientPid) &&
        clientPid == (uint)helper.Id;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(
        Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint clientProcessId);
}

/// <summary>
/// Festes, längenbegrenztes Pipe-Protokoll. Format: ABIC, Version 1, Urteil,
/// 32 Nonce-Bytes, zwei Byte Detail-Länge und UTF-8-Text. Ungültige Antworten
/// führen ausschließlich zu „nicht freigegeben“.
/// </summary>
internal static class IcsProbeWire
{
    internal const int NonceLength = 32;
    private const int HeaderLength = 40;
    private const int MaxDetailBytes = 1024;
    private static readonly byte[] Magic = "ABIC"u8.ToArray();
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static void Write(Stream stream, byte[] nonce, IcsInspection inspection)
    {
        if (nonce.Length != NonceLength) throw new ArgumentException("Ungültiger Nonce.", nameof(nonce));
        var detail = new string(inspection.Detail.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        var bytes = StrictUtf8.GetBytes(detail);
        while (bytes.Length > MaxDetailBytes)
        {
            detail = detail[..^1];
            bytes = StrictUtf8.GetBytes(detail);
        }

        var header = new byte[HeaderLength];
        Magic.CopyTo(header, 0);
        header[4] = 1;
        header[5] = (byte)inspection.State;
        nonce.CopyTo(header, 6);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(38, 2), checked((ushort)bytes.Length));
        stream.Write(header);
        stream.Write(bytes);
        stream.Flush();
    }

    internal static async Task<IcsInspection> ReadAsync(Stream stream, byte[] expectedNonce, CancellationToken cancellationToken)
    {
        if (expectedNonce.Length != NonceLength) throw new ArgumentException("Ungültiger Nonce.", nameof(expectedNonce));
        var header = new byte[HeaderLength];
        await stream.ReadExactlyAsync(header, cancellationToken);
        if (!header.AsSpan(0, 4).SequenceEqual(Magic) || header[4] != 1 || header[5] > (byte)IcsInspectionState.Conflict ||
            !CryptographicOperations.FixedTimeEquals(header.AsSpan(6, NonceLength), expectedNonce))
            throw new InvalidDataException("ICS-Pipe-Protokoll oder Nonce ungültig.");
        var size = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(38, 2));
        if (size > MaxDetailBytes) throw new InvalidDataException("ICS-Pipe-Antwort zu groß.");
        var bytes = new byte[size];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        var detail = StrictUtf8.GetString(bytes);
        if (detail.Any(char.IsControl)) throw new InvalidDataException("ICS-Pipe-Text enthält Steuerzeichen.");
        return new IcsInspection((IcsInspectionState)header[5], detail);
    }
}
