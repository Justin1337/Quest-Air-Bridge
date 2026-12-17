using System.Diagnostics;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using AirBridge.Core;
using Windows.Networking.NetworkOperators;

// Kleiner Testläufer ohne fremde Testpakete. Die normalen Fälle prüfen die
// Hardwarekennung; --hardware ergänzt eine lesende Integration mit SetupAPI,
// Registry und der tatsächlichen Windows-Netzwerkschnittstellenliste.
if (GuardCases.TryRunChild(args, out var guardCode)) return guardCode;
if (args is ["--verify-driver", var source])
    return DriverSource.IsVerifiedAsync(source, CancellationToken.None).GetAwaiter().GetResult() ? 0 : 1;
if (args is ["--test-driver-transfer", var folder])
{
    DriverSourceCases.TransferAsync(folder).GetAwaiter().GetResult();
    Console.WriteLine("Alle zehn Dateien über die lokale Testverbindung verifiziert und temporäre Kopie entfernt.");
    return 0;
}
if (args is ["--stage-driver", var localDriver, var parent])
{
    // Nur ein frisches Ziel und die bereits geprüften Bytes in das optionale Setup übernehmen.
    var package = DriverSource.CopyLocalAsync(localDriver, parent, CancellationToken.None).GetAwaiter().GetResult();
    Directory.Move(package, Path.Combine(parent, DriverSource.PackageFolder));
    return 0;
}
// Zweiter Durchlauf mit dem Windows-GUI-Subsystem, wie bei der WPF-App.
if (args is ["--guard-window-test"])
{
    try { GuardCases.Run(); return 0; }
    catch { return 1; }
}
if (args is ["--benchmark"]) return TrafficBenchmark.Run();
if (args is ["--process-benchmark"]) return ProcessBenchmark.Run();
if (args.Length == 3 && args[0] == "--ipc-child")
{
    using var client = new NamedPipeClientStream(".", args[1], PipeDirection.Out);
    client.Connect(5000);
    using var serialized = new MemoryStream();
    IcsProbeWire.Write(serialized, Convert.FromHexString(args[2]),
        new IcsInspection(IcsInspectionState.Clear, "IPC-Test"));
    client.Write(serialized.ToArray());
    return 0;
}

var hardware = args.Contains("--hardware", StringComparer.OrdinalIgnoreCase);
var tests = new List<(string Name, Action Run)>
{
    ("DWA-F18-Hardwarekennung und Grenzfälle", HardwareIdCases),
    ("PnP-Netzwerkliste: Kennungsreihenfolge, Rückfall und Speicherbedarf", NetworkIdCases),
    ("Treiberinstallation nur bei eindeutiger DWA-F18 mit fehlendem oder älterem Treiber", DriverDetectionCases),
    ("Datenrate nur für dieselbe laufende Sitzung", TrafficCases),
    ("Zeitgewichteter Verlauf und Messlücken", TrafficHistoryCases.Run),
    ("Leistungsmodus und Wiederherstellung mit Testdaten", PerformanceCases.Run),
    ("Manuell gesetzte Prioritäten während eines Fokuswechsels", PerformanceCases.FocusPriorityOverrides),
    ("Energieplan bei Netzwechsel, externer Wahl und Fehlern", PerformanceCases.PlanDecisions),
    ("Wiederanlauf der Rücknahme an 64 Unterbrechungspunkten", PerformanceResumeCases.Run),
    ("Lesende Prozessauswahl und Zuordnung", ProcessBenchmark.Check),
    ("Sitzungswächter bei Stopp und Prozessabbruch", GuardCases.Run),
    ("VPN-Hinweis und geschützter Installationspfad", TroubleshootingCases),
    ("Ordnerwahl für GUI und fester Pfad für Admin-Helfer", InstallLocationCases),
    ("Treiberpaket, Übertragung, Sicherung und Rücknahme", DriverSourceCases.Run),
    ("Englische Statusmeldungen und unveränderte Gerätedaten", BridgeTextCases.Run),
    ("Senderverlust, Internetanzeige und verspätete Abschlüsse", LifecycleCases.Run),
    ("Routenname, Rückfall und VPN-Diagnose", RouteCases.Run),
    ("Start abbrechen und verspätete Windows-Antworten zuordnen", StartCancellationCases.Run),
    ("Standby trennt Sitzungsaufträge und Datenverlauf", SessionContinuityCases.Run),
    ("Kurzbericht enthält nur vorgegebene Befunde", DiagnosticReportCases.Run),
    ("Hotspot ohne Geräte und automatische Abschaltung", DiagnosticReportCases.EmptyHotspot),
    ("Kompatibilitätsmodus akzeptiert nur den bestätigten 5-GHz-Namen", ProfileCases),
    ("WinRT-Adapterwahl nur über eindeutige PnP-GUID", UniqueGuidSelection),
    ("Funkprüfung nutzt ausschließlich einen eindeutigen zweiten Adapter", BeaconReceiverCases),
    ("WinRT nur bei nicht gestartetem gezieltem WLAN-Scan", BeaconRefreshCases),
    ("Vorprüfung erfordert einen neuen Bericht des gewählten Empfängers", BeaconReportCases),
    ("Funkprüfung akzeptiert nur einen eindeutigen 5-GHz-Empfang", BeaconFrequencyCases),
    ("Empfang gehört zur aktuellen Sitzung und zum gewählten WLAN", NativeReceptionCases),
    ("Sender bleibt trotz Windows-Filter eindeutig, zwei DWA-Kinder werden abgelehnt", SenderMirrorCases),
    ("Besitzregel verlangt Start-Erfolg und aktiven Hotspot", StartOwnershipCases),
    ("ICS-Helfer-Protokoll lehnt manipulierte Antworten ab", IcsProbeWireCases),
    ("ICS-Pipe authentisiert auch sofort beendeten Client", IcsPipeExitRace)
};
if (hardware)
{
    tests.Add(("DWA-F18 unabhängig vom Netzwerktreiber über USB erkennen", () =>
        Require(PnpNetworkAdapter.UsbPresent(), "USB-Zuordnung fehlt.")));
    tests.Add(("Präsente DWA-F18: PnP-zu-Netzwerkschnittstellen-GUID", PresentDeviceMapsToUniqueWirelessInterface));
    tests.Add(("Windows-Hotspot-API für die aktuelle Version", () =>
        Require(HotspotMode.Available, "Erforderliche Hotspot-API fehlt.")));
}

