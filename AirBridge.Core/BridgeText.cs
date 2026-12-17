using System.Globalization;
using System.Text.RegularExpressions;

namespace AirBridge.Core;

/// <summary>
/// Übersetzt ausschließlich die Anzeige. Die deutschen Zustände im Controller,
/// die Windows-Rückgabewerte und die Daten des Benutzers bleiben erhalten.
/// </summary>
public static class BridgeText
{
    public static string English(string text) => Translate(text, 0);

    private static readonly Dictionary<string, string> Fixed = new(StringComparer.Ordinal)
    {
        // Zustände der Oberfläche
        ["Bereit zum Start"] = "Ready to start",
        [BridgeController.PreviewDetail] =
            "DWA-F18 detected. When you select Start, the app checks internet access, sharing and the 5 GHz signal. Windows may ask for confirmation.",
        ["Profil prüfen"] = "Check your hotspot profile",
        ["Windows unterstützt die erforderliche Hotspot-Funktion nicht."] = "Windows does not support the required hotspot feature.",
        ["Prüfe in Windows den WLAN-Namen und das feste 5-GHz-Band. Lass den mobilen Hotspot ausgeschaltet."] = "Check that the Wi-Fi name matches and the band is set to 5 GHz in Windows. Leave Mobile hotspot off.",
        ["Start läuft"] = "Starting",
        ["Start abgebrochen"] = "Start cancelled",
        ["Die Prüfung wurde abgebrochen. Kein Hotspot gestartet."] = "Check cancelled. No hotspot was started.",
        ["Start unbestätigt"] = "Start unconfirmed",
        ["Start abgelehnt"] = "Start declined",
        ["Startzustand unklar"] = "Start status unknown",
        ["Startfehler"] = "Start failed",
        ["Aktiv"] = "Active",
        ["Air Bridge aktiv"] = "Air Bridge active",
        ["Aus"] = "Off",
        ["Verbindung beendet"] = "Disconnected",
        ["Stop vorgemerkt"] = "Stop requested",
        ["Windows bearbeitet den Start noch. Die eigene Sitzung wird nach Bestätigung gestoppt."] =
            "Windows is still starting the hotspot. The app will stop its own session once confirmed.",
        ["Stop läuft"] = "Stopping",
        ["Stop prüfen"] = "Check that the hotspot stopped",
        ["Stop erforderlich"] = "Stop required",
        ["Stopfehler"] = "Could not stop",
        ["Zustand prüfen"] = "Check status",
        ["Der Sender wird erneut geprüft."] = "Checking the transmitter again.",
        ["Windows bearbeitet noch einen Auftrag von vor dem Standby. Bitte den mobilen Hotspot in Windows prüfen. Die App wartet auf die Antwort."] =
            "Windows is still processing a request from before sleep. Check Mobile hotspot in Settings. The app is waiting for the result.",
        ["Nach dem Standby ist der Hotspot nicht mehr sicher zugeordnet. Prüfe den mobilen Hotspot in Windows und wähle danach „Erneut prüfen“."] =
            "After sleep the hotspot owner is uncertain. Check Mobile hotspot in Windows, then select Check again.",
        ["Eingabe prüfen"] = "Check your input",
        ["Vorgang läuft"] = "In progress",
        ["Vorgang beendet"] = "Operation complete",
        ["Diagnosefehler"] = "Check failed",
        ["Hotspot unklar"] = "Hotspot status unknown",
        [BridgeController.UnknownTethering] = "Windows could not read the hotspot status. Check Mobile hotspot and select “Check again”.",
        ["Hotspot gesperrt"] = "Hotspot blocked",
        ["Fremde Sitzung"] = "Another session is active",
        ["Konflikt"] = "Conflict",
        ["Freigabekonflikt"] = "Internet sharing conflict",
        ["Adminprüfung fehlgeschlagen"] = "Administrator check failed",
        ["Dongle fehlt"] = "Adapter missing",
        ["Treiber fehlt"] = "Driver missing",
        [BridgeController.MissingDriverMessage] =
            "Windows detected the DWA-F18 on USB. Check the driver. If an update was interrupted, the app offers to restore a matching backup first, if available.",
        ["Prüfe die DWA-F18 im Geräte-Manager und schließe nur ein Gerät an."] =
            "Check the DWA-F18 in Device Manager and connect only one adapter.",
        ["Treiberproblem"] = "Driver issue",
        ["Adapter geändert"] = "Adapter changed",
        ["Sender geändert"] = "Transmitter changed",
        ["Funkprüfung nicht möglich"] = "Cannot check Wi-Fi",
        ["Berechtigung fehlt"] = "Permission required",
        ["Sicherheit fehlt"] = "Wi-Fi security unavailable",
        ["API fehlt"] = "Required Windows API unavailable",
        ["Internet prüfen"] = "Check internet connection",
        ["Internet geändert"] = "Internet connection changed",
        ["Upstream unklar"] = "Internet adapter unknown",
        ["Noch keine Diagnose ausgeführt."] = "No checks have run yet.",
        ["Ungeprüft"] = "Not checked",
        ["Nicht gefunden"] = "Not found",
        ["unbekannt"] = "unknown",
        ["Version unbekannt"] = "Unknown version",
        ["Anbieter unbekannt"] = "Unknown provider",

        // Diagnose und Start
        ["Windows meldet einen eingeschalteten Hotspot, aber der eigene Start ist noch nicht bestätigt. Kein fremder Hotspot wird übernommen oder gestoppt."] =
            "Windows reports an active hotspot. The app is waiting to confirm that it started this session and will leave other sessions alone.",
        ["Windows bearbeitet den Start noch; die eigene Sitzung wird nach Abschluss gestoppt."] =
            "Windows is still starting the hotspot. The app will stop its session once the start is confirmed.",
        ["Windows bearbeitet den Start noch. Bitte auf das Ergebnis warten."] = "Windows is starting the hotspot. Please wait.",
        ["Windows bearbeitet den Stop noch. Bitte auf das Ergebnis warten."] = "Windows is stopping the hotspot. Please wait.",
        ["Nach unbestätigtem Start bleibt der Hotspot-Zustand für 30 Sekunden gesperrt. Bitte den mobilen Hotspot in Windows manuell prüfen; die App stoppt ihn nicht."] =
            "Windows did not confirm the start. The app pauses further attempts for 30 seconds. Check Mobile hotspot in Windows. The app will leave it running.",
        ["Eigene Sitzung läuft, aber die ursprüngliche DWA-F18 ist entfernt, neu zugeordnet oder hat einen PnP-Fehler. Bitte Stop auslösen."] =
            "The original DWA-F18 was removed, reassigned or reported a device error. Select Stop.",
        ["Die Sitzung ist nicht vollständig geprüft. Bitte Stoppen wählen."] = "The session could not be fully verified. Select Stop.",
        ["Der geprüfte Sender ist nicht mehr aktiv. Bitte den Hotspot in Windows prüfen."] = "The verified transmitter is no longer active. Check Mobile hotspot in Windows.",
        ["Keine präsente Netzwerkkarte mit USB\\VID_2001&PID_3323 gefunden."] = "No connected adapter with ID USB\\VID_2001&PID_3323 was found.",
        ["DWA-F18 ist präsent, aber laut PnP nicht gestartet."] = "Windows detected the DWA-F18 but has not started it.",
        ["Windows meldet kein Internet-Verbindungsprofil."] = "Windows found no internet connection profile.",
        ["Windows verlangt beim Start eine Bestätigung, um bestehende Internetfreigaben zu prüfen. Danach prüft die App den Sender und das 5-GHz-Signal."] =
            "When you select Start, Windows will ask for permission to check internet sharing. The app will then verify the transmitter and the 5 GHz signal.",
        ["Die DWA-F18 ist bereit. Nach dem Start prüft die App den Sender und das 5-GHz-Signal."] =
            "The DWA-F18 is ready. After startup, the app checks the transmitter and the 5 GHz signal.",
        ["Bitte den laufenden Windows-Vorgang abschließen lassen."] = "Please wait for Windows to finish.",
        ["Der Zustand nach unbestätigtem Start ist noch nicht sicher geklärt. Bitte Windows-Hotspot manuell prüfen; kein neuer Start."] =
            "The previous start is still unconfirmed. Check Mobile hotspot in Windows before trying again.",
        ["Der WLAN-Name muss 1 bis 32 UTF-8-Bytes lang sein."] = "The Wi-Fi name must be 1 to 32 UTF-8 bytes long.",
        ["Das WLAN-Kennwort muss 8 bis 63 druckbare ASCII-Zeichen enthalten."] = "Use 8 to 63 printable ASCII characters for the Wi-Fi password.",
        ["DWA-F18 ist nicht als präsente Netzwerkkarte vorhanden."] = "Windows could not find a connected DWA-F18.",
        ["DWA-F18 ist laut PnP nicht gestartet. Kein Startversuch."] = "Windows has not started the DWA-F18. Hotspot startup canceled.",
        ["Wi-Fi-Zugriff: DeniedBySystem. Bitte Standortfreigabe für Apps und Desktop-Apps prüfen."] =
            "Windows denied Wi-Fi access (DeniedBySystem). Check location permissions for apps and desktop apps.",
        ["Windows meldet kein aktives Internet-Verbindungsprofil."] = "Windows found no active internet connection profile.",
        ["Das Internetprofil hat keine eindeutige Netzwerk-GUID."] = "The internet profile has no unique network GUID.",
        ["Die DWA-F18 ist selbst der Internetadapter; kein Startversuch."] = "The DWA-F18 is providing internet access. Use another adapter for the internet before starting.",
        ["Windows/Treiber meldet WPA2 für diesen Hotspot als nicht unterstützt."] = "Windows or the driver reports that this hotspot does not support WPA2.",
        ["DWA-F18 wurde neu zugeordnet oder entfernt. Bitte erneut diagnostizieren."] = "The DWA-F18 was reassigned or removed. Run the check again.",
        ["DWA-F18 wurde neu zugeordnet, entfernt oder ist nicht mehr gestartet. Bitte erneut diagnostizieren."] =
            "The DWA-F18 was reassigned, removed or stopped. Run the check again.",
        ["Der Internet-Upstream hat sich während der Prüfung geändert. Kein Startversuch."] = "The internet connection changed during the check. Startup canceled.",
        ["Windows meldet die Hotspot-Fähigkeit nicht mehr als verfügbar."] = "Windows reports that the hotspot is no longer available.",
        ["Hotspot ist während der Prüfung aktiv geworden. Kein Startversuch."] = "A hotspot became active during the check. Startup canceled.",
        ["Windows antwortet noch nicht. Kein weiterer Startversuch; Stop kann vorgemerkt werden."] =
            "Waiting for Windows. The app will not retry. You can request a stop now.",
        ["Windows-Antwort ohne zugehörigen Manager. Kein weiterer Start."] = "The Windows response has no matching session manager. Startup paused.",
        ["Gerätezahl noch unbekannt."] = "Device count unavailable.",

        // Stopp und Rückbau
        ["Der Startaufruf läuft noch. Erst nach bestätigtem Erfolg wird die eigene Sitzung gestoppt; fremde Sitzungen bleiben erhalten."] =
            "Startup is pending. The app will stop only its own session once Windows confirms it.",
        ["Windows bearbeitet den Stop noch."] = "Windows is still stopping the hotspot.",
        ["Keine von dieser App gestartete Sitzung vorhanden."] = "This app has no active session.",
        ["Eine unbestätigte Sitzung wird nicht von dieser App gestoppt. Bitte Windows-Hotspot manuell prüfen."] =
            "The app cannot stop an unconfirmed session. Check Mobile hotspot in Windows.",
        ["Keine eigene Sitzung mehr vorhanden."] = "The app's session has ended.",
        ["Ein Stop-Aufruf ist bereits aktiv; kein zweiter paralleler Stop."] = "A stop request is already in progress.",
        ["Zwei automatische Stop-Aufrufe blieben ohne bestätigten Abschluss. Ein bewusster Stop nach Zustandsprüfung bleibt möglich."] =
            "Windows did not confirm two automatic stop requests. Check the status before selecting Stop again.",
        ["Windows antwortet noch nicht. Der Abschluss wird weiter beobachtet."] = "Waiting for Windows to finish. The app will keep checking.",

        // Windows- und Treiberdiagnose
        ["kein Windows-Internetprofil"] = "no Windows internet profile",
        ["Route zum Internet-Testziel nicht lesbar"] = "could not read the route to the internet test address",
        ["DNS liefert keine Adresse"] = "DNS returned no address",
        ["Wi-Fi-Berechtigungsprüfung"] = "Wi-Fi permission check",
        ["WinRT-WLAN-Adapterliste"] = "WinRT Wi-Fi adapter lookup",
        ["erneute WinRT-WLAN-Adapterliste"] = "WinRT Wi-Fi adapter recheck",
        ["5-GHz-Fähigkeit"] = "5 GHz capability check",
        ["WPA2-Fähigkeit"] = "WPA2 capability check",
        ["DWA-F18 hat keine gültige Netzwerk-GUID."] = "The DWA-F18 has no valid network GUID.",
        ["PnP-Netzwerkkarten konnten nicht gelesen werden."] = "Could not read the network adapters from Plug and Play.",
        ["PnP-Geräteliste konnte nicht vollständig gelesen werden."] = "Could not read the full Plug and Play device list.",
        ["Mehrere präsente DWA-F18-Netzwerkkarten gefunden. Bitte nur eine anschließen."] = "Multiple DWA-F18 adapters detected. Connect only one.",
        ["PnP-Gerätekennung konnte nicht gelesen werden."] = "Could not read the Plug and Play device ID.",
        ["PnP-Geräteeigenschaft konnte nicht gelesen werden."] = "Could not read a Plug and Play device property.",

        // Empfang und Installation
        ["Für die Funkprüfung fehlt ein eindeutig zugeordneter zweiter WLAN-Adapter."] =
            "The signal check requires a second Wi-Fi adapter that Windows can identify unambiguously.",
        ["Windows lieferte vor dem Start keinen aktuellen WLAN-Scan. Bitte erneut prüfen."] = "Windows did not return a fresh Wi-Fi scan before startup. Check again.",
        ["Der WLAN-Name ist bereits sichtbar. Bitte einen anderen Namen wählen oder den nächsten Scan abwarten."] =
            "A network with this name is already visible. Choose another name or wait for the next scan.",
        ["WLAN-Name ist frei."] = "Wi-Fi name available.",
        ["WLAN-Empfänger oder Name ungültig."] = "Invalid Wi-Fi receiver or network name.",
        ["Paketidentität fehlt."] = "Package identity missing.",
        ["Die Freigabeprüfung erfordert das installierte und signierte Quest-Air-Bridge-Paket."] = "The sharing check requires the signed Quest Air Bridge package to be installed.",
        ["GUI-Prozesspfad fehlt."] = "The app's executable path is missing.",
        ["Geschützter Installationspfad ungültig."] = "Invalid protected installation path.",
        ["Geschützter ICS-Helfer fehlt oder ist umgeleitet. Kein Start."] = "The protected ICS helper is missing or redirected. Startup canceled.",
        ["ICS-Helfer konnte nicht gestartet werden. Kein Start."] = "Could not launch the ICS helper. Startup canceled.",
        ["ICS-Pipe wurde nicht vom gestarteten Helfer verbunden. Kein Start."] = "The expected ICS helper did not connect to the pipe. Startup canceled.",
        ["ICS-Helfer meldete widersprüchliches Ergebnis/Exitcode. Kein Start."] = "The ICS helper's result and exit code disagree. Startup canceled.",
        ["UAC-Bestätigung für die lesende ICS-Prüfung wurde abgebrochen. Kein Start."] = "The UAC prompt for the read-only ICS check was canceled. The hotspot was not started.",
        ["ICS-Helfer antwortete nicht rechtzeitig. Kein Start."] = "The ICS helper timed out. Startup canceled.",
        ["Ungültiger Nonce."] = "Invalid nonce.",
        ["ICS-Pipe-Protokoll oder Nonce ungültig."] = "Invalid ICS pipe protocol or nonce.",
        ["ICS-Pipe-Antwort zu groß."] = "ICS pipe response too large.",
        ["ICS-Pipe-Text enthält Steuerzeichen."] = "The ICS pipe response contains control characters.",

        // Internetfreigabe
        ["Eine vorhandene Windows-Internetfreigabe ist aktiv. Kein Start und keine Änderung dieser Freigabe."] =
            "Windows Internet Connection Sharing is already active. Startup canceled. Existing sharing settings are unchanged.",
        ["ICS-COM-Manager erstellen"] = "creating the ICS COM manager",
        ["alle Netzwerkverbindungen auflisten"] = "listing network connections",
        ["Freigabestatus einer Verbindung lesen"] = "checking whether a connection is shared",
        ["IPv4-Kollisionen prüfen"] = "checking for IPv4 conflicts",
        ["ICS-COM-Manager fehlt."] = "The ICS COM manager is missing.",
        ["ICS-COM-Manager konnte nicht erstellt werden."] = "Could not create the ICS COM manager.",
        ["ICS-Verbindungsliste ist nicht enumerierbar."] = "Could not enumerate the ICS connections.",
        ["IPv4-Präfixlänge unlesbar."] = "Could not read the IPv4 prefix length.",
        ["Zugriff verweigert (E_ACCESSDENIED, 0x80070005)"] = "Access denied (E_ACCESSDENIED, 0x80070005)"
    };

