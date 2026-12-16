namespace AirBridge.Core;

public enum DiagnosticFinding
{
    Unknown,
    UsbMissing,
    DriverMissing,
    DriverDisabled,
    DriverError,
    UsbOk,
    ServicesError,
    ServicesOk,
    ProfileMissing,
    WifiDenied,
    WifiOk,
    UplinkConflict,
    PairMissing,
    PairOk,
    InternetFailed,
    InternetOk,
    Tunnel,
    Busy,
    HotspotUnavailable,
    HotspotInactive,
    HotspotActive,
    HotspotPending,
    HotspotReady,
    HotspotBlocked,
    SharingConflict,
    SharingUnknown,
    SharingOk,
    NoClients,
    ClientSelfAssigned,
    ClientIpMissing,
    ClientIpOk,
    NoClientsAutoOff,
    NoClientsTimeoutDisabled
}

public static class DiagnosticReport
{
    // Ein gemeinsamer Hinweis für Gerätezahl und Energiesparen in Detailansicht und Kurzbericht.
    internal static DiagnosticRow NoClients(bool english, bool? timeout)
    {
        var finding = timeout switch
        {
            true => DiagnosticFinding.NoClientsAutoOff,
            false => DiagnosticFinding.NoClientsTimeoutDisabled,
            null => DiagnosticFinding.NoClients
        };
        var text = Message(finding)!.Value;
        return new(english ? "Hotspot clients" : "Geräte am Hotspot", english ? text.En : text.De, 1, finding);
    }

    // Nur feste Texte exportieren. Name und Detail können lokale Daten enthalten.
    public static string Create(IEnumerable<DiagnosticRow> rows, bool english) =>
        string.Join(Environment.NewLine, rows.OrderByDescending(row => row.Level)
            .Select(row => Line(row.Finding, row.Level, english))
            .Distinct(StringComparer.Ordinal));

    private static string Line(DiagnosticFinding finding, int level, bool english)
    {
        var prefix = level switch
        {
            0 => "[OK] ",
            1 => english ? "[Warning] " : "[Hinweis] ",
            2 => english ? "[Error] " : "[Fehler] ",
            _ => null
        };
        if (prefix is null || Message(finding) is not { } text)
            return english ? "[Unknown] Check unavailable. Try again."
                : "[Unbekannt] Prüfung nicht möglich. Bitte erneut prüfen.";
        return prefix + (english ? text.En : text.De);
    }

