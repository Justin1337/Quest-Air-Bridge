using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Devices.WiFi;
using Windows.Foundation;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

/// <summary>
/// Steuert ausschließlich die von dieser Instanz begonnene Windows-Sitzung.
/// Diagnose, Konstruktor und erneutes Öffnen der App ändern keine Freigaben.
/// Insbesondere werden weder Firewallregeln noch DHCP, NAT oder Adapterzustand
/// durch diese Klasse geändert.
/// </summary>
public sealed partial class BridgeController
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NetworkOperatorTetheringManager? _ownedManager;
    private NetworkOperatorTetheringManager? _attemptManager;
    private NetworkOperatorTetheringManager? _uncertainManager;
    private DateTimeOffset _uncertainUntilUtc;
    private Task<NetworkOperatorTetheringOperationResult>? _pendingStart;
    private Task<NetworkOperatorTetheringOperationResult>? _pendingStop;
    private bool _stopRequested;
    private int _stopAttempts;
    private string? _attemptDeviceId;
    private Guid? _attemptInterfaceGuid;
    private BeaconVerifier? _attemptVerifier;
    private long _startFileTime;
    private bool _negativeBandCheck;
    private string? _verifiedBand;
    private Guid? _senderId;
    private string? _stopReason;
    private string _lastDetail = "Noch keine Diagnose ausgeführt.";
    private string _internet = "Ungeprüft";
    private uint? _initialRoute;

    /// <summary>Lesende Bestandsaufnahme ohne Standortanfrage oder Hotspot-Start.</summary>
    public Task<BridgeStatus> DiagnoseAsync() => ReadSessionAsync(monitor: false);

    // Unter derselben Sperre prüfen und reagieren, damit der Befund zur Sitzung passt.
    private async Task<BridgeStatus> ReadSessionAsync(bool monitor)
    {
        await _gate.WaitAsync();
        try
        {
            if (_pendingStart is not null)
            {
                // „On“ allein beweist keinen Besitz. Das Ergebnis des eigenen Starts abwarten.
                if (_attemptManager?.TetheringOperationalState == TetheringOperationalState.On)
                {
                    return Status(_stopRequested ? "Stop vorgemerkt" : "Start unbestätigt",
                        "Windows meldet einen eingeschalteten Hotspot, aber der eigene Start ist noch nicht bestätigt. Kein fremder Hotspot wird übernommen oder gestoppt.", false, true);
                }
                return _stopRequested
                    ? Status("Stop vorgemerkt", "Windows bearbeitet den Start noch; die eigene Sitzung wird nach Abschluss gestoppt.", false, true)
                    : Status("Start läuft", "Windows bearbeitet den Start noch. Bitte auf das Ergebnis warten.", false, true);
            }
            if (_pendingStop is not null)
            {
                if (_offWhileStopping is not null) return _offWhileStopping;
                if (PendingStopReportsOff())
                {
                    // Auch bei ausstehendem Stopp die Internetverbindung nach dem Abschalten prüfen.
                    return await ConfirmOffWhileStopPendingAsync();
                }
                return Status("Stop läuft", "Windows bearbeitet den Stop noch. Bitte auf das Ergebnis warten.", false, true);
            }

            // Die unabhängige PnP-Aufzählung braucht den UI-Thread nicht.
            var readAdapter = Task.Run(PnpNetworkAdapter.Find);
            var net = await CheckInternetAsync();
            _internet = net.Description;
            var adapter = await readAdapter;

            if (_uncertainManager is not null)
            {
                // Bei unklarer Herkunft erst nach bestätigtem Aus wieder einen Start zulassen.
                if (_uncertainManager.TetheringOperationalState != TetheringOperationalState.Off ||
                    DateTimeOffset.UtcNow < _uncertainUntilUtc)
                    return Status("Hotspot unklar", "Nach unbestätigtem Start bleibt der Hotspot-Zustand für 30 Sekunden gesperrt. Bitte den mobilen Hotspot in Windows manuell prüfen; die App stoppt ihn nicht.", false, false, adapter);
                _uncertainManager = null;
            }

            if (_ownedManager is not null)
            {
                // Auch bei USB-Verlust bleibt nur der eigene Manager für den Stopp zuständig.
                var ownState = _ownedManager.TetheringOperationalState;
                if (ownState == TetheringOperationalState.On)
                {
                    var sameDevice = adapter is not null && adapter.DeviceInstanceId == _attemptDeviceId &&
                        adapter.InterfaceGuid == _attemptInterfaceGuid && adapter.IsStarted && adapter.ProblemCode is null;
                    if (!sameDevice)
                    {
                        if (monitor && ShouldMonitor)
                            return await RejectOwnedSessionAsync("Die DWA-F18 wurde entfernt oder neu zugeordnet.");
                        return Status("Adapter geändert", "Eigene Sitzung läuft, aber die ursprüngliche DWA-F18 ist entfernt, neu zugeordnet oder hat einen PnP-Fehler. Bitte Stop auslösen.",
                            false, true, adapter);
                    }
                    if (!net.Ok || net.RouteIndex != _initialRoute)
                    {
                        if (monitor && ShouldMonitor)
                            return await RejectOwnedSessionAsync("Der bisherige Internetweg ist nicht mehr verfügbar.");
                        return Status("Internet geändert", $"Eigene Sitzung läuft, aber der PC-Internetweg ist gestört oder hat die Route gewechselt: {net.Description}. Bitte Stop auslösen.",
                            false, true, adapter);
                    }
                    if (_stopRequested || _verifiedBand is null || _senderId is null)
                        return Status("Stop prüfen", _stopReason ?? "Die Sitzung ist nicht vollständig geprüft. Bitte Stoppen wählen.", false, true, adapter);
                    var expected = _senderId.Value;
                    if (!await Task.Run(() => SenderIsUp(expected, NetworkInterface.GetAllNetworkInterfaces())))
                        return Status("Sender geändert", "Der geprüfte Sender ist nicht mehr aktiv. Bitte den Hotspot in Windows prüfen.", false, true, adapter);
                    return ActiveStatus(_ownedManager, adapter!);
                }
                if (ownState != TetheringOperationalState.Off)
                    return Status("Zustand prüfen", $"Eigene Sitzung meldet {ownState}; Besitz bleibt für Stop erhalten.", false, true, adapter);
                ReleaseConfirmedSession();
            }

            if (adapter is null)
                return Status("Dongle fehlt", "Keine präsente Netzwerkkarte mit USB\\VID_2001&PID_3323 gefunden.", false, false);
            if (adapter.ProblemCode is not null)
                return Status("Treiberproblem", $"Windows meldet für die DWA-F18 PnP-Problemcode {adapter.ProblemCode}.", false, false, adapter);
            if (!adapter.IsStarted)
                return Status("Treiberproblem", "DWA-F18 ist präsent, aber laut PnP nicht gestartet.", false, false, adapter);
            if (!HotspotMode.Available)
                return Status("API fehlt", MissingApi, false, false, adapter);
            // Die Fähigkeit ist ohne Standortdialog lesbar. Erst Starten fragt nach Zugriff.
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null)
                return Status("Internet prüfen", "Windows meldet kein Internet-Verbindungsprofil.", false, false, adapter);
            var capability = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
            if (capability != TetheringCapability.Enabled)
                return Status("Hotspot gesperrt", $"Windows-Tethering-Fähigkeit: {capability}.", false, false, adapter);
            var shares = IcsShareInspector.Inspect();
            if (shares.State == IcsInspectionState.Conflict)
                return Status("Freigabekonflikt", shares.Detail, false, false, adapter);
            if (!net.Ok)
                return Status("Internet prüfen", $"Die PC-Internetprüfung ist fehlgeschlagen: {net.Description}", false, false, adapter);

            try { EnsureNoForeignTethering(); }
            catch (InvalidOperationException ex)
            {
                return Status("Fremde Sitzung", ex.Message, false, false, adapter);
            }

            if (shares.State == IcsInspectionState.Unknown)
                return Status("Bereit zum Start", "Windows verlangt beim Start eine Bestätigung, um bestehende Internetfreigaben zu prüfen. Danach prüft die App den Sender und das 5-GHz-Signal.", true, false, adapter);

            // Beim Öffnen erscheinen weder Standort- noch Adminabfragen.
            return Status("Bereit zum Start", "Die DWA-F18 ist bereit. Nach dem Start prüft die App den Sender und das 5-GHz-Signal.", true, false, adapter);
        }
        catch (Exception ex)
        {
            if (_pendingStart is not null)
                return Status(_stopRequested ? "Stop vorgemerkt" : "Start unbestätigt",
                    $"Windows-Zustand während des offenen Startaufrufs nicht lesbar ({Explain(ex)}). Auf das Startresultat warten; kein fremder Hotspot wird gestoppt.",
                    false, true);
            if (_uncertainManager is not null)
                return Status("Hotspot unklar",
                    $"Windows-Zustand nach unbestätigtem Start nicht lesbar ({Explain(ex)}). Mobilen Hotspot in Windows manuell prüfen.",
                    false, false);
            if (_ownedManager is not null)
                return Status("Zustand prüfen", $"Eigene Sitzung konnte nicht gelesen werden ({Explain(ex)}). Stop bleibt verfügbar.",
                    false, true);
            return Status("Diagnosefehler", Explain(ex), false, false);
        }
        finally { _gate.Release(); }
    }

    private const string MissingApi = "Windows unterstützt die erforderliche Hotspot-Funktion nicht.";
    private const string ProfileMismatch = "Prüfe in Windows den WLAN-Namen und das feste 5-GHz-Band. Lass den mobilen Hotspot ausgeschaltet.";

    /// <summary>Ein einzelner bewusst angeforderter Startversuch, ohne Retry.</summary>
    public async Task<BridgeStatus> StartAsync(string ssid, string passphrase)
    {
        await _gate.WaitAsync();
        try
        {
            if (_pendingStart is not null || _pendingStop is not null)
                return Status("Vorgang läuft", "Bitte den laufenden Windows-Vorgang abschließen lassen.", false, true);
            if (_uncertainManager is not null)
            {
                if (_uncertainManager.TetheringOperationalState != TetheringOperationalState.Off ||
                    DateTimeOffset.UtcNow < _uncertainUntilUtc)
                    return Status("Hotspot unklar", "Der Zustand nach unbestätigtem Start ist noch nicht sicher geklärt. Bitte Windows-Hotspot manuell prüfen; kein neuer Start.", false, false);
                _uncertainManager = null;
            }
            if (_ownedManager is not null)
            {
                var existing = _ownedManager.TetheringOperationalState;
                if (existing != TetheringOperationalState.Off)
                    return Status(existing == TetheringOperationalState.On ? "Aktiv" : "Zustand prüfen",
                        $"Diese App besitzt bereits eine Hotspot-Sitzung ({existing}).", false, true);
                _ownedManager = null;
            }
            if (string.IsNullOrWhiteSpace(ssid) || System.Text.Encoding.UTF8.GetByteCount(ssid) > 32)
                return Status("Eingabe prüfen", "Der WLAN-Name muss 1 bis 32 UTF-8-Bytes lang sein.", true, false);
            if (!HotspotMode.UsesSavedProfile && (passphrase.Length is < 8 or > 63 || passphrase.Any(c => c < 0x20 || c > 0x7e)))
                return Status("Eingabe prüfen", "Das WLAN-Kennwort muss 8 bis 63 druckbare ASCII-Zeichen enthalten.", true, false);

            var adapter = await Task.Run(PnpNetworkAdapter.Find);
            if (adapter is null)
                return Status("Dongle fehlt", "DWA-F18 ist nicht als präsente Netzwerkkarte vorhanden.", false, false);
            if (adapter.ProblemCode is not null)
                return Status("Treiberproblem", $"PnP-Problemcode {adapter.ProblemCode}. Kein Startversuch.", false, false, adapter);
            if (!adapter.IsStarted)
                return Status("Treiberproblem", "DWA-F18 ist laut PnP nicht gestartet. Kein Startversuch.", false, false, adapter);
            if (!HotspotMode.Available)
                return Status("API fehlt", MissingApi, false, false, adapter);

            // DNS/HTTPS und Route vor dem ersten schreibenden Windows-Aufruf.
            var before = await CheckInternetAsync();
            _internet = before.Description;
            if (!before.Ok)
                return Status("Internet prüfen", $"PC-Internet vor dem Start nicht bestätigt: {before.Description}", false, false, adapter);
            _initialRoute = before.RouteIndex;

            // Für die Standortentscheidung bis zu zwei Minuten warten, ohne zu senden.
            var access = await AwaitReadOnlyWindowsAsync(WiFiAdapter.RequestAccessAsync(),
                TimeSpan.FromMinutes(2), "Wi-Fi-Berechtigungsprüfung");
            if (access != WiFiAccessStatus.Allowed)
                return Status("Berechtigung fehlt", access == WiFiAccessStatus.DeniedBySystem
                    ? "Wi-Fi-Zugriff: DeniedBySystem. Bitte Standortfreigabe für Apps und Desktop-Apps prüfen."
                    : $"Wi-Fi-Zugriff: {access}. Bitte die App-Berechtigung regulär prüfen.", false, false, adapter);

            // Den USB-Adapter über seine aktuelle GUID zuordnen. Namen und Reihenfolge können wechseln.
            var wifiAdapters = (await AwaitReadOnlyWindowsAsync(WiFiAdapter.FindAllAdaptersAsync(),
                TimeSpan.FromSeconds(30), "WinRT-WLAN-Adapterliste")).ToArray();
            var targetIndex = AdapterSelection.FindUniqueTargetIndex(adapter.InterfaceGuid,
                wifiAdapters.Select(w => w.NetworkAdapter.NetworkAdapterId).ToArray());
            var target = wifiAdapters[targetIndex].NetworkAdapter;

            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null || profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.InternetAccess)
                return Status("Internet prüfen", "Windows meldet kein aktives Internet-Verbindungsprofil.", false, false, adapter);
            var upstreamGuid = profile.NetworkAdapter?.NetworkAdapterId;
            if (upstreamGuid is null || upstreamGuid.Value == Guid.Empty)
                return Status("Upstream unklar", "Das Internetprofil hat keine eindeutige Netzwerk-GUID.", false, false, adapter);
            if (upstreamGuid == adapter.InterfaceGuid)
                return Status("Upstream unklar", "Die DWA-F18 ist selbst der Internetadapter; kein Startversuch.", false, false, adapter);

            var capability = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(profile);
            if (capability != TetheringCapability.Enabled)
                return Status("Hotspot gesperrt", $"Windows-Tethering-Fähigkeit: {capability}.", false, false, adapter);
            var shares = IcsShareInspector.Inspect();
            if (shares.State == IcsInspectionState.Conflict)
                return Status("Freigabekonflikt", shares.Detail, false, false, adapter);

            // Bei aktiver oder unklarer Fremdsitzung vor dem Start abbrechen.
            EnsureNoForeignTethering();
            var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile, target);
            if (manager.TetheringOperationalState != TetheringOperationalState.Off)
                return Status("Konflikt", $"Hotspot-Zustand ist {manager.TetheringOperationalState}; keine Übernahme.", false, false, adapter);

            Func<NetworkOperatorTetheringManager, Task<NetworkOperatorTetheringOperationResult>> start;
            var bandPrecheckSupported = true;
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100))
            {
                var session = new NetworkOperatorTetheringSessionAccessPointConfiguration
                {
                    Ssid = ssid,
                    Passphrase = passphrase,
                    Band = TetheringWiFiBand.FiveGigahertz,
                    AuthenticationKind = TetheringWiFiAuthenticationKind.Wpa2,
                    PerformancePriority = TetheringWiFiPerformancePriority.Default
                };
                // Trotz negativer Vorprüfung wurden 5 GHz gemessen. Entscheidend
                // ist der unabhängige Empfangsnachweis auf dem zweiten Adapter.
                bandPrecheckSupported = await AwaitReadOnlyWindowsAsync(
                    session.IsBandSupportedAsync(TetheringWiFiBand.FiveGigahertz),
                    TimeSpan.FromSeconds(30), "5-GHz-Fähigkeit");
                if (!await AwaitReadOnlyWindowsAsync(session.IsAuthenticationKindSupportedAsync(TetheringWiFiAuthenticationKind.Wpa2),
                        TimeSpan.FromSeconds(30), "WPA2-Fähigkeit"))
                    return Status("Sicherheit fehlt", "Windows/Treiber meldet WPA2 für diesen Hotspot als nicht unterstützt.", false, false, adapter);
                start = async selected => await selected.StartTetheringAsync(session);
            }
            else
            {
                // Keine Profiländerung, kein Auslesen des gespeicherten Passworts.
                if (!HotspotMode.Matches(manager, ssid))
                    return Status("Profil prüfen", ProfileMismatch, true, false, adapter);
                start = async selected => await selected.StartTetheringAsync();
            }
            // Den gewünschten Namen vorab auf einem zweiten Empfänger prüfen.
            var verifier = await BeaconVerifier.PrepareAsync(wifiAdapters, upstreamGuid, adapter.InterfaceGuid, ssid);
            if (!verifier.Ready)
                return Status("Funkprüfung nicht möglich", verifier.Detail, false, false, adapter);

            // Für die Standortentscheidung bis zu zwei Minuten warten, ohne zu senden.
            var current = await Task.Run(PnpNetworkAdapter.Find);
            if (current is null || current.DeviceInstanceId != adapter.DeviceInstanceId ||
                current.InterfaceGuid != adapter.InterfaceGuid)
                return Status("Adapter geändert", "DWA-F18 wurde neu zugeordnet oder entfernt. Bitte erneut diagnostizieren.", false, false, current);
            shares = IcsShareInspector.Inspect();
            if (shares.State == IcsInspectionState.Conflict)
                return Status("Freigabekonflikt", shares.Detail, false, false, current);

            // Nur der lesende ICS-Helfer fordert bei Bedarf Administratorrechte an.
            if (shares.State == IcsInspectionState.Unknown)
            {
                shares = await ElevatedIcsProbe.InspectAsync();
                if (!shares.Clear)
                    return Status(shares.State == IcsInspectionState.Conflict ? "Freigabekonflikt" : "Adminprüfung fehlgeschlagen",
                        shares.Detail, false, false, current);
                // Während der Bestätigung kann eine neue Freigabe hinzugekommen sein.
                var latest = IcsShareInspector.Inspect();
                if (latest.State == IcsInspectionState.Conflict)
                    return Status("Freigabekonflikt", latest.Detail, false, false, current);
            }

            // Nach dem Dialog Adapter, Internetweg und Hotspot erneut prüfen.
            current = await Task.Run(PnpNetworkAdapter.Find);
            if (current is null || current.DeviceInstanceId != adapter.DeviceInstanceId ||
                current.InterfaceGuid != adapter.InterfaceGuid || current.ProblemCode is not null || !current.IsStarted)
                return Status("Adapter geändert", "DWA-F18 wurde neu zugeordnet, entfernt oder ist nicht mehr gestartet. Bitte erneut diagnostizieren.", false, false, current);
            // Den ursprünglichen Internetweg vor dem Start mit einem frischen HTTPS-Aufruf bestätigen.
            var finalProfile = NetworkInformation.GetInternetConnectionProfile();
            if (finalProfile is null || finalProfile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.InternetAccess ||
                finalProfile.NetworkAdapter?.NetworkAdapterId != upstreamGuid)
                return Status("Internet geändert", "Der Internet-Upstream hat sich während der Prüfung geändert. Kein Startversuch.", false, false, current);
            if (NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(finalProfile) != TetheringCapability.Enabled)
                return Status("Hotspot gesperrt", "Windows meldet die Hotspot-Fähigkeit nicht mehr als verfügbar.", false, false, current);
            var finalInternet = await CheckInternetAsync();
            _internet = finalInternet.Description;
            if (!finalInternet.Ok || finalInternet.RouteIndex != _initialRoute)
                return Status("Internet geändert", $"Der Internetweg ist vor Start nicht mehr stabil: {finalInternet.Description}", false, false, current);
            // Auch bei gleichbleibender GUID kann das Netzwerkprofil wechseln. Den Manager neu erstellen.
            var freshWifiAdapters = (await AwaitReadOnlyWindowsAsync(WiFiAdapter.FindAllAdaptersAsync(),
                TimeSpan.FromSeconds(30), "erneute WinRT-WLAN-Adapterliste")).ToArray();
            var freshTargetIndex = AdapterSelection.FindUniqueTargetIndex(current.InterfaceGuid,
                freshWifiAdapters.Select(w => w.NetworkAdapter.NetworkAdapterId).ToArray());
            target = freshWifiAdapters[freshTargetIndex].NetworkAdapter;
            EnsureNoForeignTethering();
            manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(finalProfile, target);
            if (manager.TetheringOperationalState != TetheringOperationalState.Off)
                return Status("Konflikt", "Hotspot ist während der Prüfung aktiv geworden. Kein Startversuch.", false, false, current);

            // Nach der Adminabfrage kann sich auch das Windows-Profil geändert haben.
            if (HotspotMode.UsesSavedProfile && !HotspotMode.Matches(manager, ssid))
                return Status("Profil prüfen", ProfileMismatch, true, false, current);
            _attemptManager = manager;
            _attemptDeviceId = current.DeviceInstanceId;
            _attemptInterfaceGuid = current.InterfaceGuid;
            _attemptVerifier = verifier;
            _negativeBandCheck = !bandPrecheckSupported;
            _verifiedBand = null;
            _senderId = null;
            _stopReason = null;
            _stopRequested = false;
            _stopAttempts = 0;
            _startFileTime = DateTime.UtcNow.ToFileTimeUtc();
            _pendingStart = Task.Run(() => start(manager));
            var pending = _pendingStart;
            if (await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(30))) != pending)
            {
                // Ein Zeitlimit beendet den Windows-Aufruf nicht.
                _ = ObserveStartAsync(pending);
                return Status("Start läuft", "Windows antwortet noch nicht. Kein weiterer Startversuch; Stop kann vorgemerkt werden.", false, true, adapter);
            }
            return await FinishStartAsync(pending, adapter);
        }
        catch (Exception ex)
        {
            RecordUncertainAttempt();
            if (_ownedManager is not null)
            {
                _stopRequested = true;
                try
                {
                    var cleanup = await BeginStopAsync(automatic: true);
                    return Status(cleanup.State, $"Startfehler {Explain(ex)}. Rückbau: {cleanup.Detail}",
                        cleanup.CanStart, cleanup.CanStop);
                }
                catch (Exception stopEx)
                {
                    return Status("Stopfehler", $"Startfehler {Explain(ex)}; Rückbaufehler {Explain(stopEx)}", false, true);
                }
            }
            return Status(_uncertainManager is null ? "Startfehler" : "Hotspot unklar",
                $"Start nicht bestätigt ({Explain(ex)}). Eine eventuell fremde Sitzung wird nicht gestoppt.", false, false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Stoppt nur eine eigene Sitzung oder merkt Stop für deren Start vor.</summary>
    public async Task<BridgeStatus> StopAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_offWhileStopping is not null) return _offWhileStopping;
            _stopRequested = true;
            if (_pendingStart is not null)
            {
                return Status("Stop vorgemerkt", "Der Startaufruf läuft noch. Erst nach bestätigtem Erfolg wird die eigene Sitzung gestoppt; fremde Sitzungen bleiben erhalten.", false, true);
            }
            if (_pendingStop is not null)
            {
                if (PendingStopReportsOff())
                {
                    return await ConfirmOffWhileStopPendingAsync();
                }
                return Status("Stop läuft", "Windows bearbeitet den Stop noch.", false, true);
            }
            if (_ownedManager is null)
                return _uncertainManager is null
                    ? Status("Aus", "Keine von dieser App gestartete Sitzung vorhanden.", true, false)
                    : Status("Hotspot unklar", "Eine unbestätigte Sitzung wird nicht von dieser App gestoppt. Bitte Windows-Hotspot manuell prüfen.", false, false);
            return await BeginStopAsync();
        }
        catch (Exception ex)
        {
            return Status("Stopfehler", Explain(ex), false, _ownedManager is not null);
        }
        finally { _gate.Release(); }
    }

    private BridgeStatus? _offWhileStopping;

    private bool PendingStopReportsOff()
    {
        // Beim Abziehen kann schon die Zustandsabfrage scheitern.
        // Der offene Aufruf bleibt dann unter Beobachtung.
        try { return _ownedManager?.TetheringOperationalState == TetheringOperationalState.Off; }
        catch { return false; }
    }

    // Nach bestätigtem Aus kann ein erneutes „On“ zu einer anderen Sitzung gehören.
    private void ReleaseConfirmedSession()
    {
        _traffic = null;
        _ownedManager = null;
        _senderId = null;
        _verifiedBand = null;
        _stopRequested = false;
        _stopReason = null;
        _attemptVerifier = null;
    }

    private async Task<BridgeStatus> ConfirmOffWhileStopPendingAsync()
    {
        // Beim ersten bestätigten Aus einmal den Internetweg prüfen.
        ReleaseConfirmedSession();
        var net = await CheckInternetAsync();
        _internet = net.Description;
        // Bis zur Antwort von Windows das Ergebnis für weitere Timeraufrufe behalten.
        _offWhileStopping = Status("Aus", $"Windows bestätigt Hotspot aus; Stop-Task wird weiter beobachtet. PC-Internet: {net.Description}",
            false, false) with { PendingShutdown = true };
        return _offWhileStopping;
    }

    private async Task<BridgeStatus> FinishStartAsync(Task<NetworkOperatorTetheringOperationResult> task, PnpNetworkAdapter? adapter)
    {
        if (_pendingStart != task)
            return Status("Vorgang beendet", _lastDetail, _ownedManager is null, _ownedManager is not null, adapter);
        _pendingStart = null;
        var manager = _attemptManager;
        _attemptManager = null;
        var confirmedOwnStart = false;
        try
        {
            var result = await task;
            if (manager is null)
                return Status("Startzustand unklar", "Windows-Antwort ohne zugehörigen Manager. Kein weiterer Start.", false, _ownedManager is not null, adapter);

            // Nur Success und On zusammen belegen die eigene Sitzung. AlreadyOn genügt nicht.
            var actualState = manager.TetheringOperationalState;
            if (result.Status != TetheringOperationStatus.Success)
            {
                if (actualState != TetheringOperationalState.Off)
                    MarkUncertain(manager);
                _stopRequested = false;
                var precheck = _negativeBandCheck ? " Windows hatte bereits die 5-GHz-Vorprüfung abgelehnt." : "";
                return Status(result.Status == TetheringOperationStatus.AlreadyOn ? "Fremde Sitzung" :
                        actualState == TetheringOperationalState.Off ? "Start abgelehnt" : "Hotspot unklar",
                    $"Windows meldet {result.Status} beim 5-GHz-Start. Zustand {actualState}.{precheck} Es wurde kein anderes Frequenzband versucht.",
                    false, false, adapter);
            }
            if (actualState != TetheringOperationalState.On)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                actualState = manager.TetheringOperationalState;
            }
            if (!StartOwnership.MayOwn(result.Status, actualState))
            {
                MarkUncertain(manager);
                _stopRequested = false;
                return Status("Hotspot unklar", $"Windows meldete Start-Erfolg, aber der Hotspot-Zustand ist {actualState}. Kein eigener aktiver Hotspot bestätigt; Windows manuell prüfen.",
                    false, false, adapter);
            }
            confirmedOwnStart = true;
            _ownedManager = manager;
            if (_stopRequested)
                return await BeginStopAsync(automatic: true);

            var after = await CheckInternetAsync();
            _internet = after.Description;
            var latestAdapter = await Task.Run(PnpNetworkAdapter.Find);
            var stableAdapter = latestAdapter is not null &&
                latestAdapter.DeviceInstanceId == _attemptDeviceId &&
                latestAdapter.InterfaceGuid == _attemptInterfaceGuid &&
                latestAdapter.IsStarted && latestAdapter.ProblemCode is null;
            var stillOn = manager.TetheringOperationalState == TetheringOperationalState.On;
            if (!after.Ok || after.RouteIndex != _initialRoute || !stableAdapter || !stillOn)
            {
                return await RejectOwnedSessionAsync($"Nach dem Start war die Verbindung instabil. {after.Description}. Adapter stabil: {stableAdapter}. Hotspot aktiv: {stillOn}.");
            }
            if (_attemptVerifier is null)
                return await RejectOwnedSessionAsync("Die Funkprüfung ist nicht verfügbar.");
            var beacon = await _attemptVerifier.VerifyAsync(_startFileTime);
            _attemptVerifier = null;
            if (!beacon.Verified)
                return await RejectOwnedSessionAsync(beacon.Detail);

            // Die empfangene Senderadresse muss zu einem aktiven Kindgerät der DWA-F18 gehören.
            var sender = await Task.Run(() => FindSender(latestAdapter!, beacon.Bssid));
            for (var poll = 0; sender is null && poll < 12; poll++)
            {
                await Task.Delay(300);
                if (manager.TetheringOperationalState != TetheringOperationalState.On) break;
                var now = await Task.Run(PnpNetworkAdapter.Find);
                if (now is null || now.DeviceInstanceId != _attemptDeviceId || now.InterfaceGuid != _attemptInterfaceGuid ||
                    !now.IsStarted || now.ProblemCode is not null) break;
                sender = await Task.Run(() => FindSender(now, beacon.Bssid));
            }
            if (sender is null)
                return await RejectOwnedSessionAsync("5 GHz empfangen, aber der Sender lässt sich nicht eindeutig der DWA-F18 zuordnen.");
            var checkedInternet = await CheckInternetAsync();
            _internet = checkedInternet.Description;
            if (!checkedInternet.Ok || checkedInternet.RouteIndex != _initialRoute ||
                manager.TetheringOperationalState != TetheringOperationalState.On)
                return await RejectOwnedSessionAsync("Während der Funkprüfung hat sich die PC-Verbindung oder der Hotspot geändert.");
            _verifiedBand = beacon.Detail;
            _senderId = sender;
            return ActiveStatus(manager, latestAdapter!);
        }
        catch (Exception ex)
        {
            var error = Explain(ex);
            if (confirmedOwnStart && manager is not null)
            {
                _ownedManager = manager;
                _stopRequested = true;
                try
                {
                    var cleanup = await BeginStopAsync(automatic: true);
                    return Status(cleanup.State, $"Eigener Startfehler {error}. Rückbau: {cleanup.Detail}",
                        cleanup.CanStart, cleanup.CanStop, adapter);
                }
                catch (Exception stopEx)
                {
                    return Status("Stopfehler", $"Eigener Startfehler {error}; Rückbaufehler {Explain(stopEx)}", false, true, adapter);
                }
            }
            if (manager is not null)
                MarkUncertain(manager);
            _stopRequested = false;
            return Status(_uncertainManager is null ? "Startfehler" : "Hotspot unklar",
                $"Startresultat nicht bestätigt ({error}). Eine eventuell laufende Sitzung wird nicht übernommen oder gestoppt.", false, false, adapter);
        }
        finally { _attemptVerifier = null; }
    }

    // Schnelle Zustandsabfrage für das Symbol. Keine Standortanfrage,
    // kein WLAN-Scan und kein externer Zugriff bei der Aktualisierung.
    public bool HasActiveSender()
    {
        if (!_gate.Wait(0)) return false;
        try
        {
            if (!ShouldMonitor || _senderId is not Guid expected ||
                _ownedManager?.TetheringOperationalState != TetheringOperationalState.On) return false;
            // Trigger und Datenrate teilen sich eine einzige Adapterabfrage.
            var nic = CurrentSender(expected, NetworkInterface.GetAllNetworkInterfaces());
            if (nic is null) return false;
            MeasureTraffic(nic, expected);
            return true;
        }
        catch { return false; }
        finally { _gate.Release(); }
    }

    public Task<bool> HasActiveSenderAsync() => Task.Run(HasActiveSender);

    private bool ShouldMonitor => _ownedManager is not null && !_stopRequested &&
        _pendingStop is null && _verifiedBand is not null && _senderId is not null;

    // Ein Windows-Filter kann dieselbe Funkadresse tragen. Nach dem
    // BSSID-Abgleich zählt nur die bestätigte GUID mit aktivem IPv4.
    internal static bool SenderIsUp(Guid expected, IEnumerable<NetworkInterface> adapters) =>
        CurrentSender(expected, adapters) is not null;

    private static NetworkInterface? CurrentSender(Guid expected, IEnumerable<NetworkInterface> adapters) =>
        expected == Guid.Empty ? null : adapters.FirstOrDefault(n =>
            Guid.TryParse(n.Id, out var guid) && guid == expected &&
            n.OperationalStatus == OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4));

    // Nur die Überwachung darf bei Internetverlust die eigene Sitzung beenden.
    public Task<BridgeStatus> CheckActiveSessionAsync() => ReadSessionAsync(monitor: true);

    private static Guid? FindSender(PnpNetworkAdapter adapter, string? bssid)
    {
        if (!PhysicalAddress.TryParse(bssid, out var mac) || mac.GetAddressBytes().Length != 6) return null;
        var matches = NetworkInterface.GetAllNetworkInterfaces().Where(n =>
            n.OperationalStatus == OperationalStatus.Up && n.GetPhysicalAddress().Equals(mac))
            .Select(n => (Guid.TryParse(n.Id, out var id) ? id : Guid.Empty, n.Supports(NetworkInterfaceComponent.IPv4)));
        return AdapterSelection.SelectSender(matches, adapter.IsParentOf);
    }

    private BridgeStatus ActiveStatus(NetworkOperatorTetheringManager manager, PnpNetworkAdapter adapter)
    {
        string clients;
        try { clients = $"Verbundene Geräte: {manager.ClientCount}."; }
        catch { clients = "Gerätezahl noch unbekannt."; }
        return Status("Air Bridge aktiv", $"DWA-F18 als Sender bestätigt. {_verifiedBand} {clients} Wähle das WLAN auf der Quest und prüfe die IP-Adresse.", false, true, adapter)
            with { WifiActive = true, TrafficText = _traffic?.Text };
    }

    private async Task<BridgeStatus> RejectOwnedSessionAsync(string reason)
    {
        _stopRequested = true;
        _stopReason = reason;
        var cleanup = await BeginStopAsync(automatic: true);
        return cleanup with { State = cleanup.State == "Aus" ? "Verbindung beendet" : cleanup.State,
            Detail = $"{reason} {cleanup.Detail}" };
    }

    private Task ObserveStartAsync(Task<NetworkOperatorTetheringOperationResult> task) =>
        ObserveAfterTimeoutAsync(task, _gate, () => _pendingStart, () => FinishStartAsync(task, null));

    private void RecordUncertainAttempt()
    {
        var manager = _attemptManager;
        _attemptManager = null;
        if (manager is null) return;
        _attemptVerifier = null;
        // Der Start könnte verspätet wirksam werden. Ohne Besitznachweis keinen Stopp senden.
        MarkUncertain(manager);
    }

    private void MarkUncertain(NetworkOperatorTetheringManager manager)
    {
        _uncertainManager = manager;
        // Bei unklarem Start für 30 Sekunden jeden weiteren Versuch sperren.
        _uncertainUntilUtc = DateTimeOffset.UtcNow.AddSeconds(30);
    }

    private async Task<BridgeStatus> BeginStopAsync(bool automatic = false)
    {
        if (_ownedManager is null)
            return Status("Aus", "Keine eigene Sitzung mehr vorhanden.", true, false);
        if (_pendingStop is not null)
            return Status("Stop läuft", "Ein Stop-Aufruf ist bereits aktiv; kein zweiter paralleler Stop.", false, true);
        var current = _ownedManager.TetheringOperationalState;
        if (current == TetheringOperationalState.Off)
        {
            ReleaseConfirmedSession();
            var net = await CheckInternetAsync();
            _internet = net.Description;
            return Status("Aus", $"Windows bestätigt Hotspot bereits aus. PC-Internet: {net.Description}", net.Ok, false);
        }
        if (current != TetheringOperationalState.On)
            return Status("Zustand prüfen", $"Hotspot ist {current}; kein Stop-Aufruf auf eine unklare Sitzung. Bitte erneut prüfen.", false, true);
        if (automatic && _stopAttempts >= 2)
            return Status("Stop prüfen", "Zwei automatische Stop-Aufrufe blieben ohne bestätigten Abschluss. Ein bewusster Stop nach Zustandsprüfung bleibt möglich.", false, true);
        var manager = _ownedManager;
        _stopAttempts++;
        _pendingStop = Task.Run(async () => await manager.StopTetheringAsync());
        var task = _pendingStop;
        if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(30))) != task)
        {
            _ = ObserveStopAsync(task);
            if (PendingStopReportsOff())
                return await ConfirmOffWhileStopPendingAsync();
            return Status("Stop läuft", "Windows antwortet noch nicht. Der Abschluss wird weiter beobachtet.", false, true);
        }
        return await FinishStopAsync(task);
    }

    private async Task<BridgeStatus> FinishStopAsync(Task<NetworkOperatorTetheringOperationResult> task)
    {
        if (_pendingStop != task)
            return Status(_ownedManager is null ? "Aus" : "Stop prüfen", _lastDetail, _ownedManager is null, _ownedManager is not null);
        _pendingStop = null;
        if (_offWhileStopping is { } confirmed)
        {
            _offWhileStopping = null;
            return confirmed with { PendingShutdown = false };
        }
        try
        {
            // Auch nach einem Fehler kann Windows die Sitzung inzwischen
            // beendet haben. Der gemessene Zustand hat hier Vorrang.
            await ((Task)task).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (_ownedManager?.TetheringOperationalState == TetheringOperationalState.Off)
            {
                var net = await CheckInternetAsync();
                _internet = net.Description;
                if (_pendingStart is not null)
                {
                    // Den Stoppwunsch bis zum Abschluss eines verspäteten Starts beibehalten.
                    return Status("Stop vorgemerkt", $"Hotspot ist aus, der Start-Task steht aber noch aus. PC-Internet: {net.Description}",
                        false, true);
                }
                ReleaseConfirmedSession();
                return Status("Aus", $"Eigene Sitzung beendet. PC-Internet: {net.Description}", net.Ok, false);
            }
            var result = await task;
            return Status("Stop prüfen", $"Windows: {result.Status}; {result.AdditionalErrorMessage}. Sitzung noch nicht als Aus bestätigt.", false, true);
        }
        catch (Exception ex)
        {
            return Status("Stopfehler", Explain(ex), false, true);
        }
    }

    private Task ObserveStopAsync(Task<NetworkOperatorTetheringOperationResult> task) =>
        ObserveAfterTimeoutAsync(task, _gate, () => _pendingStop, () => FinishStopAsync(task));

    // Verspätete Antworten unter der Sperre genau einem offenen Vorgang zuordnen.
    internal static async Task ObserveAfterTimeoutAsync(Task task, SemaphoreSlim gate,
        Func<Task?> current, Func<Task> finish)
    {
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (current() == task)
                await finish().ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    private static void EnsureNoForeignTethering()
    {
        var direct = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
            n.OperationalStatus == OperationalStatus.Up &&
            n.Description.Contains("Wi-Fi Direct", StringComparison.OrdinalIgnoreCase));
        if (direct is not null)
            throw new InvalidOperationException($"Eine Wi-Fi-Direct-Schnittstelle ist aktiv ({direct.Name}); kein Start.");

        var profiles = NetworkInformation.GetConnectionProfiles();
        foreach (var profile in profiles)
        {
            // Ein anderes Profil kann bereits einen Hotspot besitzen. Im Zweifel abbrechen.
            var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
            if (manager.TetheringOperationalState != TetheringOperationalState.Off)
                throw new InvalidOperationException($"Eine andere Hotspot-Sitzung ist {manager.TetheringOperationalState}; kein Start.");
        }
    }

    private static async Task<(bool Ok, string Description, uint? RouteIndex)> CheckInternetAsync()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is null || profile.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.InternetAccess)
                return (false, "kein Windows-Internetprofil", null);
            if (GetBestInterface(0x01010101, out var route) != 0)
                return (false, "Route zum Internet-Testziel nicht lesbar", null);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var addresses = await Dns.GetHostAddressesAsync("www.microsoft.com", timeout.Token).ConfigureAwait(false);
            if (addresses.Length == 0)
                return (false, "DNS liefert keine Adresse", route);
            // Route und DNS bei jeder Prüfung neu lesen. HTTPS-Verbindungen
            // nur kurz wiederverwenden, damit eng benachbarte Startprüfungen
            // keinen weiteren TLS-Verbindungsaufbau benötigen.
            using var request = new HttpRequestMessage(HttpMethod.Head, "https://www.microsoft.com/");
            using var response = await ConnectivityClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (false, $"HTTPS-Status {(int)response.StatusCode}", route);
            var name = RouteDisplayName(route, NetworkInterface.GetAllNetworkInterfaces);
            return (true, $"Route zu 1.1.1.1 über {name}; DNS und HTTPS OK", route);
        }
        catch (Exception ex)
        {
            return (false, $"DNS/HTTPS: {Explain(ex)}", null);
        }
    }

    // Nach erfolgreicher Route, DNS und HTTPS dient der Adaptername nur
    // der Anzeige. Ein gerade entfernter Adapter darf keinen Stop auslösen.
    internal static string RouteDisplayName(uint route, Func<NetworkInterface[]> enumerate)
    {
        try
        {
            return enumerate().FirstOrDefault(n => n.Supports(NetworkInterfaceComponent.IPv4) &&
                n.GetIPProperties().GetIPv4Properties()?.Index == route)?.Name ?? "unbekannt";
        }
        catch { return "unbekannt"; }
    }

    private static async Task<T> AwaitReadOnlyWindowsAsync<T>(IAsyncOperation<T> operation,
        TimeSpan timeout, string name)
    {
        // Späte Fehler beobachten. Der abgelaufene Lesevorgang darf keinen Start auslösen.
        var task = operation.AsTask();
        try { return await task.WaitAsync(timeout); }
        catch (TimeoutException)
        {
            _ = task.ContinueWith(completed => _ = completed.Exception,
                CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw new TimeoutException($"{name} dauerte länger als {timeout.TotalSeconds:0} Sekunden. Kein Hotspot gestartet; bitte Diagnose erneut ausführen.");
        }
    }

    private BridgeStatus Status(string state, string detail, bool canStart, bool canStop, PnpNetworkAdapter? adapter = null)
    {
        adapter ??= SafeFindAdapter();
        _lastDetail = detail;
        return new BridgeStatus(state, detail, adapter?.Name ?? "Nicht gefunden",
            adapter?.DeviceInstanceId ?? "–", adapter?.InterfaceGuid.ToString() ?? "–",
            adapter?.Driver ?? "–", OsBuild, _internet, canStart, canStop)
            { MonitorActive = ShouldMonitor, PendingShutdown = _offWhileStopping is not null };
    }

    private static readonly string OsBuild = ReadOsBuild();
    private static readonly HttpClient ConnectivityClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromSeconds(12),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(8),
        UseCookies = false
    });

    private static string ReadOsBuild()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var display = key?.GetValue("DisplayVersion")?.ToString();
            var build = key?.GetValue("CurrentBuildNumber")?.ToString();
            var ubr = key?.GetValue("UBR")?.ToString();
            if (string.IsNullOrWhiteSpace(build)) return Environment.OSVersion.Version.ToString();
            var fullBuild = string.IsNullOrWhiteSpace(ubr) ? build : $"{build}.{ubr}";
            return string.IsNullOrWhiteSpace(display) ? fullBuild : $"{display} · Build {fullBuild}";
        }
        catch { return Environment.OSVersion.Version.ToString(); }
    }

    private static PnpNetworkAdapter? SafeFindAdapter()
    {
        try { return PnpNetworkAdapter.Find(); }
        catch { return null; }
    }

    private static string Explain(Exception ex) => $"{ex.GetType().Name} (0x{ex.HResult:X8}): {ex.Message}";

    [DllImport("iphlpapi.dll")]
    private static extern uint GetBestInterface(uint destination, out uint bestInterfaceIndex);
}
