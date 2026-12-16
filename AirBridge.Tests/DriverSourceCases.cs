using AirBridge.Core;
using System.Net;
using System.IO.Pipes;
using System.Security.Principal;
using System.Security.Cryptography;

internal static class DriverSourceCases
{
    // Kleine Testdaten verwenden dieselbe Prüfung wie die zehn echten Treiberdateien.
    private static readonly byte[] First = [1, 2, 3];
    private static readonly byte[] Last = [4, 5];
    private static readonly DriverPackage Sample = new(
    [
        ("TestA.dat", First.Length, Convert.ToHexString(SHA256.HashData(First))),
        ("TestB.dat", Last.Length, Convert.ToHexString(SHA256.HashData(Last)))
    ]);

    internal static void Run() => RunAsync().GetAwaiter().GetResult();

    // Zwei Enden im Testprozess. Es läuft kein erhöhter Helfer.
    internal static async Task TransferAsync(string source)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        string name = "Quest-Transfer-Test-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification);
        var root = Directory.CreateTempSubdirectory("Quest-Transfer-");
        try
        {
            var token = limit.Token;
            await Task.WhenAll(server.WaitForConnectionAsync(token), client.ConnectAsync(5000, token));
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            Check(ElevatedIcsProbe.IsExpectedPipeClient(server, self), "Testprozess nicht erkannt");
            var receive = DriverSource.Package.ReceiveAsync(client, root.FullName, token);
            await DriverSource.Package.SendAsync(source, server, token);
            var package = await receive;
            Check(await DriverSource.IsVerifiedAsync(package, token), "Empfangene Treiberdateien");
            DriverSource.Package.RemoveStagedFiles(package);
            Check(!root.EnumerateFileSystemInfos().Any(), "Dateien nach Transfer verblieben");
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("Quest-Driver-Test-");
        try
        {
            var source = root.CreateSubdirectory("source").FullName;
            var target = root.CreateSubdirectory("target").FullName;
            await CheckLocalAsync(source, target);
            await CheckDownloadAsync(target);
            await CheckTransferAsync(source, root.CreateSubdirectory("transfer").FullName);
            DriverRecoveryCases.Run(root.CreateSubdirectory("recovery").FullName);
        }
        finally { root.Delete(recursive: true); }
    }

    private static async Task CheckLocalAsync(string source, string target)
    {
        var last = Path.Combine(source, "TESTB.DAT");
        File.WriteAllBytes(Path.Combine(source, "testa.dat"), First);
        async Task RejectSourceAsync()
        {
            Check(!await Sample.IsVerifiedAsync(source, default), "Unvollständige Quelle akzeptiert");
            await RejectAsync<InvalidDataException>(() => Sample.CopyLocalAsync(source, target, default));
            using var output = new MemoryStream();
            await RejectAsync<InvalidDataException>(() => Sample.SendAsync(source, output, default));
            Check(output.Length == 0, "Teilübertragung aus ungültiger Quelle");
            Check(!Directory.EnumerateFileSystemEntries(target).Any(), "Teilkopie nach Fehler");
        }

        await RejectSourceAsync();
        Directory.CreateDirectory(last);
        await RejectSourceAsync();
        Directory.Delete(last);
        foreach (byte[] bytes in new byte[][] { [4], [4, 5, 6], [4, 6] })
        {
            File.WriteAllBytes(last, bytes);
            await RejectSourceAsync();
        }
        File.WriteAllBytes(last, Last);
        var extra = Path.Combine(source, "extra.dat");
        File.WriteAllBytes(extra, First);
        await RejectSourceAsync();
        File.Delete(extra);

        Check(await Sample.IsVerifiedAsync(source, default), "Groß- und Kleinschreibung");
        Check(!await DriverSource.IsVerifiedAsync(source, default), "Testdaten als echter Treiber akzeptiert");
        await RejectAsync<InvalidDataException>(() => DriverSource.CopyLocalAsync(source, target, default));
        var canceled = new CancellationToken(canceled: true);
        await RejectAsync<OperationCanceledException>(() => Sample.IsVerifiedAsync(source, canceled));
        await RejectAsync<OperationCanceledException>(() => Sample.CopyLocalAsync(source, target, canceled));
        Check(!Directory.EnumerateFileSystemEntries(target).Any() && Directory.GetFiles(source).Length == 2,
            "Prüfung oder Abbruch hat Dateien hinterlassen");

        var firstCopy = await Sample.CopyLocalAsync(source, target, default);
        var secondCopy = await Sample.CopyLocalAsync(source, target, default);
        Check(firstCopy != secondCopy && ValidCopy(firstCopy) && ValidCopy(secondCopy), "Lokale Kopie");
    }

