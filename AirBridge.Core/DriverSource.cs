using System.Net.Http;
using System.Security.Cryptography;

namespace AirBridge.Core;

// Nur auf ausdrücklichen Wunsch. Die zehn Prüfsummen stammen aus dem
// kontrollierten Treiberstand. Keine Binärdatei gehört zum Setup.
public static class DriverSource
{
    private const string BaseUrl = "https://raw.githubusercontent.com/AlanBacker/VR-AirBridge-Hotspot/62bb80a814e414c87fa29324850c0d798fc9e0f8/src/VRAirBridge.App/driver/";
    private static readonly (string Name, int Size, string Digest)[] Files =
    [
        ("RTUWPSrvcLib.dll", 1020560, "68D8625AF3A5FFC85E66DE0D33DDF5F54401D35CFFE7A164B33821F10AE21B8F"),
        ("RTUWPSrvcMain.exe", 1015440, "8F1C32501551EB8D35378BD035220D1075E5C220C2C1C3F467CEFFFD50240504"),
        ("RTUWPUsbSwExt.dll", 1039504, "E561448576E1055B12083ED611A16C4A6A4DA01FEA192EE95EBE0028282F2F74"),
        ("RTUWPWlanExt.dll", 965664, "536364BB62443993B5F0A1C7B2376DEE7C4541E97E9A7FB342CC6F2CD457A793"),
        ("Rtlihvs.dll", 1186448, "392F42A8DEBE4AEED51BA8C5E8E0DB127264E764EF04920D3D1B9B93E381359F"),
        ("TXPWR_ByRate.txt", 2383, "92EBC39AF6B6E583B6FBA81C43709DE55285D75BBCF6F3493E99E83D4884ED9A"),
        ("TXPWR_LMT.txt", 21469, "5A6C85B9BC80AE62392D5DCC93619DB6315AC8C241CB03472A2D244D5B2667CC"),
        ("netrtwlanufb.cat", 14371, "102338DBABE7D4CDF9EA9AE56FB2C07CD34C2D6A6917E3077EE542FAE8187E87"),
        ("netrtwlanufb.inf", 113654, "A102017CD56550F3C72E063D44BB5A8C45E839482267346C1D1681297986928B"),
        ("rtwlanufb.sys", 6541968, "E1C816B3501F170A6CE1987AA616843F00BD1870EB87007A774704E88B09AC0B"),
    ];

    public static async Task<string> DownloadAsync(string parent, CancellationToken token)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        return await SaveAsync(parent, client, token).ConfigureAwait(false);
    }

    internal static async Task<string> SaveAsync(string parent, HttpClient client, CancellationToken token)
    {
        var folder = Path.Combine(parent, $"DWA-F18-1.27.831.2023-{Guid.NewGuid():N}");
        if (!Directory.Exists(parent) || Path.Exists(folder)) throw new IOException(parent);
        // Zuerst alle Inhalte prüfen. Ein fehlgeschlagener Download schreibt
        // weder einen halben Treiber noch ein ausführbares Programm auf die Platte.
        var verified = new List<(string Name, byte[] Data)>();
        foreach (var (name, size, hash) in Files)
        {
            using var response = await client.GetAsync(BaseUrl + name, HttpCompletionOption.ResponseHeadersRead,
                token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var buffer = new byte[size];
            await stream.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
            if (await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0 ||
                Convert.ToHexString(SHA256.HashData(buffer)) != hash)
                throw new InvalidDataException($"SHA-256 / {name}");
            verified.Add((name, buffer));
        }

        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(folder);
        foreach (var (name, data) in verified)
        {
            await using var output = new FileStream(Path.Combine(folder, name), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
            await output.WriteAsync(data, token).ConfigureAwait(false);
        }
        return folder;
    }
}
