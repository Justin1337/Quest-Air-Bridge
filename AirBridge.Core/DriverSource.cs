using System.Net;
using System.Security.Cryptography;

namespace AirBridge.Core;

// Für beide Quellen gilt derselbe feste Stand. Nur der Inhalt entscheidet,
// ob eine Treiberdatei in den neuen Ordner übernommen wird.
public static class DriverSource
{
    public const string PackageFolder = "DWA-F18-1.27.831.2023";
    public static readonly Version Version = new(1, 27, 831, 2023);
    private const string InfHash = "A102017CD56550F3C72E063D44BB5A8C45E839482267346C1D1681297986928B";
    internal static bool IsPackageInf(string path) => DriverRecovery.Hash(path) == InfHash;
    internal static readonly DriverPackage Package = new(
    [
        ("RTUWPSrvcLib.dll", 1020560, "68D8625AF3A5FFC85E66DE0D33DDF5F54401D35CFFE7A164B33821F10AE21B8F"),
        ("RTUWPSrvcMain.exe", 1015440, "8F1C32501551EB8D35378BD035220D1075E5C220C2C1C3F467CEFFFD50240504"),
        ("RTUWPUsbSwExt.dll", 1039504, "E561448576E1055B12083ED611A16C4A6A4DA01FEA192EE95EBE0028282F2F74"),
        ("RTUWPWlanExt.dll", 965664, "536364BB62443993B5F0A1C7B2376DEE7C4541E97E9A7FB342CC6F2CD457A793"),
        ("Rtlihvs.dll", 1186448, "392F42A8DEBE4AEED51BA8C5E8E0DB127264E764EF04920D3D1B9B93E381359F"),
        ("TXPWR_ByRate.txt", 2383, "92EBC39AF6B6E583B6FBA81C43709DE55285D75BBCF6F3493E99E83D4884ED9A"),
        ("TXPWR_LMT.txt", 21469, "5A6C85B9BC80AE62392D5DCC93619DB6315AC8C241CB03472A2D244D5B2667CC"),
        ("netrtwlanufb.cat", 14371, "102338DBABE7D4CDF9EA9AE56FB2C07CD34C2D6A6917E3077EE542FAE8187E87"),
        ("netrtwlanufb.inf", 113654, InfHash),
        ("rtwlanufb.sys", 6541968, "E1C816B3501F170A6CE1987AA616843F00BD1870EB87007A774704E88B09AC0B"),
    ]);

    public static Task<bool> IsVerifiedAsync(string source, CancellationToken token) =>
        Package.IsVerifiedAsync(source, token);

    public static Task<string> CopyLocalAsync(string source, string parent, CancellationToken token) =>
        Package.CopyLocalAsync(source, parent, token);