    // Die Verbindung zum Helfer durch einen Speicherstrom ersetzen.
    private static async Task CheckTransferAsync(string source, string target)
    {
        using var output = new MemoryStream();
        var canceled = new CancellationToken(canceled: true);
        await RejectAsync<OperationCanceledException>(() => Sample.SendAsync(source, output, canceled));
        Check(output.Length == 0, "Daten trotz Abbruch gesendet");
        await Sample.SendAsync(source, output, default);
        var bytes = output.ToArray();
        Check(bytes.SequenceEqual(First.Concat(Last)), "Übertragung enthält nur die Paketdaten in fester Reihenfolge");

        for (int length = 0; length < bytes.Length; length++)
        {
            using var partial = new MemoryStream(bytes, 0, length, writable: false);
            await RejectAsync<EndOfStreamException>(() => Sample.ReceiveAsync(partial, target, default));
        }
        for (int i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            using var damaged = new MemoryStream(changed);
            await RejectAsync<InvalidDataException>(() => Sample.ReceiveAsync(damaged, target, default));
        }
        using var input = new MemoryStream(bytes);
        await RejectAsync<OperationCanceledException>(() => Sample.ReceiveAsync(input, target, canceled));
        Check(!Directory.EnumerateFileSystemEntries(target).Any(), "Dateien nach unvollständigem oder ungültigem Empfang");

        input.Position = 0;
        var folder = await Sample.ReceiveAsync(input, target, default);
        Check(ValidCopy(folder) && await Sample.IsVerifiedAsync(folder, default), "Paket nach Empfang");
        Sample.RemoveStagedFiles(folder);
        Check(!Directory.EnumerateFileSystemEntries(target).Any(), "Temporäres Paket nicht entfernt");

        input.Position = 0;
        folder = await Sample.ReceiveAsync(input, target, default);
        var unrelated = Path.Combine(folder, "unrelated.dat");
        File.WriteAllBytes(unrelated, First);
        Sample.RemoveStagedFiles(folder);
        Check(Directory.GetFileSystemEntries(folder).SequenceEqual([unrelated]) &&
              File.ReadAllBytes(unrelated).SequenceEqual(First), "Nur eigene Paketdateien entfernen");
    }

    private static async Task CheckDownloadAsync(string target)
    {
        var before = Directory.GetFileSystemEntries(target).Length;
        using var damaged = new HttpClient(new FakeHttp("RTUWPSrvcLib.dll",
            _ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1020560]) }));
        await RejectAsync<InvalidDataException>(() => DriverSource.SaveAsync(target, damaged, default));
        using var missing = new HttpClient(new FakeHttp("RTUWPSrvcLib.dll", _ => new(HttpStatusCode.NotFound)));
        await RejectAsync<FileNotFoundException>(() => DriverSource.SaveAsync(target, missing, default));
        using var redirected = new HttpClient(new FakeHttp("RTUWPSrvcLib.dll", _ => new(HttpStatusCode.Redirect)));
        await RejectAsync<HttpRequestException>(() => DriverSource.SaveAsync(target, redirected, default));

        // Fehler erst nach der ersten gültigen Datei. Auch dann darf kein Ordner hinzukommen.
        foreach (byte[] bytes in new byte[][] { [4], [4, 5, 6], [4, 6] })
        {
            using var client = SampleClient(bytes);
            await RejectAsync<InvalidDataException>(() => Sample.SaveAsync(target, client, default));
        }
        Check(Directory.GetFileSystemEntries(target).Length == before, "Teildownload nach Fehler");
        using var valid = SampleClient(Last);
        await RejectAsync<OperationCanceledException>(() => Sample.SaveAsync(target, valid, new CancellationToken(true)));
        Check(ValidCopy(await Sample.SaveAsync(target, valid, default)), "Vollständiger Download");
    }

    private static HttpClient SampleClient(byte[] last) => new(new FakeHttp("TestA.dat", index =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(index == 0 ? First : last) }));

    private static bool ValidCopy(string folder) =>
        Path.GetFileName(folder).StartsWith(DriverSource.PackageFolder + "-", StringComparison.Ordinal) &&
        Directory.GetFiles(folder).Select(p => Path.GetFileName(p)).Order().SequenceEqual(["TestA.dat", "TestB.dat"]) &&
        File.ReadAllBytes(Path.Combine(folder, "TestA.dat")).SequenceEqual(First) &&
        File.ReadAllBytes(Path.Combine(folder, "TestB.dat")).SequenceEqual(Last);

    private static async Task RejectAsync<T>(Func<Task> operation) where T : Exception
    {
        try { await operation(); }
        catch (T) { return; }
        throw new InvalidOperationException("Erwarteter Treiberfehler fehlt: " + typeof(T).Name);
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Treiberquelle: " + step);
    }

    private sealed class FakeHttp(string first, Func<int, HttpResponseMessage> response) : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            const string url = "https://raw.githubusercontent.com/Justin1337/Quest-Air-Bridge/main/drivers/DWA-F18-1.27.831.2023/";
            var file = _index == 0 ? first : "TestB.dat";
            Check(_index < 2 && message.Method == HttpMethod.Get && message.RequestUri?.AbsoluteUri == url + file,
                "Unerwartete Anfrage oder abweichende Quelle");
            return Task.FromResult(response(_index++));
        }
    }
}