var failures = 0;
foreach (var (name, run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"OK: {name}");
    }
    catch (Exception error)
    {
        failures++;
        // PnP-Ausnahmen können USB-Seriennummern enthalten. Im Testprotokoll
        // erscheint deshalb nur der Fehlertyp, keine rohe Gerätekennung.
        Console.WriteLine($"FEHLER: {name} ({error.GetType().Name})");
    }
}

Console.WriteLine($"Tests: {tests.Count}, Fehler: {failures}");
return failures == 0 ? 0 : 1;

static void ProfileCases()
{
    const string name = "Test-5";
    Require(HotspotMode.Matches(name, name, TetheringWiFiBand.FiveGigahertz), "Passendes Profil abgelehnt.");
    Require(!HotspotMode.Matches(name, name.ToLowerInvariant(), TetheringWiFiBand.FiveGigahertz), "Fremder Name akzeptiert.");
    Require(!HotspotMode.Matches(name, null, TetheringWiFiBand.FiveGigahertz), "Fehlendes Profil akzeptiert.");
    Require(!HotspotMode.Matches("", "", TetheringWiFiBand.FiveGigahertz), "Leerer Name akzeptiert.");
    Require(!HotspotMode.Matches(name, name, TetheringWiFiBand.Auto), "Automatisches Band akzeptiert.");
    Require(!HotspotMode.Matches(name, name, TetheringWiFiBand.TwoPointFourGigahertz), "2,4 GHz akzeptiert.");
}

static void SenderMirrorCases()
{
    var child = Guid.NewGuid();
    var second = Guid.NewGuid();
    bool Parent(Guid id) => id == child || id == second;
    var matches = Enumerable.Range(0, 4).Select(_ => (Guid.NewGuid(), false)).ToList();
    matches.Add((Guid.NewGuid(), true));
    Require(AdapterSelection.SelectSender(matches, Parent) is null, "Fremder Sender akzeptiert.");
    matches.Add((child, true));
    Require(AdapterSelection.SelectSender(matches, Parent) == child, "Windows-Filter blockieren den echten Sender.");
    matches.Add((second, true));
    Require(AdapterSelection.SelectSender(matches, Parent) is null, "Mehrere passende Kinder sind nicht eindeutig.");
}

static void NativeReceptionCases()
{
    var entry = new byte[360];
    byte[] ssid = "Quest-Test"u8.ToArray();
    BitConverter.GetBytes(ssid.Length).CopyTo(entry, 0);
    ssid.CopyTo(entry, 4);
    Convert.FromHexString("021122334455").CopyTo(entry, 40);
    BitConverter.GetBytes(101L).CopyTo(entry, 80);
    BitConverter.GetBytes(5_180_000).CopyTo(entry, 92);
    var received = NativeBeacon.Decode(entry, ssid, 100, 103);
    Require(received is { Verified: true, Bssid: "021122334455" }, "Kanal 36 nicht bestätigt.");
    Require(NativeBeacon.Decode(entry, ssid, 102, 110) is null, "Alte Sitzung fälschlich übernommen.");
    Require(NativeBeacon.Decode(entry, ssid, 99, 100) is null, "Zeitstempel aus der Zukunft akzeptiert.");
    Require(NativeBeacon.Decode(entry, "Quest-Teil"u8, 100, 103) is null, "Anderes Netz akzeptiert.");
    Require(NativeBeacon.Decode(entry.AsSpan(0, 95), ssid, 100, 103) is null, "Unvollständige Daten akzeptiert.");
    BitConverter.GetBytes(2_412_000).CopyTo(entry, 92);
    Require(NativeBeacon.Decode(entry, ssid, 100, 103) is { State: BeaconState.WrongBand },
        "Ausweichkanal im 2,4-GHz-Band übersehen.");
}