    // Nur die angegebenen Platzhalter enthalten weitere App-Texte. Namen,
    // Kennungen, Windows-Fehler und technische Werte bleiben im Original.
    private static readonly Template[] Messages =
    [
        new("Eigene Sitzung läuft, aber der PC-Internetweg ist gestört oder hat die Route gewechselt: {0}. Bitte Stop auslösen.",
            "The PC lost internet access or switched routes. {0}. Select Stop.", 0),
        new("Eigene Sitzung meldet {0}; Besitz bleibt für Stop erhalten.", "Session status: {0}. Stop is still available."),
        new("Windows meldet für die DWA-F18 PnP-Problemcode {0}.", "Windows reported Plug and Play error {0} for the DWA-F18."),
        new("Windows-Tethering-Fähigkeit: {0}. Bei DisabledBySystemCapability ist eine App mit wiFiControl-Paketfähigkeit erforderlich.",
            "Windows hotspot capability: {0}. DisabledBySystemCapability requires a package with the wiFiControl capability."),
        new("Windows-Tethering-Fähigkeit: {0}.", "Windows hotspot capability: {0}."),
        new("Die PC-Internetprüfung ist fehlgeschlagen: {0}", "Internet check failed: {0}", 0),
        new("Windows-Zustand während des offenen Startaufrufs nicht lesbar ({0}). Auf das Startresultat warten; kein fremder Hotspot wird gestoppt.",
            "Cannot read the hotspot status during startup ({0}). Wait for Windows to confirm the result. Other hotspots will be left alone.", 0),
        new("Windows-Zustand nach unbestätigtem Start nicht lesbar ({0}). Mobilen Hotspot in Windows manuell prüfen.",
            "Cannot read the hotspot status after an unconfirmed start ({0}). Check Mobile hotspot in Windows.", 0),
        new("Eigene Sitzung konnte nicht gelesen werden ({0}). Stop bleibt verfügbar.",
            "Cannot read this app's session ({0}). Stop is still available.", 0),
        new("Diese App besitzt bereits eine Hotspot-Sitzung ({0}).", "This app already has a hotspot session ({0})."),
        new("PnP-Problemcode {0}. Kein Startversuch.", "Plug and Play error {0}. Startup canceled."),
        new("PC-Internet vor dem Start nicht bestätigt: {0}", "Cannot verify internet access before startup: {0}", 0),
        new("Wi-Fi-Zugriff: {0}. Bitte die App-Berechtigung regulär prüfen.", "Wi-Fi access: {0}. Check app permissions in Windows."),
        new("Hotspot-Zustand ist {0}; keine Übernahme.", "Hotspot status: {0}. This app will leave the session alone."),
        new("Der Internetweg ist vor Start nicht mehr stabil: {0}", "The internet connection became unstable before startup: {0}", 0),
        new("Startfehler {0}. Rückbau: {1}", "Startup failed: {0}. Cleanup: {1}", 0, 1),
        new("Startfehler {0}; Rückbaufehler {1}", "Startup failed: {0}. Cleanup failed: {1}", 0, 1),
        new("Eigener Startfehler {0}. Rückbau: {1}", "Session startup failed: {0}. Cleanup: {1}", 0, 1),
        new("Eigener Startfehler {0}; Rückbaufehler {1}", "Session startup failed: {0}. Cleanup failed: {1}", 0, 1),
        new("Start nicht bestätigt ({0}). Eine eventuell fremde Sitzung wird nicht gestoppt.",
            "Start unconfirmed ({0}). The app will leave any existing session alone.", 0),
        new("Startresultat nicht bestätigt ({0}). Eine eventuell laufende Sitzung wird nicht übernommen oder gestoppt.",
            "Start unconfirmed ({0}). The app will leave any running session alone.", 0),
        new("Startresultat nicht bestätigt ({0}). Eine eventuell fremde Sitzung wird nicht gestoppt.",
            "Start unconfirmed ({0}). The app will leave any existing session alone.", 0),
        new("Windows meldet {0} beim 5-GHz-Start. Zustand {1}. Windows hatte bereits die 5-GHz-Vorprüfung abgelehnt. Es wurde kein anderes Frequenzband versucht.",
            "Windows returned {0} when starting on 5 GHz. Status: {1}. The 5 GHz precheck also failed. No other band was tried."),
        new("Windows meldet {0} beim 5-GHz-Start. Zustand {1}. Es wurde kein anderes Frequenzband versucht.",
            "Windows returned {0} when starting on 5 GHz. Status: {1}. No other band was tried."),
        new("Windows meldete Start-Erfolg, aber der Hotspot-Zustand ist {0}. Kein eigener aktiver Hotspot bestätigt; Windows manuell prüfen.",
            "Windows reported a successful start, but the hotspot status is {0}. Check Mobile hotspot in Windows."),
        new("DWA-F18 als Sender bestätigt. {0} Verbundene Geräte: {1}. Wähle das WLAN auf der Quest und prüfe die IP-Adresse.",
            "DWA-F18 transmitter confirmed. {0} Connected devices: {1}. Select the network on your Quest and check its IP address.", 0),
        new("DWA-F18 als Sender bestätigt. {0} Gerätezahl noch unbekannt. Wähle das WLAN auf der Quest und prüfe die IP-Adresse.",
            "DWA-F18 transmitter confirmed. {0} Device count unavailable. Select the network on your Quest and check its IP address.", 0),
        new("Verbundene Geräte: {0}.", "Connected devices: {0}."),
        new("5 GHz mit zweitem WLAN-Adapter bestätigt ({0} MHz).", "Second adapter confirmed 5 GHz ({0} MHz)."),
        new("Windows bestätigt Hotspot bereits aus. PC-Internet: {0}", "Hotspot already off. PC internet: {0}", 0),
        new("Windows bestätigt Hotspot aus; Stop-Task wird weiter beobachtet. PC-Internet: {0}",
            "Hotspot off. Waiting for the stop request to finish. PC internet: {0}", 0),
        new("Hotspot ist {0}; kein Stop-Aufruf auf eine unklare Sitzung. Bitte erneut prüfen.",
            "Hotspot status: {0}. The app cannot stop an unconfirmed session. Check again."),
        new("Hotspot ist aus, der Start-Task steht aber noch aus. PC-Internet: {0}",
            "Hotspot off. Windows has yet to confirm the start request. PC internet: {0}", 0),
        new("Eigene Sitzung beendet. PC-Internet: {0}", "Session ended. PC internet: {0}", 0),
        new("Windows: {0}; {1}. Sitzung noch nicht als Aus bestätigt.", "Windows returned {0}. {1}. The hotspot may still be on."),
        new("Eine Wi-Fi-Direct-Schnittstelle ist aktiv ({0}); kein Start.", "A Wi-Fi Direct interface is active ({0}). Startup canceled."),
        new("Eine andere Hotspot-Sitzung ist {0}; kein Start.", "Another hotspot session reports {0}. Startup canceled."),
        new("HTTPS-Status {0}", "HTTPS status {0}"),
        new("Route zu 1.1.1.1 über unbekannt; DNS und HTTPS OK", "Route to 1.1.1.1 via an unknown adapter. DNS and HTTPS OK"),
        new("Route über {0} · Test beim Start", "Route via {0} · Checked on start"),
        new("Route zu 1.1.1.1 über {0}; DNS und HTTPS OK", "Route to 1.1.1.1 via {0}. DNS and HTTPS OK"),
        new("DNS/HTTPS: {0}", "DNS/HTTPS: {0}", 0),
        new("{0} dauerte länger als {1} Sekunden. Kein Hotspot gestartet; bitte Diagnose erneut ausführen.",
            "{0} took longer than {1} seconds. The hotspot did not start. Run the check again.", 0),

        // PnP, Paket und ICS
        new("Version unbekannt ({0})", "Unknown version ({0})", 0),
        new("{0} (Anbieter unbekannt)", "{0} (unknown provider)"),
        new("DWA-F18-GUID {0} ist mehrfach in der WinRT-WLAN-Liste.", "DWA-F18 GUID {0} appears more than once in the WinRT Wi-Fi list."),
        new("DWA-F18-GUID {0} fehlt in der WinRT-WLAN-Liste.", "DWA-F18 GUID {0} is missing from the WinRT Wi-Fi list."),
        new("DWA-F18 ist präsent, hat aber keinen zugeordneten Netzwerktreiber ({0}).", "DWA-F18 detected without an assigned network driver ({0})."),
        new("DWA-F18 ist präsent, aber ihre Netzwerk-GUID fehlt ({0}).", "DWA-F18 detected without a network GUID ({0})."),
        new("PnP-Gerätestatus konnte nicht gelesen werden (ConfigMgr {0}).", "Could not read the device status (ConfigMgr {0})."),
        new("Paketidentität konnte nicht gelesen werden (Win32 {0}).", "Could not read package identity (Win32 {0})."),
        new("Installationspfad oder Prüfsumme des ICS-Helfers ungültig ({0}). Bitte das Setup prüfen.",
            "Invalid installation path or checksum for the sharing helper ({0}). Check the installation."),
        new("ICS-Helfer/IPC fehlgeschlagen: {0}. Kein Start.", "ICS helper communication failed: {0}. Startup canceled."),
        new("Bestehendes IPv4-Präfix auf {0} überschneidet 192.168.137.0/24. Kein Start.",
            "An IPv4 prefix on {0} overlaps 192.168.137.0/24. Startup canceled."),
        new("{0} Verbindungen geprüft, keine aktive ICS-Freigabe oder bekannte IPv4-Kollision.",
            "Connections checked: {0}. No active internet sharing or known IPv4 conflict."),
        new("ICS-Prüfung bei „{0}“ fehlgeschlagen: {1}.  Beim Start ist eine einmalige lesende Adminprüfung nötig.",
            "ICS failed while {0}: {1}. A one-time read-only administrator check is required at startup.", 0, 1),
        new("ICS-Prüfung bei „{0}“ fehlgeschlagen: {1}. {2} Beim Start ist eine einmalige lesende Adminprüfung nötig.",
            "ICS failed while {0}: {1}. {2} A one-time read-only administrator check is required at startup.", 0, 1, 2),
        new("Zusatzabfrage: {0} öffentliche, {1} private Freigabeverbindungen; Vollprüfung weiterhin offen.",
            "Additional check found {0} public and {1} private shared connections. The full check is pending."),
        new("Auch öffentliche/private Freigabeverbindungen sind nicht lesbar ({0}).",
            "Could not read public or private shared connections either ({0}).")
    ];

