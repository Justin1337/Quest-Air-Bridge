using AirBridge.Core;

if (args is not [var source, var parent]) return 2;

try
{
    // Nur die geprüften Bytes übernehmen. Ein vorhandenes Ziel bleibt unberührt.
    var package = await DriverSource.CopyLocalAsync(source, parent, CancellationToken.None);
    Directory.Move(package, Path.Combine(parent, DriverSource.PackageFolder));
    return 0;
}
catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
