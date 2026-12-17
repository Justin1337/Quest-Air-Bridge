using Microsoft.Win32;
using System.Net;
using System.Net.NetworkInformation;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

public sealed record DiagnosticRow(string Name, string Detail, int Level,
    DiagnosticFinding Finding = DiagnosticFinding.Unknown);

public sealed partial class BridgeController
{
    // Die Diagnose beschreibt nur den aktuellen Zustand. Sie startet weder
    // einen Hotspot noch schreibt sie Freigaben, Treiber oder Firewallregeln.
    public async Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token)
    {
        var rows = new List<DiagnosticRow>();
        string T(string de, string en) => english ? en : de;
        string Local(string de) => english ? BridgeText.English(de) : de;
        void Note(DiagnosticFinding finding, string label, string message, int level = 0) =>
            rows.Add(new(label, message, level, finding));
        void Unknown(string label, Exception ex) => Note(DiagnosticFinding.Unknown, label, T("Prüfung nicht möglich", "Check unavailable") +
            $" (0x{ex.HResult:X8}). " + T("Schließe andere Hotspot-Apps und prüfe erneut.", "Close other hotspot apps and check again."), 1);

        // Der HTTP-Test kann unabhängig von Geräte- und Freigabeprüfung laufen.
        var internet = CheckInternetAsync(token, includeAdapters: true);
        PnpNetworkAdapter? dongle = null;
        var usbLabel = T("USB und Treiber", "USB and driver");
        try
        {
            dongle = PnpNetworkAdapter.Find();
            if (dongle is null)
            {
                var plugged = PnpNetworkAdapter.UsbPresent();
                Note(plugged ? DiagnosticFinding.DriverMissing : DiagnosticFinding.UsbMissing, usbLabel, plugged
                    ? T("DWA-F18 am USB erkannt, aber kein Netzwerkadapter vorhanden. Im Menü die Treiberhilfe öffnen und den Gerätestatus prüfen.",
                        "The DWA-F18 is on USB but has no network interface. Open driver help in the menu and check Device Manager.")
                    : T("DWA-F18 nicht erkannt. Direkt einstecken und erneut prüfen. USB 2.0 ist zulässig.",
                        "DWA-F18 not detected. Plug it in directly and check again. USB 2.0 is supported."), 2);
            }
            else if (!dongle.IsStarted || dongle.ProblemCode is not null)
                Note(dongle.ProblemCode == 22 ? DiagnosticFinding.DriverDisabled : DiagnosticFinding.DriverError,
                    usbLabel, $"DWA-F18 · {dongle.ProblemCode?.ToString() ?? "PnP"}. " +
                    (dongle.ProblemCode == 22
                        ? T("Im Geräte-Manager den Adapter aktivieren.", "Enable the adapter in Device Manager.")
                        : T("Im Geräte-Manager den Gerätestatus prüfen. Bei fehlendem Treiber die Treiberhilfe öffnen.",
                            "Check device status in Device Manager. If the driver is missing, open driver help.")), 2);
            else Note(DiagnosticFinding.UsbOk, usbLabel, $"DWA-F18 · {dongle.Driver}");
        }
        catch (Exception ex) { Unknown(usbLabel, ex); }

        var serviceLabel = T("Windows-Dienste", "Windows services");
        try
        {
            var disabled = new List<string>();
            foreach (var name in new[] { "WlanSvc", "SharedAccess", "icssvc", "Dhcp" })
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name);
                // Nicht laufende Dienste mit Triggerstart sind im Leerlauf normal.
                if (key?.GetValue("Start") is not int mode || mode == 4) disabled.Add(name);
            }
            if (disabled.Count != 0)
                Note(DiagnosticFinding.ServicesError, serviceLabel, string.Join(", ", disabled) + T(" deaktiviert oder nicht gefunden. In „Dienste“ die Starteinstellung und ggf. Richtlinien prüfen.",
                    " disabled or missing. Check startup settings and policies in Services."), 2);
            else Note(DiagnosticFinding.ServicesOk, serviceLabel, T("WLAN, Hotspot, DHCP und Internetfreigabe sind nicht deaktiviert.",
                "Wi-Fi, hotspot, DHCP and internet sharing services are not disabled."));
        }
        catch (Exception ex) { Unknown(serviceLabel, ex); }

        var wifi = T("WLAN und Standort", "Wi-Fi and location");
        ConnectionProfile? upstream = null;
        Guid? uplinkId = null;
        try
        {
            upstream = NetworkInformation.GetInternetConnectionProfile();
            uplinkId = upstream?.NetworkAdapter?.NetworkAdapterId;
            // Das Internetprofil kann kurz fehlen, obwohl die Quest noch verbunden ist.
            if (upstream is null || uplinkId is null || uplinkId == Guid.Empty)
                Note(DiagnosticFinding.ProfileMissing, T("Internetprofil", "Internet profile"),
                    T("Kein eindeutiges Internetprofil. Internetverbindung am PC prüfen.",
                      "No usable internet profile. Check the PC's internet connection."), 2);
        }
        catch (Exception ex) { Unknown(T("Internetprofil", "Internet profile"), ex); }
        try
        {
            token.ThrowIfCancellationRequested();
            var access = await AwaitReadOnlyWindowsAsync(WiFiAdapter.RequestAccessAsync(),
                TimeSpan.FromSeconds(30), "Wi-Fi-Berechtigungsprüfung", token);
            if (access != WiFiAccessStatus.Allowed)
                Note(DiagnosticFinding.WifiDenied, wifi, $"{access}. " + T("Unter Datenschutz und Sicherheit → Standort den Zugriff für Apps und Desktop-Apps prüfen.",
                    "Check access for apps and desktop apps in Privacy & security → Location."), 2);
            else
            {
                Note(DiagnosticFinding.WifiOk, wifi, T("Windows erlaubt die WLAN-Abfrage.", "Windows allows Wi-Fi access."));
                if (dongle is not null && uplinkId.HasValue && uplinkId != Guid.Empty)
                {
                    var adapters = await AwaitReadOnlyWindowsAsync(WiFiAdapter.FindAllAdaptersAsync(),
                        TimeSpan.FromSeconds(12), "WinRT-WLAN-Adapterliste", token);
                    var ids = adapters.Select(a => a.NetworkAdapter.NetworkAdapterId).ToArray();
                    var pair = T("Sender und Empfänger", "Transmitter and receiver");
                    if (uplinkId == dongle.InterfaceGuid)
                        Note(DiagnosticFinding.UplinkConflict, pair, T("Der PC nutzt die DWA-F18 selbst fürs Internet. Erst den normalen LAN- oder WLAN-Zugang verbinden.",
                            "The PC is using the DWA-F18 for internet. Connect your regular Ethernet or Wi-Fi adapter first."), 2);
                    else if (BeaconVerifier.ReceiverIndex(ids, uplinkId, dongle.InterfaceGuid) < 0)
                        Note(DiagnosticFinding.PairMissing, pair, T("Kein eindeutiges Adapterpaar. DWA-F18 und einen zweiten 5-GHz-WLAN-Adapter in Windows prüfen.",
                            "No unique adapter pair. Check the DWA-F18 and a second 5 GHz Wi-Fi receiver in Windows."), 2);
                    else Note(DiagnosticFinding.PairOk, pair, T("Beide WLAN-Adapter erkannt. Die Frequenz lässt sich erst beim Senden bestätigen.",
                        "Both Wi-Fi adapters detected. Frequency is verified when broadcasting."));
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested) { Unknown(wifi, ex); }
        token.ThrowIfCancellationRequested();
        var net = await internet.WaitAsync(token);
        Note(net.Ok ? DiagnosticFinding.InternetOk : DiagnosticFinding.InternetFailed,
            T("PC-Internet", "PC internet"), Local(net.Description) + (net.Ok ? "" : T(
            ". Prüfe die Verbindung des PCs und ob www.microsoft.com erreichbar ist.", ". Check the PC connection and access to www.microsoft.com.")), net.Ok ? 0 : 2);
        try
        {
            // Für die VPN-Anzeige dieselbe Momentaufnahme wie beim Routentest nutzen.
            var route = net.RouteIndex is null ? null : (net.Adapters ?? NetworkInterface.GetAllNetworkInterfaces()).FirstOrDefault(n =>
                n.OperationalStatus == OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4) &&
                n.GetIPProperties().GetIPv4Properties()?.Index == net.RouteIndex);
            if (route is not null && LooksLikeTunnel(route.NetworkInterfaceType, route.Description))
                Note(DiagnosticFinding.Tunnel, "VPN", T("Die Route zum Testziel führt über einen möglichen Tunnel. Prüfe, ob das VPN den lokalen Netzwerkzugriff erlaubt.",
                    "Traffic to the test address may use a tunnel. Check whether the VPN allows local network access."), 1);
        }
        catch (Exception ex) { Unknown("VPN", ex); }

        var hotspot = T("Mobiler Hotspot", "Mobile hotspot");
        bool idle = false;
        uint? verifiedClients = null;
        // Kurze Momentaufnahme. Die Adminabfrage darf einen Stopp nicht blockieren.
        if (!await _gate.WaitAsync(0, token))
            Note(DiagnosticFinding.Busy, hotspot, T("Sitzungsprüfung läuft. Bitte erneut prüfen.", "Session check in progress. Try again."), 1);
        else
        {
            try
            {
                if (!HotspotMode.Available)
                    Note(DiagnosticFinding.HotspotUnavailable, hotspot, T("Windows-Hotspotfunktion fehlt. Windows-Version prüfen.",
                        "Windows hotspot support is missing. Check your Windows version."), 2);
                else if (ShouldMonitor && _ownedManager is not null)
                {
                    var manager = _ownedManager;
                    var active = HasActiveSenderCore() && SameDevice(dongle);
                    Note(active ? DiagnosticFinding.HotspotActive : DiagnosticFinding.HotspotInactive,
                        hotspot, active ? Local(_verifiedBand!) : T("Sender nicht bestätigt. Prüfe den Adapter und den mobilen Hotspot in Windows.",
                        "Could not verify the transmitter. Check the adapter and Mobile hotspot in Windows."), active ? 0 : 2);
                    if (active)
                    {
                        // Fehlende Clientdaten bedeuten nicht, dass der Hotspot blockiert ist.
                        try
                        {
                            verifiedClients = manager.ClientCount;
                            if (verifiedClients > 0) AddClientCheck(manager, verifiedClients.Value, rows, english);
                        }
                        catch (Exception ex) { Unknown(T("Geräte am Hotspot", "Hotspot clients"), ex); }
                    }
                }
                else if (_ownedManager is not null || _pendingStart is not null || _pendingStop is not null || _uncertainManager is not null)
                    Note(DiagnosticFinding.HotspotPending, hotspot, T("Vorgang läuft oder Sitzung unklar. Windows-Hotspotstatus prüfen.", "Pending or uncertain session. Check Mobile hotspot in Windows."), 1);
                else if (upstream is not null && uplinkId.HasValue && uplinkId != Guid.Empty)
                {
                    var capability = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(upstream);
                    if (FindTetheringConflict() is { } conflict) throw new InvalidOperationException(conflict);
                    idle = true;
                    if (capability == TetheringCapability.Enabled)
                        Note(DiagnosticFinding.HotspotReady, hotspot, T("Windows unterstützt den Start. Keine aktive Hotspot-Sitzung erkannt.",
                            "Windows allows hotspot startup. No active hotspot detected."));
                    else Note(DiagnosticFinding.HotspotBlocked, hotspot, $"{capability}. " + T("Die Windows-Einstellungen für den mobilen Hotspot und Richtlinien prüfen.",
                        "Check Mobile hotspot settings and policies."), 2);
                }
            }
            catch (InvalidOperationException ex) { Note(DiagnosticFinding.HotspotBlocked, hotspot, Local(ex.Message) + T(" Den vorhandenen Hotspot zuerst prüfen.", " Check the existing hotspot first."), 2); }
            catch (Exception ex) { Unknown(hotspot, ex); }
            finally { _gate.Release(); }
        }

        // Die zusätzliche Windows-Abfrage hält keine Sitzungssperre und läuft nie im Monitor.
        token.ThrowIfCancellationRequested();
        if (_continuity.Current && EmptyHotspotHint(verifiedClients, english, HotspotMode.ReadIdleTimeout) is { } clientHint)
            rows.Add(clientHint);

        // Bei aktivem eigenen Hotspot gehört eine Freigabe zum Normalbetrieb.
        if (idle)
        {
            var label = T("Internetfreigabe und IP-Bereich", "Internet sharing and IP range");
            try
            {
                var shares = IcsShareInspector.Inspect();
                token.ThrowIfCancellationRequested();
                if (shares.State == IcsInspectionState.Unknown)
                    shares = await ElevatedIcsProbe.InspectAsync(token);
                var (finding, level, hint) = shares.State switch
                {
                    IcsInspectionState.Conflict => (DiagnosticFinding.SharingConflict, 2,
                        T(" Prüfe den Freigabe-Tab des betroffenen Adapters und die Adressbereiche virtueller Switches.",
                          " Check adapter sharing settings and the subnets used by virtual switches.")),
                    IcsInspectionState.Clear => (DiagnosticFinding.SharingOk, 0, ""),
                    _ => (DiagnosticFinding.SharingUnknown, 1,
                        T(" Die Prüfung ist offen. Die installierte App verwenden und die Windows-Abfrage prüfen.",
                          " This check is incomplete. Use the installed app and check the Windows prompt."))
                };
                Note(finding, label, Local(shares.Detail) + hint, level);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { Unknown(label, ex); }
        }
        token.ThrowIfCancellationRequested();
        return rows;
    }

    internal static bool LooksLikeTunnel(NetworkInterfaceType type, string description) =>
        type == NetworkInterfaceType.Tunnel || new[] { "WireGuard", "OpenVPN", "Wintun", "TAP-Windows", "VPN" }
            .Any(s => description.Contains(s, StringComparison.OrdinalIgnoreCase));

    internal static DiagnosticRow? EmptyHotspotHint(uint? verifiedClients, bool english, Func<bool?> readTimeout)
    {
        if (verifiedClients != 0) return null;
        bool? enabled;
        try { enabled = readTimeout(); }
        catch (Exception) { enabled = null; } // Fehlende Berechtigung lässt die Gerätezahl gültig.
        return DiagnosticReport.NoClients(english, enabled);
    }

    private static void AddClientCheck(NetworkOperatorTetheringManager manager, uint count, List<DiagnosticRow> rows, bool english)
    {
        string T(string de, string en) => english ? en : de;
        var label = T("Geräte am Hotspot", "Hotspot clients");
        var ips = manager.GetTetheringClients().SelectMany(c => c.HostNames)
            .Select(h => IPAddress.TryParse(h.CanonicalName, out var address) ? address : null)
            .OfType<IPAddress>().Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).ToArray();
        var selfAssigned = ips.Any(ip => ip.GetAddressBytes() is [169, 254, _, _]);
        var detail = selfAssigned
            ? T("Eine 169.254-Adresse deutet auf fehlende Adressvergabe hin. Gerät neu verbinden und die Windows-Freigabe prüfen.",
                "A 169.254 address suggests missing DHCP. Reconnect the device and check internet sharing.")
            : ips.Length == 0
                ? T("Windows meldet keine IPv4-Adresse. Prüfe die IP auf der Quest.", "No IPv4 address reported. Check the IP on your Quest.")
                : T("Windows meldet lokale IPv4-Adressen. Bei fehlendem Bild die Streaming-App und deren Firewallfreigabe prüfen.",
                    "Windows reports local IPv4 addresses. For a missing picture, check the streaming app and its firewall permissions.");
        var finding = selfAssigned ? DiagnosticFinding.ClientSelfAssigned :
            ips.Length == 0 ? DiagnosticFinding.ClientIpMissing : DiagnosticFinding.ClientIpOk;
        rows.Add(new(label, $"{count} · {detail}", finding == DiagnosticFinding.ClientIpOk ? 0 : 1, finding));
    }
}
