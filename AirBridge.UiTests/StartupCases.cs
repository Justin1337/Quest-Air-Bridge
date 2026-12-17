using AirBridge.App;
using Launch = AirBridge.App.StartupSettings.Launch;

internal static class StartupCases
{
    private const string Exe = @"C:\Test Ordner\Übertragung\AirBridge.Quest3.exe";
    private const string Normal = "\"" + Exe + "\" --autostart";
    private const string Hidden = Normal + "-minimized";

    internal static void Run()
    {
        static bool UnexpectedCheck() => throw new InvalidOperationException("Unerwartete Rechteprüfung");
        Check(StartupSettings.LaunchMode(["--after-setup"], () => false) == Launch.Interactive,
            "Direktstart öffnet das Fenster auch bei minimiertem Autostart");
        Check(StartupSettings.LaunchMode(["--after-setup"], () => true) == Launch.ManualStartRequired,
            "Kein automatischer Start mit erhöhten Rechten");
        Check(StartupSettings.LaunchMode(["--autostart"], UnexpectedCheck) == Launch.Auto, "Normaler Autostart");
        Check(StartupSettings.LaunchMode(["--autostart-minimized"], UnexpectedCheck) == Launch.AutoMinimized,
            "Minimierter Start");
        foreach (var args in new string[][] { [], ["--AUTOSTART-MINIMIZED"],
                     ["--autostart-minimized "], ["--autostart-minimized", "extra"],
                     ["--session-guard", "--autostart-minimized"] })
            Check(StartupSettings.LaunchMode(args, UnexpectedCheck) == Launch.Interactive,
                "Nur die genaue Startoption akzeptieren");

        var store = new MemoryStore();
        StartupSettings Open() => new(store, () => Exe);
        var settings = Open();
        Check(settings.Read() == (false, false) && store.Writes == 0, "Lesen bleibt ohne Schreibzugriff");
        settings.Save(false, true);
        Check(store.Command is null && Open().Read() == (false, true), "Fensterwahl ohne Aktivierung merken");
        settings.Save(true, false);
        Check(store.Command == Normal && Open().Read() == (true, false), "Programm mit Leerzeichen korrekt registriert");
        settings.Save(true, true);
        Check(store.Command == Hidden && Open().Read() == (true, true), "Fensterwahl geändert");
        int before = store.Writes;
        settings.Save(true, true);
        Check(store.Writes == before, "Unveränderte Auswahl schreibt nicht erneut");
        settings.Save(false, true);
        Check(store.Command is null && Open().Read() == (false, true), "Deaktivieren erhält Fensterwahl");

        // Zwischen Anzeige und Klick wurde die Registrierung außerhalb der App entfernt.
        settings.Save(true, true);
        store.Command = null;
        before = store.Writes;
        Reject(() => settings.Save(true, false));
        Check(store.Command is null && store.Writes == before && settings.Read() == (false, true),
            "Keine automatische Reaktivierung");

        foreach (string foreign in new[] { "", Exe + " --autostart", Normal + " --extra",
                     "\"C:\\Anders\\AirBridge.Quest3.exe\" --autostart", "\"anderes.exe\" --autostart-minimized" })
        {
            store.Command = foreign;
            var other = Open();
            Reject(() => other.Read());
            Reject(() => other.Save(true, false));
            Reject(() => other.Save(false, false));
            Check(store.Command == foreign && store.Writes == before, "Fremder Eintrag bleibt erhalten");
        }

        store.Command = null;
        foreach (string? path in new string?[] { null, "AirBridge.Quest3.exe", @"C:\Test\dotnet.exe",
                     @"C:\" + new string('a', 240) + @"\AirBridge.Quest3.exe",
                     "C:\\Test\" --extra \\AirBridge.Quest3.exe" })
            Reject(() => new StartupSettings(store, () => path).Save(true, false));
        Check(store.Writes == before, "Ungültige EXE löst keinen Schreibzugriff aus");
    }

    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Autostart hätte die Änderung ablehnen müssen.");
    }

    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException("Autostart: " + step);
    }

    internal sealed class MemoryStore : StartupSettings.IStore
    {
        internal string? Command;
        internal int Writes;
        private bool? _preference;

        public string? ReadCommand() => Command;
        public bool? ReadMinimized() => _preference;
        public void WriteMinimized(bool minimized) { _preference = minimized; Writes++; }
        public void ReplaceCommand(string? expected, string? next)
        {
            if (Command != expected) throw new InvalidOperationException();
            Command = next;
            Writes++;
        }
    }
}
