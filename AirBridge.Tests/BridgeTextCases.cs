using AirBridge.Core;

public static class BridgeTextCases
{
    public static void Run()
    {
        Expect("Bereit zum Start", "Ready to start");
        Expect("Start läuft", "Starting");
        Expect("Stop vorgemerkt", "Stop requested");
        Expect("Verbindung beendet", "Disconnected");
        Expect("Aus", "Off");

        // Namen und nicht erkannte Windows-Meldungen sind Benutzerdaten.
        const string name = "Aus – WLAN {2} (Geräte)";
        const string id = "00000000-0000-4000-8000-000000000001";
        const string raw = "COMException (0x80004005): Unbekannter Fehler.\r\nAus: {x}";
        Expect(name, name);
        Expect(id, id);
        Expect(raw, raw);
        Expect($"Start nicht bestätigt ({raw}). Eine eventuell fremde Sitzung wird nicht gestoppt.",
            $"Start unconfirmed ({raw}). The app will leave any existing session alone.");
        Expect($"DWA-F18-GUID {id} fehlt in der WinRT-WLAN-Liste.",
            $"DWA-F18 GUID {id} is missing from the WinRT Wi-Fi list.");

        string route = $"Route zu 1.1.1.1 über {name}; DNS und HTTPS OK";
        string translated = $"Route to 1.1.1.1 via {name}. DNS and HTTPS OK";
        Expect(route, translated);
        Expect($"Falsches Funkband gemessen (2412 MHz). Eigene Sitzung beendet. PC-Internet: {route}",
            $"Wrong Wi-Fi band detected (2412 MHz). Session ended. PC internet: {translated}");
        Expect($"Nach dem Start war die Verbindung instabil. {route}. Adapter stabil: True. Hotspot aktiv: False. Keine eigene Sitzung mehr vorhanden.",
            $"The connection became unstable after startup. {translated}. Adapter stable: True. Hotspot active: False. The app's session has ended.");

        Expect("DWA-F18 als Sender bestätigt. 5 GHz mit zweitem WLAN-Adapter bestätigt (5180 MHz). Verbundene Geräte: 2. Wähle das WLAN auf der Quest und prüfe die IP-Adresse.",
            "DWA-F18 transmitter confirmed. Second adapter confirmed 5 GHz (5180 MHz). Connected devices: 2. Select the network on your Quest and check its IP address.");
        Expect("5 GHz mit zweitem WLAN-Adapter bestätigt (5180,5 MHz).", "Second adapter confirmed 5 GHz (5180.5 MHz).");
        Expect("Windows meldet Unknown beim 5-GHz-Start. Zustand Off. Windows hatte bereits die 5-GHz-Vorprüfung abgelehnt. Es wurde kein anderes Frequenzband versucht.",
            "Windows returned Unknown when starting on 5 GHz. Status: Off. The 5 GHz precheck also failed. No other band was tried.");
        Expect("TimeoutException (0x80131505): Wi-Fi-Berechtigungsprüfung dauerte länger als 120 Sekunden. Kein Hotspot gestartet; bitte Diagnose erneut ausführen.",
            "TimeoutException (0x80131505): Wi-Fi permission check took longer than 120 seconds. The hotspot did not start. Run the check again.");

        Expect("ICS-Prüfung bei „alle Netzwerkverbindungen auflisten“ fehlgeschlagen: Zugriff verweigert (E_ACCESSDENIED, 0x80070005). Auch öffentliche/private Freigabeverbindungen sind nicht lesbar (0x80070005). Beim Start ist eine einmalige lesende Adminprüfung nötig.",
            "ICS failed while listing network connections: Access denied (E_ACCESSDENIED, 0x80070005). Could not read public or private shared connections either (0x80070005). A one-time read-only administrator check is required at startup.");
        Expect("ICS-Prüfung bei „ICS-COM-Manager erstellen“ fehlgeschlagen: COMException (0x80040154).  Beim Start ist eine einmalige lesende Adminprüfung nötig.",
            "ICS failed while creating the ICS COM manager: COMException (0x80040154). A one-time read-only administrator check is required at startup.");
    }

    private static void Expect(string original, string expected)
    {
        if (BridgeText.English(original) != expected)
            throw new InvalidOperationException($"Unerwartete englische Ausgabe für die Testmeldung „{original}“.");
    }
}