    // Bei diesen Gründen hängt der Controller das Ergebnis des eigenen
    // Stopps an. Beide Sätze können auch einzeln im Statusfeld erscheinen.
    private static readonly Template[] StopReasons =
    [
        new("Nach dem Start war die Verbindung instabil. {0}. Adapter stabil: {1}. Hotspot aktiv: {2}.",
            "The connection became unstable after startup. {0}. Adapter stable: {1}. Hotspot active: {2}.", 0),
        new("Die Funkprüfung ist nicht verfügbar.", "The Wi-Fi check is unavailable."),
        new("5 GHz empfangen, aber der Sender lässt sich nicht eindeutig der DWA-F18 zuordnen.",
            "A 5 GHz signal was detected, but the DWA-F18 could not be confirmed as its source."),
        new("Während der Funkprüfung hat sich die PC-Verbindung oder der Hotspot geändert.",
            "The PC connection or hotspot changed during the Wi-Fi check."),
        new("Die DWA-F18 wurde entfernt oder neu zugeordnet.", "The DWA-F18 was removed or reassigned."),
        new("Der bisherige Internetweg ist nicht mehr verfügbar.", "The original internet connection is no longer available."),
        new("Der WLAN-Empfänger hat sich geändert.", "The receiving Wi-Fi adapter changed."),
        new("Kein aktuelles Signal vom zweiten WLAN-Adapter erhalten.", "The second adapter received no fresh signal."),
        new("Kein aktueller Funkbericht vom zweiten WLAN-Adapter.", "The second adapter returned no fresh Wi-Fi report."),
        new("Der zweite WLAN-Adapter konnte das neue Netz nicht empfangen.", "The second adapter could not detect the new network."),
        new("Mehrere Netze haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.", "Several networks use this Wi-Fi name. Choose a different name."),
        new("Mehrere Sender haben diesen WLAN-Namen. Bitte einen anderen Namen wählen.", "Several transmitters use this Wi-Fi name. Choose a different name."),
        new("Falsches Funkband gemessen ({0} MHz).", "Wrong Wi-Fi band detected ({0} MHz)."),
        new("Windows meldet keine eindeutige WLAN-Frequenz.", "Windows could not identify the Wi-Fi frequency."),
        new("Windows hat die Messung abgebrochen oder das Zeitlimit ist abgelaufen.", "Windows canceled the Wi-Fi check or the check timed out."),
        new("Windows konnte das Testnetz nicht prüfen (WLAN-Fehler {0}).", "Windows could not check the test network (Wi-Fi error {0})."),
        new("Windows verweigert den WLAN-Scan. Standortzugriff prüfen und App im Vordergrund lassen.",
            "Windows denied the Wi-Fi scan. Check location access and keep the app in the foreground."),
        new("WLAN-Scan fehlgeschlagen ({0}).", "Wi-Fi scan failed ({0}).")
    ];