static void TrafficCases()
{
    var id = Guid.NewGuid();
    var session = new BridgeController();
    void Next() => session.RecordTraffic(id, 1 + Stopwatch.Frequency, 1_000_200, 500_300);
    session.RecordTraffic(id, 1, 200, 300);
    Next();
    var first = session.ReadTraffic();
    var text = first?.Replace(',', '.');
    Require(text == "↑ 8.0 Mbit/s    ↓ 4.0 Mbit/s", $"Unerwartete Datenrate {text}");
    Require(ReferenceEquals(first, session.ReadTraffic()), "Identisches Intervall doppelt formatiert");
    session.ResetTraffic();
    Next();
    Next();
    Require(session.ReadTraffic() is null, "Kein Wert ohne Zeitdifferenz");
    session.RecordTraffic(Guid.NewGuid(), 1, 200, 300);
    Next();
    Require(session.ReadTraffic() is null, "Kein Vergleich über Sendergrenzen");
    session.ResetTraffic();
    session.RecordTraffic(id, 1, long.MaxValue, 300);
    Next();
    Require(session.ReadTraffic() is null, "Zählerreset");
}

static void TroubleshootingCases()
{
    Require(BridgeController.LooksLikeTunnel(NetworkInterfaceType.Ethernet, "WireGuard Tunnel") &&
        !BridgeController.LooksLikeTunnel(NetworkInterfaceType.Ethernet, "Hyper-V Virtual Ethernet Adapter"),
        "Tunnelhinweis darf virtuelle Switches nicht pauschal als VPN erkennen.");
    var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Quest Air Bridge Desktop");
    Require(ElevatedIcsProbe.IsInstalledGui(root, Path.Combine(root, "AirBridge.Quest3.exe")) &&
        !ElevatedIcsProbe.IsInstalledGui(root, Path.Combine(root, "sub", "AirBridge.Quest3.exe")) &&
        !ElevatedIcsProbe.IsInstalledGui(root, Path.Combine(root, "..", "AirBridge.Quest3.exe")) &&
        !ElevatedIcsProbe.IsInstalledGui(root, null), "Falscher Helferpfad akzeptiert.");
}