    public static async Task<string> DownloadAsync(string parent, CancellationToken token)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        return await SaveAsync(parent, client, token).ConfigureAwait(false);
    }

    internal static Task<string> SaveAsync(string parent, HttpClient client, CancellationToken token) =>
        Package.SaveAsync(parent, client, token);

    public static void RemoveDownload(string folder)
    {
        try
        {
            var name = Path.GetFileName(folder);
            if (name.StartsWith(PackageFolder + "-", StringComparison.Ordinal) &&
                Guid.TryParseExact(name[(PackageFolder.Length + 1)..], "N", out _) &&
                string.Equals(Path.GetDirectoryName(folder), Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
                ElevatedIcsProbe.IsLocalDirectory(folder))
                Package.RemoveStagedFiles(folder);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class DriverPackage((string Name, int Size, string Digest)[] files)
{
    private const string BaseUrl = "https://raw.githubusercontent.com/Justin1337/Quest-Air-Bridge/main/drivers/" +
                                   DriverSource.PackageFolder + "/";

    internal async Task<bool> IsVerifiedAsync(string source, CancellationToken token)
    {
        try
        {
            await ReadLocalAsync(source, token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                   or ArgumentException or NotSupportedException)
        {
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    internal async Task<string> CopyLocalAsync(string source, string parent, CancellationToken token)
    {
        var folder = Destination(parent, token);
        var verified = await ReadLocalAsync(source, token).ConfigureAwait(false);
        return await WriteAsync(folder, verified, token).ConfigureAwait(false);
    }

    // Die App liest die gewählte Quelle ohne Adminrechte. Über die Pipe gehen
    // ausschließlich die geprüften Bytes in der festgelegten Reihenfolge.
    internal async Task SendAsync(string source, Stream output, CancellationToken token)
    {
        var verified = await ReadLocalAsync(source, token).ConfigureAwait(false);
        foreach (var (_, data) in verified)
            await output.WriteAsync(data, token).ConfigureAwait(false);
    }

    internal async Task<string> ReceiveAsync(Stream input, string parent, CancellationToken token)
    {
        var verified = new List<(string, byte[])>(files.Length);
        foreach (var (name, size, hash) in files)
        {
            var data = new byte[size];
            await input.ReadExactlyAsync(data, token).ConfigureAwait(false);
            if (Convert.ToHexString(SHA256.HashData(data)) != hash) throw new InvalidDataException(name);
            verified.Add((name, data));
        }
        return await WriteAsync(Destination(parent, token), verified, token).ConfigureAwait(false);
    }

    internal void RemoveStagedFiles(string folder)
    {
        foreach (var file in files) TryRemove(() => File.Delete(Path.Combine(folder, file.Name)));
        TryRemove(() => Directory.Delete(folder));
    }

    private async Task<List<(string Name, byte[] Data)>> ReadLocalAsync(string source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var directory = new DirectoryInfo(source);
        if (directory.FullName.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(directory.Root.FullName).DriveType == DriveType.Network)
            throw new InvalidDataException(DriverSource.PackageFolder);
        // Vom Laufwerk aus prüfen, bevor ein Unterordner einer Verknüpfung gelesen wird.
        var ancestors = new Stack<DirectoryInfo>();
        for (DirectoryInfo? part = directory; part != null; part = part.Parent)
            ancestors.Push(part);
        foreach (var part in ancestors)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(DriverSource.PackageFolder);

        var entries = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entry is not FileInfo file || (file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !entries.TryAdd(file.Name, file) || entries.Count > files.Length)
                throw new InvalidDataException(DriverSource.PackageFolder);
        }

        var verified = new List<(string, byte[])>(files.Length);
        foreach (var (name, size, hash) in files)
        {
            token.ThrowIfCancellationRequested();
            if (!entries.TryGetValue(name, out var file) || file.Length != size)
                throw new InvalidDataException(name);
            await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            verified.Add((name, await ReadVerifiedAsync(stream, name, size, hash, token).ConfigureAwait(false)));
        }
        return verified;
    }

    internal async Task<string> SaveAsync(string parent, HttpClient client, CancellationToken token)
    {
        var folder = Destination(parent, token);
        var verified = new List<(string, byte[])>(files.Length);
        foreach (var (name, size, hash) in files)
        {
            using var response = await client.GetAsync(BaseUrl + name, HttpCompletionOption.ResponseHeadersRead,
                token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) throw new FileNotFoundException(name, name);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is long length && length != size)
                throw new InvalidDataException(name);
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            verified.Add((name, await ReadVerifiedAsync(stream, name, size, hash, token).ConfigureAwait(false)));
        }
        return await WriteAsync(folder, verified, token).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadVerifiedAsync(Stream stream, string name, int size, string hash,
        CancellationToken token)
    {
        var buffer = new byte[size];
        try { await stream.ReadExactlyAsync(buffer, token).ConfigureAwait(false); }
        catch (EndOfStreamException ex) { throw new InvalidDataException(name, ex); }
        if (await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0 ||
            Convert.ToHexString(SHA256.HashData(buffer)) != hash)
            throw new InvalidDataException($"SHA-256 / {name}");
        token.ThrowIfCancellationRequested();
        return buffer;
    }

    private static string Destination(string parent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var folder = Path.Combine(parent, $"{DriverSource.PackageFolder}-{Guid.NewGuid():N}");
        if (!Directory.Exists(parent) || Path.Exists(folder)) throw new IOException(parent);
        return folder;
    }

    // Nur bereits geprüfte Bytes schreiben. Die Quelle wird nicht erneut geöffnet.
    private static async Task<string> WriteAsync(string folder, List<(string Name, byte[] Data)> verified,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(folder);
        var created = new List<string>(verified.Count);
        try
        {
            foreach (var (name, data) in verified)
            {
                var path = Path.Combine(folder, name);
                await using var output = new FileStream(path, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                created.Add(path);
                await output.WriteAsync(data, token).ConfigureAwait(false);
            }
            return folder;
        }
        catch
        {
            foreach (var path in created) TryRemove(() => File.Delete(path));
            TryRemove(() => Directory.Delete(folder));
            throw;
        }
    }

    private static void TryRemove(Action remove)
    {
        try { remove(); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