    private static readonly Regex ExceptionHeader = new(@"\A[\w.]+Exception \(0x[0-9A-Fa-f]{8}\): ",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static string Translate(string text, int depth)
    {
        if (string.IsNullOrEmpty(text) || depth > 6) return text;
        if (Fixed.TryGetValue(text, out var translated)) return translated;

        // Die Ausgabe von Explain enthält den ursprünglichen Typ und HRESULT.
        // Ein unbekannter Betriebssystemtext bleibt einschließlich Zeilenumbrüchen erhalten.
        var header = ExceptionHeader.Match(text);
        if (header.Success) return header.Value + Translate(text[header.Length..], depth + 1);

        foreach (var message in Messages)
            if (message.Match(text, depth) is { } result) return result;
        foreach (var reason in StopReasons)
            if (reason.Match(text, depth, includeStop: true) is { } result) return result;
        return text;
    }

    // Die deutschen Vorlagen benutzen fortlaufende Platzhalter. Jeder
    // Zwischenraum wird genau einmal als Wert übernommen. Kein globaler
    // Wortersatz und kein Interpretieren von Klammern in Benutzereingaben.
    private sealed class Template(string german, string english, params int[] nested)
    {
        private readonly string[] _parts = german.Split(["{0}", "{1}", "{2}"], StringSplitOptions.None);

        internal string? Match(string text, int depth, bool includeStop = false)
        {
            if (!text.StartsWith(_parts[0], StringComparison.Ordinal)) return null;
            int pos = _parts[0].Length;
            var values = new object[_parts.Length - 1];
            for (int i = 0; i < values.Length; i++)
            {
                string end = _parts[i + 1];
                int next = i == values.Length - 1 && !includeStop
                    ? text.Length - end.Length
                    : text.IndexOf(end, pos, StringComparison.Ordinal);
                if (next < pos || !text.AsSpan(next).StartsWith(end, StringComparison.Ordinal)) return null;
                string value = text[pos..next];
                if (nested.Contains(i)) value = Translate(value, depth + 1);
                else if (end.StartsWith(" MHz)", StringComparison.Ordinal)) value = value.Replace(',', '.');
                values[i] = value;
                pos = next + end.Length;
            }
            if (pos != text.Length && (!includeStop || text[pos] != ' ')) return null;
            var result = string.Format(CultureInfo.InvariantCulture, english, values);
            return pos == text.Length ? result : result + " " + Translate(text[(pos + 1)..], depth + 1);
        }
    }
}
