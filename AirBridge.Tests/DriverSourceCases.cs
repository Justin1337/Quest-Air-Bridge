using AirBridge.Core;

internal static class DriverSourceCases
{
    internal static void Run()
    {
        var path = Directory.CreateTempSubdirectory("Quest-Driver-Test-");
        try
        {
            using var client = new HttpClient(new DamagedFile());
            try
            {
                DriverSource.SaveAsync(path.FullName, client, CancellationToken.None).GetAwaiter().GetResult();
                throw new InvalidOperationException("Defekter Treiber akzeptiert.");
            }
            catch (InvalidDataException) { }
            if (path.EnumerateFileSystemInfos().Any())
                throw new InvalidOperationException("Dateien trotz falscher Prüfsumme gespeichert.");
        }
        finally { path.Delete(); }
    }

    private sealed class DamagedFile : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[1020560])
            });
    }
}
