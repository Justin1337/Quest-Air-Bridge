using System.Diagnostics;
using System.IO.Pipes;
using System.Net.NetworkInformation;
using AirBridge.Core;
using Windows.Networking.NetworkOperators;

// Kleiner Testläufer ohne fremde Testpakete. Die normalen Fälle prüfen die
// Hardwarekennung; --hardware ergänzt eine lesende Integration mit SetupAPI,
// Registry und der tatsächlichen Windows-Netzwerkschnittstellenliste.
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
    ("Datenrate nur für dieselbe laufende Sitzung", TrafficCases),
    ("VPN-Hinweis und geschützter Installationspfad", TroubleshootingCases),
    ("Ordnerwahl für GUI und fester Pfad für Admin-Helfer", InstallLocationCases),
    ("Abweichenden Treiberdownload vor dem Speichern verwerfen", DriverSourceCases.Run),
    ("Englische Statusmeldungen und unveränderte Gerätedaten", BridgeTextCases.Run),
    ("Senderverlust, Internetanzeige und verspätete Abschlüsse", LifecycleCases.Run),
    ("Kompatibilitätsmodus akzeptiert nur den bestätigten 5-GHz-Namen", ProfileCases),
    ("WinRT-Adapterwahl nur über eindeutige PnP-GUID", UniqueGuidSelection),
    ("Funkprüfung nutzt ausschließlich einen eindeutigen zweiten Adapter", BeaconReceiverCases),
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
    var first = new BridgeController.TrafficSample(id, 1, 200, 300);
    var next = new BridgeController.TrafficSample(id, 1 + Stopwatch.Frequency, 1_000_200, 500_300);
    var text = next.WithRate(first).Text?.Replace(',', '.');
    Require(text == "↑ 8.0 Mbit/s    ↓ 4.0 Mbit/s", $"Unerwartete Datenrate {text}");
    Require(next.WithRate(null).Text is null && next.WithRate(first with { Sender = Guid.NewGuid() }).Text is null,
        "Kein Vergleich über Sendergrenzen");
    Require(next.WithRate(first with { Sent = long.MaxValue }).Text is null &&
        next.WithRate(next).Text is null, "Reset oder gleichzeitige Zähler");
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

static void PresentDeviceMapsToUniqueWirelessInterface()
{
    var device = PnpNetworkAdapter.Find() ??
        throw new InvalidOperationException("DWA-F18 ist nicht angeschlossen.");
    Require(PnpNetworkAdapter.IsMatchingUsbId(device.HardwareId), "PnP-Hardwarekennung passt nicht.");
    Require(device.IsStarted && device.ProblemCode is null, "PnP-Gerät ist nicht fehlerfrei gestartet.");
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