    private static (string De, string En)? Message(DiagnosticFinding finding) => finding switch
    {
        DiagnosticFinding.UsbMissing => (
            "USB-Adapter fehlt. Stecke ihn direkt am PC ein und prüfe erneut.",
            "USB adapter not detected. Plug it directly into the PC and check again."),
        DiagnosticFinding.DriverMissing => (
            "USB-Gerät erkannt, aber kein Netzwerkadapter verfügbar. Öffne die Treiberhilfe im Menü.",
            "USB device detected but no network adapter available. Open driver help in the menu."),
        DiagnosticFinding.DriverDisabled => (
            "Adapter deaktiviert. Aktiviere ihn im Geräte-Manager.",
            "Adapter disabled. Enable it in Device Manager."),
        DiagnosticFinding.DriverError => (
            "Adapter nicht betriebsbereit. Prüfe den Gerätestatus im Geräte-Manager.",
            "Adapter unavailable. Check its status in Device Manager."),
        DiagnosticFinding.UsbOk => (
            "Windows hat den USB-Adapter erkannt und gestartet.",
            "Windows detected and started the USB adapter."),
        DiagnosticFinding.ServicesError => (
            "Windows-Dienst fehlt oder ist deaktiviert. Prüfe die Starttypen in „Dienste“.",
            "A Windows service is missing or disabled. Check startup types in Services."),
        DiagnosticFinding.ServicesOk => (
            "Die benötigten Windows-Dienste sind verfügbar und nicht deaktiviert.",
            "The required Windows services are present and not disabled."),
        DiagnosticFinding.ProfileMissing => (
            "Kein nutzbares Internetprofil. Verbinde den PC mit dem Internet und prüfe erneut.",
            "No usable internet profile. Connect the PC to the internet and check again."),
        DiagnosticFinding.WifiDenied => (
            "WLAN-Zugriff fehlt. Prüfe unter „Standort“ die Berechtigungen für Apps und Desktop-Apps.",
            "Wi-Fi access unavailable. Check app and desktop app permissions in Location settings."),
        DiagnosticFinding.WifiOk => (
            "Windows erlaubt die WLAN-Abfrage.",
            "Windows allows Wi-Fi access."),
        DiagnosticFinding.UplinkConflict => (
            "Der Sender liefert derzeit den Internetzugang. Verbinde den PC über LAN oder einen anderen WLAN-Adapter.",
            "The transmitter provides the current internet connection. Use Ethernet or another Wi-Fi adapter for internet access."),
        DiagnosticFinding.PairMissing => (
            "Sender und Empfänger sind nicht eindeutig zugeordnet. Prüfe, ob ein weiterer WLAN-Adapter aktiviert ist.",
            "Cannot identify a unique transmitter and receiver. Check that another Wi-Fi adapter is enabled."),
        DiagnosticFinding.PairOk => (
            "Sender und Empfänger erkannt. Die Funkprüfung erfolgt beim Start.",
            "Transmitter and receiver detected. The app checks the signal at startup."),
        DiagnosticFinding.InternetFailed => (
            "Internetprüfung fehlgeschlagen. Prüfe am PC, ob sich Webseiten öffnen lassen.",
            "Internet check failed. Check whether the PC can open websites."),
        DiagnosticFinding.InternetOk => (
            "Internetprüfung am PC erfolgreich.",
            "The PC passed the internet check."),
        DiagnosticFinding.Tunnel => (
            "Mögliche VPN-Verbindung. Prüfe, ob das VPN lokalen Netzwerkzugriff erlaubt.",
            "Possible VPN connection. Check whether the VPN allows local network access."),
        DiagnosticFinding.Busy => (
            "Sitzungsprüfung läuft. Warte auf den Abschluss und prüfe erneut.",
            "Session check in progress. Wait for it to finish and try again."),
        DiagnosticFinding.HotspotUnavailable => (
            "Hotspot-Funktion nicht verfügbar. Prüfe die Windows-Systemanforderungen der App.",
            "Hotspot support unavailable. Check the app’s Windows requirements."),
        DiagnosticFinding.HotspotInactive => (
            "Sender nicht bestätigt. Prüfe den Adapter und den mobilen Hotspot in Windows.",
            "Could not verify the transmitter. Check the adapter and Mobile hotspot in Windows."),
        DiagnosticFinding.HotspotActive => (
            "Hotspot und geprüfter Sender sind aktiv.",
            "The hotspot and verified transmitter are active."),
        DiagnosticFinding.HotspotPending => (
            "Hotspot-Status noch unklar. Prüfe den mobilen Hotspot in Windows.",
            "Hotspot status uncertain. Check Mobile hotspot in Windows."),
        DiagnosticFinding.HotspotReady => (
            "Windows erlaubt den Hotspot-Start. Kein aktiver Hotspot erkannt.",
            "Windows allows hotspot startup. No active hotspot detected."),
        DiagnosticFinding.HotspotBlocked => (
            "Hotspot-Start blockiert. Prüfe bestehende Hotspots und die Windows-Richtlinien.",
            "Hotspot startup blocked. Check for existing hotspots and review Windows policies."),
        DiagnosticFinding.SharingConflict => (
            "Freigabekonflikt. Prüfe die Internetfreigaben und die Netzbereiche virtueller Adapter.",
            "Sharing conflict. Check internet sharing and the subnets used by virtual adapters."),
        DiagnosticFinding.SharingUnknown => (
            "Freigabeprüfung offen. Starte die Diagnose in der installierten App und achte auf die Windows-Abfrage.",
            "Sharing check incomplete. Run diagnostics in the installed app and watch for the Windows prompt."),
        DiagnosticFinding.SharingOk => (
            "Kein Konflikt bei der Internetfreigabe erkannt.",
            "No internet sharing conflict detected."),
        DiagnosticFinding.NoClients => (
            "Kein Gerät verbunden. Wähle auf dem Headset das Hotspot-WLAN und verwende das aktuelle Passwort.",
            "No connected device. Select the hotspot network on the headset and use the current password."),
        DiagnosticFinding.NoClientsAutoOff => (
            "Kein Gerät verbunden. Windows kann den Hotspot fünf Minuten nach dem Trennen des letzten Geräts ausschalten. Verbinde die Quest mit dem aktuellen Passwort.",
            "No devices connected. Windows may turn off the hotspot five minutes after the last device disconnects. Connect your Quest using the current password."),
        DiagnosticFinding.NoClientsTimeoutDisabled => (
            "Kein Gerät verbunden. Verbinde die Quest mit dem aktuellen Passwort. Die automatische Abschaltung bei Leerlauf ist aus.",
            "No devices connected. Connect your Quest using the current password. Automatic shutoff when idle is disabled."),
        DiagnosticFinding.ClientSelfAssigned => (
            "Ein Gerät hat sich selbst eine Adresse zugewiesen. Verbinde es erneut und prüfe die Internetfreigabe.",
            "A device assigned itself an address. Reconnect it and check internet sharing."),
        DiagnosticFinding.ClientIpMissing => (
            "Windows meldet keine Geräteadresse. Prüfe die Netzwerkdetails auf dem Headset.",
            "Windows reports no device address. Check the network details on the headset."),
        DiagnosticFinding.ClientIpOk => (
            "Windows meldet eine lokale Geräteadresse. Bei fehlendem Bild prüfe die Streaming-App und ihre Firewallfreigabe.",
            "Windows reports a local device address. If there is no video, check the streaming app and its firewall permissions."),
        _ => null
    };
}
