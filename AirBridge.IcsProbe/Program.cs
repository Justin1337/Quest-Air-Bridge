using System.IO.Pipes;
using System.Security.Principal;
using System.Text.RegularExpressions;
using AirBridge.Core;

namespace AirBridge.IcsProbe;

internal static partial class Program
{
    // Nur dieser feste Aufruf ist erlaubt. Es gibt keine Befehle für
    // Start/Stop, Treiber, Registry, Firewall oder beliebige Dateipfade.
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 4 || args[0] != "--pipe" || args[2] != "--nonce" ||
            !PipeNamePattern().IsMatch(args[1]) || !NoncePattern().IsMatch(args[3]))
            return 3;

        // Auch wenn das EXE irrtümlich ohne UAC gestartet würde, darf sein
        // Ergebnis nicht als erhöhte Vollprüfung gelten.
        using var identity = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            return 3;

        // Ein blockierender COM-Aufruf darf keinen dauerhaft erhöhten Prozess
        // hinterlassen. Ein abgebrochener Antwortsatz sperrt den Start im Client.
        using var deadline = new Timer(_ => Environment.Exit(4), null,
            TimeSpan.FromSeconds(20), Timeout.InfiniteTimeSpan);
        try
        {
            var nonce = Convert.FromHexString(args[3]);
            using var pipe = new NamedPipeClientStream(".", args[1], PipeDirection.Out);
            pipe.Connect(5000);

            // Die vorhandene Core-Prüfung liest alle ICS-Verbindungen und
            // IPv4-Präfixe. Sie ruft niemals EnableSharing/DisableSharing auf.
            var inspection = IcsShareInspector.Inspect();
            IcsProbeWire.Write(pipe, nonce, inspection);
            return inspection.State switch
            {
                IcsInspectionState.Clear => 0,
                IcsInspectionState.Conflict => 2,
                _ => 3
            };
        }
        catch
        {
            // Keine Rohdiagnose und keine Ausnahme über ein erhöhtes Fenster.
            // Ohne vollständige und authentisierte Antwort startet die GUI nie.
            return 3;
        }
    }

    [GeneratedRegex("^AirBridgeQuest3-Ics-[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex PipeNamePattern();

    [GeneratedRegex("^[0-9A-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex NoncePattern();
}
