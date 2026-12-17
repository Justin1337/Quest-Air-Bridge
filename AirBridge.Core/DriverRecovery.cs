using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AirBridge.Core;

// Nur der installierte Treiberhelfer schreibt hier. Keine Seriennummern,
// WLAN-Daten oder vom Anwender gewählten Dateipfade im Rücksetzpunkt.
internal sealed record DriverRecovery(string Id, string Device, Version? Previous, string? InfHash,
    Dictionary<string, string> Files)
{
    internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Quest Air Bridge Driver Recovery");

    // Bei einer Erstinstallation sind Previous und InfHash ausdrücklich null.
    // Fehlende Felder deuten auf einen unvollständigen Rücksetzpunkt hin.
    private static readonly JsonSerializerOptions RecordOptions = new() { RespectRequiredConstructorParameters = true };

    internal bool Matches(DriverTarget target)
    {
        if (Device != DriverInstallation.Id(target.InstanceId) || !Guid.TryParseExact(Id, "N", out _) ||
            Files == null) return false;
        bool assigned = target.Info.State is DriverState.Ready or DriverState.OtherProblem &&
            target.Info.Installed == DriverSource.Version && target.InfName != null;
        if (Previous == null) return assigned && Files.Count == 0 && InfHash == null;
        // Beim Update kann Windows die alte Bindung schon entfernt haben (Code 28).
        bool unbound = target.Info is { State: DriverState.Missing, Installed: null } && target.InfName == null;
        return (assigned || unbound) && Previous < DriverSource.Version && Previous.Revision >= 0 &&
            Files.Count > 0 && InfHash?.Length == 64;
    }

    internal static DriverRecovery? Read(DriverTarget target, string root) => Read(target, root, out _);

    internal static DriverRecovery? Read(DriverTarget target, string root, out bool unavailable)
    {
        unavailable = false;
        try
        {
            if (!ElevatedIcsProbe.IsLocalDirectory(root))
            {
                // Ein fehlender Ordner ist bei der ersten Installation normal.
                _ = File.GetAttributes(root);
                unavailable = true;
                return null;
            }
            var saved = ReadRecord(target, root);
            if (saved?.Matches(target) == true) return saved;
            // Bei Code 28 sperrt ein unbrauchbarer Export auch die Neuinstallation.
            unavailable = target.Info.State == DriverState.Missing && saved?.Previous != null;
            return null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception)
        {
            unavailable = true;
            return null;
        }
    }

    private static DriverRecovery? ReadRecord(DriverTarget target, string root)
    {
        var path = Path.Combine(root, DriverInstallation.Id(target.InstanceId) + ".json");
        try
        {
            var record = new FileInfo(path);
            if (record.Length > 256 * 1024 || (record.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException();
            var saved = JsonSerializer.Deserialize<DriverRecovery>(File.ReadAllBytes(path), RecordOptions);
            if (saved == null || saved.Device != DriverInstallation.Id(target.InstanceId) ||
                !Guid.TryParseExact(saved.Id, "N", out _) || saved.Files == null)
                throw new InvalidDataException();
            // Ein vorhandener Export schließt eine Erstinstallation aus.
            if (saved.Previous == null && (saved.InfHash != null || saved.Files.Count != 0 ||
                Directory.Exists(Path.Combine(root, saved.Id))))
                throw new InvalidDataException();
            return saved;
        }
        catch (FileNotFoundException) { return null; }
        catch (JsonException ex) { throw new InvalidDataException(null, ex); }
    }

    internal static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static string SystemInf(string name)
    {
        if (!Regex.IsMatch(name, @"\Aoem[0-9]{1,10}\.inf\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidDataException();
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", name);
    }

    // Ein Export muss genau die aktive INF enthalten. Beim Zurücksetzen
    // werden auch alle übrigen Dateien mit der ursprünglichen Kopie verglichen.
    private static Dictionary<string, string> Fingerprints(string folder)
    {
        if (!ElevatedIcsProbe.IsLocalDirectory(folder)) throw new InvalidDataException();
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dirs = new Stack<string>();
        dirs.Push(folder);
        while (dirs.TryPop(out var dir))
        {
            foreach (var item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
            {
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
                if (item is DirectoryInfo) dirs.Push(item.FullName);
                else files.Add(Path.GetRelativePath(folder, item.FullName), Hash(item.FullName));
            }
        }
        return files;
    }

    internal string VerifiedInf(string root)
    {
        if (!Guid.TryParseExact(Id, "N", out _) || Previous == null) throw new InvalidDataException();
        var folder = Path.Combine(root, Id);
        var found = Fingerprints(folder);
        if (Files.Count != found.Count || found.Any(p => !Files.TryGetValue(p.Key, out var hash) || hash != p.Value))
            throw new InvalidDataException();
        var inf = found.Single(p => p.Key.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) && p.Value == InfHash);
        return Path.Combine(folder, inf.Key);
    }

    internal static DriverRecovery Save(DriverTarget target, string root, Func<string, string, bool> export,
        Func<string, string> originalHash)
    {
        if (DriverPlan.Create(target, false, null) == null) throw new InvalidOperationException();
        Directory.CreateDirectory(root);
        if (!ElevatedIcsProbe.IsLocalDirectory(root)) throw new InvalidDataException();
        // Keine unlesbare oder noch benötigte Sicherung als Erstinstallation überschreiben.
        if (target.Info.State == DriverState.Missing && ReadRecord(target, root)?.Previous != null)
            throw new InvalidOperationException();
        var id = Guid.NewGuid().ToString("N");
        var saved = new DriverRecovery(id, DriverInstallation.Id(target.InstanceId), target.Info.Installed, null, []);
        var temp = Path.Combine(root, id + ".tmp");
        var folder = Path.Combine(root, id);
        try
        {
            if (target.InfName is { } oem)
            {
                var hash = originalHash(oem);
                Directory.CreateDirectory(folder);
                if (!export(oem, folder)) throw new IOException();
                saved = saved with { InfHash = hash, Files = Fingerprints(folder) };
                _ = saved.VerifiedInf(root);
            }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(saved);
            if (bytes.Length > 256 * 1024) throw new InvalidDataException();
            using var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            stream.Flush(true);
            return saved;
        }
        catch
        {
            File.Delete(temp);
            // Nur den eigens für diesen fehlgeschlagenen Export erzeugten Ordner entfernen.
            if (Directory.Exists(folder) && ElevatedIcsProbe.IsLocalDirectory(folder))
                Directory.Delete(folder, recursive: true);
            throw;
        }
    }

    // Nach den letzten Prüfungen, unmittelbar vor dem Windows-Aufruf aktivieren.
    // Auch nach einem Prozessabbruch bleibt so die Zuordnung zur Sicherung erhalten.
    internal void Activate(string root) =>
        File.Move(Path.Combine(root, Id + ".tmp"), Path.Combine(root, Device + ".json"), overwrite: true);

    internal void DiscardPending(string root)
    {
        // Nur den eigenen, noch nicht aktivierten Export zurücknehmen.
        if (!Guid.TryParseExact(Id, "N", out _) || !ElevatedIcsProbe.IsLocalDirectory(root)) return;
        var temp = Path.Combine(root, Id + ".tmp");
        if (!File.Exists(temp) || JsonSerializer.Deserialize<DriverRecovery>(File.ReadAllBytes(temp))?.Id != Id) return;
        if (Previous != null)
        {
            _ = VerifiedInf(root);
            var folder = Path.GetFullPath(Path.Combine(root, Id));
            if (!string.Equals(Path.GetDirectoryName(folder), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            Directory.Delete(folder, recursive: true);
        }
        File.Delete(temp);
    }

    internal void Deactivate(string root)
    {
        var path = Path.Combine(root, Device + ".json");
        if (File.Exists(path) && JsonSerializer.Deserialize<DriverRecovery>(File.ReadAllBytes(path))?.Id == Id)
            File.Delete(path);
    }
}