static void InstallLocationCases()
{
    const string custom = @"D:\Eigene Programme\VR mit Leerzeichen\";
    const string app = custom + "AirBridge.Quest3.exe";
    var helper = ElevatedIcsProbe.ClassicHelperRoot;
    Require(ElevatedIcsProbe.IsInstalledGui(custom, app), "Benutzerziel mit Abschlusstrenner abgewiesen.");
    Require(ElevatedIcsProbe.IsInstalledGui(custom.TrimEnd('\\'), app), "Benutzerziel abgewiesen.");
    Require(!ElevatedIcsProbe.IsInstalledGui(custom, helper + @"\AirBridge.Quest3.exe") &&
        !ElevatedIcsProbe.IsInstalledGui(@"\\server\share", @"\\server\share\AirBridge.Quest3.exe") &&
        !ElevatedIcsProbe.IsInstalledGui("VR", @"VR\AirBridge.Quest3.exe") &&
        !ElevatedIcsProbe.IsInstalledGui(@"D:\", @"D:\AirBridge.Quest3.exe"), "Falsches GUI-Ziel akzeptiert.");
    Require(helper == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Quest Air Bridge Desktop"), "Admin-Helfer darf dem gewählten GUI-Ziel nicht folgen.");
}

static void HardwareIdCases()
{
    var accepted = new[]
    {
        @"USB\VID_2001&PID_3323",
        @"USB\VID_2001&PID_3323&REV_0000",
        @"USB\VID_2001&PID_3323\seriennummer",
        @"usb\vid_2001&pid_3323"
    };
    var rejected = new[]
    {
        @"USB\VID_2001&PID_3321",
        @"USB\VID_2001&PID_3324",
        @"USB\VID_2002&PID_3323",
        @"USB\VID_2001&PID_33230",
        @"USB\VID_2001&PID_3323X",
        @"PCI\VID_2001&PID_3323"
    };
    foreach (var id in accepted)
        Require(PnpNetworkAdapter.IsMatchingUsbId(id), "Eine echte DWA-F18-Kennung wurde abgelehnt.");
    foreach (var id in rejected)
        Require(!PnpNetworkAdapter.IsMatchingUsbId(id), "Eine fremde Kennung wurde akzeptiert.");
}

static void NetworkIdCases()
{
    const string target = @"USB\VID_2001&PID_3323";
    const string instance = target + @"\test";
    const string first = @"usb\vid_2001&pid_3323&rev_0002";
    const string unrelated = @"PCI\VEN_1234&DEV_5678";
    const string others = unrelated + "\0" + @"USB\VID_2001&PID_3321" + "\0\0";

    // Bisherige Erkennung als Referenz. Die erste passende Hardware-ID
    // hat Vorrang vor der Instanz, inklusive ihrer Originalschreibweise.
    static string? Reference(string? ids, string device) =>
        ids?.Split('\0', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(PnpNetworkAdapter.IsMatchingUsbId)
        ?? (PnpNetworkAdapter.IsMatchingUsbId(device) ? device : null);

    foreach (var ids in new string?[] {
        null, "", "\0\0", others, target, first, "X" + target,
        target + "0\0" + target + "X", "\0" + first + "\0\0" + target + "\0",
        others + target + "X\0" + first, target + "\0" + target, instance + "\0" + first })
    foreach (var device in new[] { unrelated, instance, target + "0" })
        Require(PnpNetworkAdapter.SelectNetworkId(ids, device) == Reference(ids, device),
            "Die Auswahl aus der Hardwareliste weicht vom bisherigen Vergleich ab.");

    long Allocated(Func<string?, string, string?> select)
    {
        _ = select(others, unrelated);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 256; i++)
            Require(select(others, unrelated) is null, "Fremde Netzwerkkarte angenommen.");
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    var previous = Allocated(Reference);
    var current = Allocated(PnpNetworkAdapter.SelectNetworkId);
    Console.WriteLine($"PnP-ID-Auswahl für 256 simulierte Fremdgeräte: {previous} → {current} Bytes zugewiesen.");
    Require(current < previous, "Speicherbedarf der ID-Auswahl nicht gesunken.");
}

static void DriverDetectionCases()
{
    const string id = @"USB\VID_2001&PID_3323";
    const string instance = id + @"\test";
    const string ids = id + "&REV_0001\0" + id + "\0\0";
    const uint problem = 0x400, started = 8;
    static IEnumerable<DriverTarget> Interrupted()
    {
        yield return new("test", new(DriverState.Missing, null), null);
        throw new InvalidOperationException();
    }

    DriverInfo Read(DriverState state, string? version) => DriverDetection.Read(
        [DriverDetection.Resolve(instance, state, true, version, "oem2.inf")], out _);
    Require(DriverDetection.Read([], out var absent).State == DriverState.Absent && absent is null,
        "Kein angeschlossenes Gerät.");
    var missing = DriverDetection.Resolve(instance, DriverState.Missing, false, null, null);
    Require(DriverInstallation.CheckHotspot(DriverState.Missing, () => throw new InvalidOperationException()) == null &&
        DriverInstallation.CheckHotspot(DriverState.Ready, () => null) == null &&
        DriverInstallation.CheckHotspot(DriverState.Ready, () => "active") == DriverResult.HotspotActive &&
        DriverInstallation.CheckHotspot(DriverState.Ready, () => throw new InvalidOperationException()) == DriverResult.HotspotUnknown,
        "Hotspotprüfung unterscheidet Code 28, freie, belegte und unlesbare Schnittstellen.");
    Require(missing.Info.CanInstall && missing.Info.Installed is null && missing.InfName is null,
        "Fehlender Treiber erhält keine fremde Version.");
    Require(DriverDetection.Read([missing, missing with { InstanceId = "test2" }], out var multiple)
        .State == DriverState.Multiple && multiple is null, "Zwei Geräte dürfen keine Installation erlauben.");
    Require(DriverDetection.Read(Interrupted(), out var partial).State == DriverState.Unknown && partial is null,
        "Abgebrochene Geräteabfrage.");
    var current = DriverSource.Version.ToString();
    var bound = DriverDetection.Resolve(instance, DriverState.Ready, true, current, "OEM42.INF");
    Require(DriverDetection.Read([bound], out var single).State == DriverState.Ready && single == bound &&
        bound.InfName == "oem42.inf", "Exakte INF-Zuordnung.");
    foreach (var state in new[] { DriverState.Missing, DriverState.OtherProblem })
    {
        var failed = DriverDetection.Resolve(instance, state, true, current, "oem42.inf");
        Require(failed.Info.State == DriverState.OtherProblem && !failed.Info.CanInstall &&
            failed.Info.Installed == DriverSource.Version && failed.InfName == "oem42.inf",
            "Ein Treibereintrag trotz Startfehler ist keine Erstinstallation.");
    }
    foreach (var inf in new string?[] { null, "", "oem.inf", "oem1.inf.bak", @"..\oem2.inf", "oem1a.inf", "oem٢.inf" })
    {
        var invalid = DriverDetection.Resolve(instance, DriverState.Ready, true, "1.0.0.0", inf);
        Require(invalid.InfName is null && !invalid.Info.CanInstall, "Unklare INF sperrt Update.");
    }
    Require(!DriverDetection.Resolve(instance, DriverState.Ready, false, "1.0.0.0", "oem2.inf").Info.CanInstall,
        "Keine Aktualisierung ohne Gerätezuordnung.");
    // Nur die Entscheidungsfunktion prüfen. Keine Treiberänderung aus dem Test heraus.
    Require(PnpNetworkAdapter.CanRemoveBinding(bound, instance) &&
        !PnpNetworkAdapter.CanRemoveBinding(bound, id + @"\test2") &&
        !PnpNetworkAdapter.CanRemoveBinding(bound with { InfName = null }, instance) &&
        !PnpNetworkAdapter.CanRemoveBinding(bound with { Info = new(DriverState.Ready, new Version(1, 0, 0, 0)) }, instance) &&
        !PnpNetworkAdapter.CanRemoveBinding(missing, instance), "Rücknahme auf dieselbe Instanz und Version begrenzen.");
    foreach (var state in new[] { DriverState.Disabled, DriverState.Unknown, DriverState.OtherProblem })
        Require(!Read(state, "1.1.1.1").CanInstall, "Keine Installation bei unklarem oder deaktiviertem Gerät.");
    foreach (var (value, update) in new[] { ("1.27.831.2022", true), ("1.9.999.9999", true),
        ("1.27.831.2023", false), ("1.27.831.2024", false), ("1.27.1000.1", false), ("2.0.0.0", false) })
    {
        var info = Read(DriverState.Ready, value);
        Require(info.Installed == Version.Parse(value) && info.CanInstall == update,
            "Vierstellige Treiberversion numerisch vergleichen.");
    }
    foreach (var value in new string?[] { null, "", "1.0", "1.27.831", "1.2.3.4.5", "1.2.3.4 (Realtek)",
        "1. 2.3.4", "1.2.3.+4", "1.2.3.65536", "1.2.3.4\0" })
    {
        var info = Read(DriverState.Ready, value);
        Require(info is { State: DriverState.Ready, Installed: null, CanInstall: false },
            "Unklare Version sperrt das Update.");
    }

    DriverState Status(uint flags, uint code, bool network = false) =>
        PnpNetworkAdapter.ClassifyUsb(instance, ids, flags, code, network);
    Require(Status(problem, 28) == DriverState.Missing, "Code 28 ohne Netzwerkklasse.");
    Require(Status(problem, 22) == DriverState.Disabled, "Deaktiviertes Gerät.");
    Require(Status(problem, 10) == DriverState.OtherProblem, "Fehlgeschlagener Gerätestart.");
    Require(Status(0, 28) == DriverState.OtherProblem, "Problemcode ohne Statusbit.");
    Require(Status(problem | started, 28) == DriverState.Unknown, "Widersprüchliche Statusbits.");
    Require(Status(started, 0) == DriverState.OtherProblem, "Fremde Geräteklasse.");
    Require(Status(started, 0, true) == DriverState.Ready, "Gestarteter Netzwerktreiber.");
    Require(PnpNetworkAdapter.ClassifyUsb(instance.ToLowerInvariant(), ids.ToLowerInvariant(), problem, 28, false)
        == DriverState.Missing, "Groß- und Kleinschreibung.");
    const string other = @"USB\VID_2001&PID_3321";
    Require(PnpNetworkAdapter.ClassifyUsb(other + @"\test", ids, problem, 28, false) == DriverState.Unknown,
        "Abweichende Instanz trotz passender Hardware-ID.");
    foreach (var list in new string?[] { null, "", other, id + "&REV_0001", id + "0", "x" + id, other + "\0" + id + "X" })
        Require(PnpNetworkAdapter.ClassifyUsb(instance, list, problem, 28, false) == DriverState.Unknown,
            "Fehlende oder uneindeutige Hardware-ID.");
}

static void PresentDeviceMapsToUniqueWirelessInterface()
{
    var device = PnpNetworkAdapter.Find() ??
        throw new InvalidOperationException("DWA-F18 ist nicht angeschlossen.");
    Require(PnpNetworkAdapter.IsMatchingUsbId(device.HardwareId), "PnP-Hardwarekennung passt nicht.");
    Require(device.IsStarted && device.ProblemCode is null, "PnP-Gerät ist nicht fehlerfrei gestartet.");
    var info = DriverDetection.Read();
    Require(info is { State: DriverState.Ready, Installed: not null } &&
        Version.TryParse(device.RawDriverVersion, out var actual) && info.Installed == actual,
        "Treiberprüfung erkennt die installierte Version nicht.");
    var target = DriverDetection.ReadTarget();
    Require(target is { InfName: not null } && target.Info == info &&
        target.InstanceId.Equals(device.DeviceInstanceId, StringComparison.OrdinalIgnoreCase),
        "Treiberversion und INF sind nicht demselben angeschlossenen Gerät zugeordnet.");
    Require(device.InterfaceGuid != Guid.Empty, "PnP-Netzwerk-GUID fehlt.");

    // Eine echte PnP→NIF-Zuordnung schützt gegen die Auswahl des normalen
    // WLAN-Adapters allein anhand von Anzeigename oder Listenreihenfolge.
    var matches = NetworkInterface.GetAllNetworkInterfaces()
        .Where(network => Guid.TryParse(network.Id, out var guid) && guid == device.InterfaceGuid)
        .ToArray();
    Require(matches.Length == 1, "Die PnP-GUID hat nicht genau eine Netzwerkschnittstelle.");
    Require(matches[0].NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
        "Die PnP-GUID gehört nicht zu einer WLAN-Schnittstelle.");
}

static void UniqueGuidSelection()
{
    // Künstliche GUIDs: Keine echten Gerätekennungen gehören ins Repository.
    var target = Guid.Parse("11111111-1111-4111-8111-111111111111");
    var normalWifi = Guid.Parse("22222222-2222-4222-8222-222222222222");
    var another = Guid.Parse("33333333-3333-4333-8333-333333333333");

    // Der normale WLAN-Adapter kann zuerst oder zuletzt in WinRT stehen.
    // In beiden Fällen muss ausschließlich die PnP-GUID gewählt werden.
    Require(AdapterSelection.FindUniqueTargetIndex(target, [normalWifi, another, target]) == 2,
        "Bei fremdem erstem Adapter wurde nicht die DWA-F18 gewählt.");
    Require(AdapterSelection.FindUniqueTargetIndex(target, [target, normalWifi]) == 0,
        "Die DWA-F18 wurde in anderer Listenreihenfolge nicht gewählt.");
    RequireThrows<InvalidOperationException>(
        () => AdapterSelection.FindUniqueTargetIndex(target, [normalWifi, another]),
        "Ohne PnP-GUID-Treffer wurde dennoch ein Adapter gewählt.");
    RequireThrows<InvalidOperationException>(
        () => AdapterSelection.FindUniqueTargetIndex(target, [target, normalWifi, target]),
        "Bei doppelter Ziel-GUID wurde dennoch ein Adapter gewählt.");
    RequireThrows<InvalidOperationException>(
        () => AdapterSelection.FindUniqueTargetIndex(Guid.Empty, [Guid.Empty, normalWifi]),
        "Eine leere PnP-GUID wurde akzeptiert.");
}

static void BeaconReceiverCases()
{
    var target = Guid.NewGuid();
    var wlan = Guid.NewGuid();
    var lan = Guid.NewGuid();
    var other = Guid.NewGuid();
    Require(BeaconVerifier.ReceiverIndex([target, other, wlan], wlan, target) == 2,
        "Bekannter WLAN-Uplink wurde nicht als Empfänger gewählt.");
    Require(BeaconVerifier.ReceiverIndex([wlan, target], lan, target) == 0,
        "Einzelner WLAN-Empfänger bei LAN-Uplink wurde nicht erkannt.");
    foreach (var ids in new Guid[][] { [target], [target, wlan, wlan], [target, wlan, other], [target, target, wlan], [wlan] })
        Require(BeaconVerifier.ReceiverIndex(ids, lan, target) == -1, "Unklare oder fehlende Empfängerzuordnung akzeptiert.");
    Require(BeaconVerifier.ReceiverIndex([wlan, target], target, target) == -1,
        "DWA-F18 als eigener Uplink akzeptiert.");
}

static void BeaconRefreshCases()
{
    var receiver = Guid.Parse("22222222-2222-4222-8222-222222222222");
    var other = Guid.Parse("33333333-3333-4333-8333-333333333333");
    int calls = 0;
    BeaconVerifier.ScanSource Select(Task<bool> result, Func<Guid>? current = null, CancellationToken token = default) =>
        BeaconVerifier.SelectScanAsync(receiver, current ?? (() => receiver), () => { calls++; return result; }, token)
            .GetAwaiter().GetResult();

    Require(Select(Task.FromResult(true)) == BeaconVerifier.ScanSource.Native &&
            Select(Task.FromResult(false)) == BeaconVerifier.ScanSource.WinRT && calls == 2,
        "Gezielter Scan oder Ersatzweg falsch gewählt.");
    Require(Select(Task.FromResult(false), () => other) == BeaconVerifier.ScanSource.Changed && calls == 2,
        "Gezielter Scan auf falschem Empfänger.");
    foreach (var complete in new[] { false, true })
    {
        int reads = 0;
        Require(Select(Task.FromResult(complete), () => ++reads == 1 ? receiver : other)
            == BeaconVerifier.ScanSource.Changed, "Empfängerwechsel während des Scans übersehen.");
    }

    var canceled = new CancellationToken(true);
    RequireThrows<OperationCanceledException>(() => Select(Task.FromResult(false), token: canceled),
        "Abgebrochene Anfrage gestartet.");
    Require(calls == 4, "Scan nach Abbruch gestartet.");
    RequireThrows<OperationCanceledException>(() => Select(Task.FromCanceled<bool>(canceled)),
        "WinRT nach nativem Abbruch.");
    RequireThrows<TimeoutException>(() => Select(Task.FromException<bool>(new TimeoutException())),
        "WinRT nach fehlender Abschlussmeldung.");
    RequireThrows<UnauthorizedAccessException>(() => Select(Task.FromException<bool>(new UnauthorizedAccessException())),
        "WinRT trotz fehlender Berechtigung.");

    using var stop = new CancellationTokenSource();
    var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    var checking = BeaconVerifier.SelectScanAsync(receiver, () => receiver, () => pending.Task, stop.Token);
    stop.Cancel();
    RequireThrows<OperationCanceledException>(() => checking.GetAwaiter().GetResult(),
        "Offene WLAN-Anfrage blockiert den Stopp.");
    pending.SetResult(false);
    Require(checking.IsCanceled, "Verspätete Antwort nach Abbruch übernommen.");
}

static void BeaconReportCases()
{
    var receiver = Guid.Parse("22222222-2222-4222-8222-222222222222");
    var began = DateTimeOffset.UnixEpoch;
    var previous = began.AddSeconds(-2);
    var fresh = new BeaconVerifier.ScanReport(receiver, began.AddSeconds(1), 0);
    int? Read(Task scan, BeaconVerifier.ScanReport report, CancellationToken token = default) =>
        BeaconVerifier.WaitForReportAsync(scan, receiver, previous, began, () => report, token)
            .GetAwaiter().GetResult();

    // Ein frischer Bericht genügt auch bei ausstehendem WinRT-Abschluss.
    var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var early = BeaconVerifier.WaitForReportAsync(pending.Task, receiver, previous, began,
        () => fresh, CancellationToken.None);
    Require(early.IsCompletedSuccessfully && early.Result == 0, "Frischer Bericht wurde blockiert.");
    pending.SetException(new InvalidOperationException("Verspäteter Fehler"));
    Require(Read(Task.CompletedTask, fresh with { Matches = 1 }) == 1, "BSS-Abgleich übersprungen.");
    Require(Read(Task.CompletedTask, fresh with { Matches = 2 }) == 2, "Mehrere Treffer übersehen.");
    Require(Read(Task.CompletedTask, fresh with { Receiver = Guid.Empty }) is null &&
            Read(Task.CompletedTask, fresh with { Receiver = Guid.NewGuid() }) is null &&
            Read(Task.CompletedTask, fresh with { Timestamp = DateTimeOffset.MaxValue }) is null,
        "Empfängerwechsel oder unmöglicher Zeitstempel akzeptiert.");

    // Abschluss allein reicht nicht aus. Ein Abbruch muss bei altem Cache
    // sofort möglich bleiben, ohne echte Zeitlimits abzuwarten.
    foreach (var (before, stamp) in new[] { (previous, began.AddTicks(-1)), (began, began) })
    {
        using var stop = new CancellationTokenSource();
        var waiting = BeaconVerifier.WaitForReportAsync(Task.CompletedTask, receiver, before, began,
            () => fresh with { Timestamp = stamp }, stop.Token);
        Require(!waiting.IsCompleted, "Veralteter oder unveränderter Bericht akzeptiert.");
        stop.Cancel();
        RequireThrows<OperationCanceledException>(() => waiting.GetAwaiter().GetResult(),
            "Abbruch bei altem Bericht ignoriert.");
    }

    var canceled = new CancellationToken(true);
    RequireThrows<OperationCanceledException>(() => Read(Task.CompletedTask, fresh, canceled),
        "Abgebrochene Vorprüfung akzeptiert.");
    RequireThrows<OperationCanceledException>(() => Read(Task.FromCanceled(canceled), fresh),
        "WinRT-Abbruch ignoriert.");
    RequireThrows<UnauthorizedAccessException>(() => Read(Task.FromException(new UnauthorizedAccessException()), fresh),
        "Verweigerter Scan als Erfolg gewertet.");
}

static void BeaconFrequencyCases()
{
    foreach (var f in new[] { 5_180_000, 5_500_000, 5_805_000 })
        Require(BeaconVerifier.Classify([f]).Verified, "Gültige 5-GHz-Messung abgelehnt.");
    foreach (var f in new[] { 2_412_000, 5_935_000, 6_115_000 })
        Require(BeaconVerifier.Classify([f]).State == BeaconState.WrongBand, "Falsches Band nicht erkannt.");
    foreach (var frequencies in new int[]?[] { null, [], [0], [5180], [5_180_000, 5_180_000], [5_180_000, 2_412_000] })
        Require(BeaconVerifier.Classify(frequencies).State == BeaconState.Unknown,
            "Veralteter, unvollständiger oder mehrdeutiger Befund akzeptiert.");
    var result = BeaconVerifier.Classify([5_180_000]) with { Bssid = "02:00:00:00:00:22" };
    Require(!result.ToString().Contains("02:00:00:00:00:22"), "BSSID im Befund sichtbar.");
}

static void StartOwnershipCases()
{
    Require(StartOwnership.MayOwn(TetheringOperationStatus.Success, TetheringOperationalState.On),
        "Ein bestätigter eigener Start wurde nicht als stoppbar erkannt.");
    Require(!StartOwnership.MayOwn(TetheringOperationStatus.Success, TetheringOperationalState.Off),
        "Start-Erfolg ohne aktiven Hotspot wurde als eigener Betrieb behauptet.");
    Require(!StartOwnership.MayOwn(TetheringOperationStatus.Success, TetheringOperationalState.InTransition),
        "Ein noch wechselnder Zustand wurde als eigene aktive Sitzung behauptet.");
    Require(!StartOwnership.MayOwn(TetheringOperationStatus.AlreadyOn, TetheringOperationalState.On),
        "Eine bereits vorhandene fremde Sitzung dürfte gestoppt werden.");
    Require(!StartOwnership.MayOwn(TetheringOperationStatus.OperationInProgress, TetheringOperationalState.On),
        "Ein unbestätigter Start dürfte eine fremde Sitzung übernehmen.");
}

static void IcsProbeWireCases()
{
    var nonce = Enumerable.Range(0, IcsProbeWire.NonceLength).Select(i => (byte)i).ToArray();
    foreach (var state in Enum.GetValues<IcsInspectionState>())
    {
        using var stream = new MemoryStream();
        IcsProbeWire.Write(stream, nonce, new IcsInspection(state, "Prüfung abgeschlossen"));
        stream.Position = 0;
        var response = IcsProbeWire.ReadAsync(stream, nonce, CancellationToken.None)
            .GetAwaiter().GetResult();
        Require(response.State == state && response.Detail == "Prüfung abgeschlossen",
            "Der ICS-Zustand wurde über die Pipe verändert.");
    }

    using var valid = new MemoryStream();
    IcsProbeWire.Write(valid, nonce, new IcsInspection(IcsInspectionState.Clear, "Frei"));
    var bytes = valid.ToArray();
    var wrongNonce = (byte[])nonce.Clone();
    wrongNonce[0] ^= 0xff;
    RequireThrows<InvalidDataException>(() => ReadProbe(bytes, wrongNonce),
        "Antwort mit falschem Nonce wurde akzeptiert.");

    var forgedState = (byte[])bytes.Clone();
    forgedState[5] = 9;
    RequireThrows<InvalidDataException>(() => ReadProbe(forgedState, nonce),
        "Ungültiges ICS-Urteil wurde akzeptiert.");

    var overlong = (byte[])bytes.Clone();
    overlong[38] = 1;
    overlong[39] = 4; // 1025 Bytes, oberhalb der Protokollgrenze
    RequireThrows<InvalidDataException>(() => ReadProbe(overlong, nonce),
        "Überlange Pipe-Antwort wurde akzeptiert.");

    RequireThrows<EndOfStreamException>(() => ReadProbe(bytes[..^1], nonce),
        "Abgeschnittene Pipe-Antwort wurde akzeptiert.");
}

static void ReadProbe(byte[] bytes, byte[] nonce)
{
    using var stream = new MemoryStream(bytes);
    _ = IcsProbeWire.ReadAsync(stream, nonce, CancellationToken.None)
        .GetAwaiter().GetResult();
}

static void IcsPipeExitRace()
{
    var pipeName = $"AirBridgeQuest3-Ics-{Guid.NewGuid():N}";
    var nonce = System.Security.Cryptography.RandomNumberGenerator.GetBytes(IcsProbeWire.NonceLength);
    using var server = new NamedPipeServerStream(pipeName, PipeDirection.In, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
    var executable = Path.Combine(AppContext.BaseDirectory, "AirBridge.Tests.exe");
    Require(File.Exists(executable), "Test-Client-EXE fehlt.");
    var start = new ProcessStartInfo(executable)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardError = true
    };
    start.ArgumentList.Add("--ipc-child");
    start.ArgumentList.Add(pipeName);
    start.ArgumentList.Add(Convert.ToHexString(nonce));
    using var child = Process.Start(start) ?? throw new InvalidOperationException("Test-Client wurde nicht gestartet.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(7));
    try { server.WaitForConnectionAsync(timeout.Token).GetAwaiter().GetResult(); }
    catch (OperationCanceledException)
    {
        if (child.WaitForExit(1000))
            throw new InvalidOperationException($"Pipe-Client Exit {child.ExitCode}: {child.StandardError.ReadToEnd()}");
        throw;
    }
    var response = IcsProbeWire.ReadAsync(server, nonce, timeout.Token).GetAwaiter().GetResult();
    Require(response.State == IcsInspectionState.Clear && response.Detail == "IPC-Test",
        "Pipe-Antwort ging nach dem sofortigen Exit verloren.");
    Require(child.WaitForExit(5000), "Test-Client beendete sich nach dem Lesen nicht sofort.");
    Require(child.ExitCode == 0, $"Test-Client Exit {child.ExitCode}: {child.StandardError.ReadToEnd()}");
    Require(ElevatedIcsProbe.IsExpectedPipeClient(server, child),
        "Pipe-Client-PID ging nach dem sofortigen Exit verloren.");
    using var wrongProcess = Process.GetCurrentProcess();
    Require(!ElevatedIcsProbe.IsExpectedPipeClient(server, wrongProcess),
        "Pipe-Client wurde einem fremden Prozess zugeordnet.");
}

static void RequireThrows<T>(Action action, string message) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new InvalidOperationException(message);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
