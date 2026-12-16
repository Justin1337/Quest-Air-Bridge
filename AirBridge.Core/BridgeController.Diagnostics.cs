using Microsoft.Win32;
using System.Net;
using System.Net.NetworkInformation;
using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

public sealed record DiagnosticRow(string Name, string Detail, int Level);

public sealed partial class BridgeController
{
    // Die Diagnose beschreibt nur den aktuellen Zustand. Sie startet weder
    // einen Hotspot noch schreibt sie Freigaben, Treiber oder Firewallregeln.
    public async Task<IReadOnlyList<DiagnosticRow>> TroubleshootAsync(bool english, CancellationToken token)
    {
        var rows = new List<DiagnosticRow>();
        string T(string de, string en) => english ? en : de;
        string Local(string de) => english ? BridgeText.English(de) : de;
        void Note(string label, string message, int level = 0) => rows.Add(new(label, message, level));
        void Unknown(string label, Exception ex) => Note(label, T("Prüfung nicht möglich", "Check unavailable") +
            $" (0x{ex.HResult:X8}). " + T("Schließe andere Hotspot-Apps und prüfe erneut.", "Close other hotspot apps and check again."), 1);

        // Der HTTP-Test kann unabhängig von Geräte- und Freigabeprüfung laufen.
        var internet = CheckInternetAsync();
        PnpNetworkAdapter? dongle = null;
        var usbLabel = T("USB und Treiber", "USB and driver");
        try
        {
            dongle = PnpNetworkAdapter.Find();
            if (dongle is null)
            {
                var plugged = PnpNetworkAdapter.UsbPresent();
                Note(usbLabel, plugged
                    ? T("DWA-F18 am USB erkannt, aber kein Netzwerkadapter vorhanden. Im Menü die Treiberhilfe öffnen und den Gerätestatus prüfen.",
                        "The DWA-F18 is on USB but has no network interface. Open driver help in the menu and check Device Manager.")
                    : T("DWA-F18 nicht erkannt. Direkt einstecken und erneut prüfen. USB 2.0 ist zulässig.",
                        "DWA-F18 not detected. Plug it in directly and check again. USB 2.0 is supported."), 2);
            }
            else if (!dongle.IsStarted || dongle.ProblemCode is not null)
                Note(usbLabel, $"DWA-F18 · {dongle.ProblemCode?.ToString() ?? "PnP"}. " +
                    (dongle.ProblemCode == 22
                        ? T("Im Geräte-Manager den Adapter aktivieren.", "Enable the adapter in Device Manager.")
                        : T("Im Geräte-Manager den Gerätestatus prüfen. Bei fehlendem Treiber die Treiberhilfe öffnen.",
                            "Check device status in Device Manager. If the driver is missing, open driver help.")), 2);
            else Note(usbLabel, $"DWA-F18 · {dongle.Driver}");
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
                Note(serviceLabel, string.Join(", ", disabled) + T(" deaktiviert oder nicht gefunden. In „Dienste“ die Starteinstellung und ggf. Richtlinien prüfen.",
                    " disabled or missing. Check startup settings and policies in Services."), 2);
            else Note(serviceLabel, T("WLAN, Hotspot, DHCP und Internetfreigabe sind nicht deaktiviert.",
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
        }
        catch (Exception ex) { Unknown(T("Internetprofil", "Internet profile"), ex); }
        try
        {
            token.ThrowIfCancellationRequested();
            var access = await WiFiAdapter.RequestAccessAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), token);
            if (access != WiFiAccessStatus.Allowed)
                Note(wifi, $"{access}. " + T("Unter Datenschutz und Sicherheit → Standort den Zugriff für Apps und Desktop-Apps prüfen.",
                    "Check access for apps and desktop apps in Privacy & security → Location."), 2);
            else
            {
                Note(wifi, T("Windows erlaubt die WLAN-Abfrage.", "Windows allows Wi-Fi access."));
                if (dongle is not null && uplinkId.HasValue)
                {
                    var adapters = await WiFiAdapter.FindAllAdaptersAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(12), token);
                    var ids = adapters.Select(a => a.NetworkAdapter.NetworkAdapterId).ToArray();
                    var pair = T("Sender und Empfänger", "Transmitter and receiver");
                    if (uplinkId == dongle.InterfaceGuid)
                        Note(pair, T("Der PC nutzt die DWA-F18 selbst fürs Internet. Erst den normalen LAN- oder WLAN-Zugang verbinden.",
                            "The PC is using the DWA-F18 for internet. Connect your regular Ethernet or Wi-Fi adapter first."), 2);
                    else if (BeaconVerifier.ReceiverIndex(ids, uplinkId, dongle.InterfaceGuid) < 0)
                        Note(pair, T("Kein eindeutiges Adapterpaar. DWA-F18 und einen zweiten 5-GHz-WLAN-Adapter in Windows prüfen.",
                            "No unique adapter pair. Check the DWA-F18 and a second 5 GHz Wi-Fi receiver in Windows."), 2);
                    else Note(pair, T("Beide WLAN-Adapter erkannt. Die Frequenz lässt sich erst beim Senden bestätigen.",
                        "Both Wi-Fi adapters detected. Frequency is verified when broadcasting."));
                }
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested) { Unknown(wifi, ex); }
        token.ThrowIfCancellationRequested();
        var net = await internet.WaitAsync(token);
        Note(T("PC-Internet", "PC internet"), Local(net.Description) + (net.Ok ? "" : T(
            ". Prüfe die Verbindung des PCs und ob www.microsoft.com erreichbar ist.", ". Check the PC connection and access to www.microsoft.com.")), net.Ok ? 0 : 2);
        try
        {
            // Ein installierter VPN-Adapter oder Hyper-V-Switch allein ist kein Fehler.
            var route = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n =>
                n.OperationalStatus == OperationalStatus.Up && n.Supports(NetworkInterfaceComponent.IPv4) &&
                n.GetIPProperties().GetIPv4Properties()?.Index == net.RouteIndex);
            if (route is not null && LooksLikeTunnel(route.NetworkInterfaceType, route.Description))
                Note("VPN", T("Die Route zum Testziel führt über einen möglichen Tunnel. Prüfe, ob das VPN den lokalen Netzwerkzugriff erlaubt.",
                    "Traffic to the test address may use a tunnel. Check whether the VPN allows local network access."), 1);
        }
        catch (Exception ex) { Unknown("VPN", ex); }

        var hotspot = T("Mobiler Hotspot", "Mobile hotspot");
        bool idle = false;
        // Kurze Momentaufnahme. Die Adminabfrage darf einen Stopp nicht blockieren.
        if (!await _gate.WaitAsync(0, token))
            Note(hotspot, T("Sitzungsprüfung läuft. Bitte erneut prüfen.", "Session check in progress. Try again."), 1);
        else
        {
            try
            {
                if (!HotspotMode.Available || upstream is null)
                    Note(hotspot, T("Windows-Hotspotfunktion oder Internetprofil fehlt. Windows-Version und Internetzugang prüfen.",
                        "Windows hotspot support or the internet profile is missing. Check Windows and internet access."), 2);
                else if (ShouldMonitor && _ownedManager is not null)
                {
                    var count = _ownedManager.ClientCount;
                    var active = _ownedManager.TetheringOperationalState == TetheringOperationalState.On &&
                        _senderId is Guid expected && SenderIsUp(expected, NetworkInterface.GetAllNetworkInterfaces());
                    Note(hotspot, active ? Local(_verifiedBand!) : T("Sender nicht mehr aktiv. Beenden und neu starten.",
                        "Transmitter inactive. Stop the session and start again."), active ? 0 : 2);
                    if (active) AddClientCheck(_ownedManager, count, rows, english);
                }
                else if (_ownedManager is not null || _pendingStart is not null || _pendingStop is not null || _uncertainManager is not null)
                    Note(hotspot, T("Vorgang läuft oder Sitzung unklar. Windows-Hotspotstatus prüfen.", "Pending or uncertain session. Check Mobile hotspot in Windows."), 1);
                else
                {
                    var capability = NetworkOperatorTetheringManager.GetTetheringCapabilityFromConnectionProfile(upstream);
                    EnsureNoForeignTethering();
                    idle = true;
                    if (capability == TetheringCapability.Enabled)
                        Note(hotspot, T("Windows unterstützt den Start. Keine aktive Hotspot-Sitzung erkannt.",
                            "Windows allows hotspot startup. No active hotspot detected."));
                    else Note(hotspot, $"{capability}. " + T("Die Windows-Einstellungen für den mobilen Hotspot und Richtlinien prüfen.",
                        "Check Mobile hotspot settings and policies."), 2);
                }
            }
            catch (InvalidOperationException ex) { Note(hotspot, Local(ex.Message) + T(" Den vorhandenen Hotspot zuerst prüfen.", " Check the existing hotspot first."), 2); }
            catch (Exception ex) { Unknown(hotspot, ex); }
            finally { _gate.Release(); }
        }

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
                var hint = shares.State switch
                {
                    IcsInspectionState.Conflict => T(" Prüfe den Freigabe-Tab des betroffenen Adapters und die Adressbereiche virtueller Switches.",
                        " Check adapter sharing settings and the subnets used by virtual switches."),
                    IcsInspectionState.Unknown => T(" Die Prüfung ist offen. Die installierte App verwenden und die Windows-Abfrage prüfen.",
                        " This check is incomplete. Use the installed app and check the Windows prompt."),
                    _ => ""
                };
                Note(label, Local(shares.Detail) + hint, shares.Clear ? 0 : shares.State == IcsInspectionState.Conflict ? 2 : 1);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { Unknown(label, ex); }
        }
        token.ThrowIfCancellationRequested();
        return rows;
    }

    internal static bool LooksLikeTunnel(NetworkInterfaceType type, string description) =>
        type == NetworkInterfaceType.Tunnel || new[] { "WireGuard", "OpenVPN", "Wintun", "TAP-Windows", "VPN" }
            .Any(s => description.Contains(s, StringComparison.OrdinalIgnoreCase));

    private static void AddClientCheck(NetworkOperatorTetheringManager manager, uint count, List<DiagnosticRow> rows, bool english)
    {
        string T(string de, string en) => english ? en : de;
        var label = T("Geräte am Hotspot", "Hotspot clients");
        if (count == 0)
        {
            rows.Add(new(label, T("Kein Gerät verbunden. Wähle auf der Quest das richtige WLAN und gib nach einem App-Neustart das aktuelle Passwort ein.",
                "No devices connected. Select the correct Wi-Fi network on your Quest and enter the current password after restarting the app."), 1));
            return;
        }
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
        rows.Add(new(label, $"{count} · {detail}", selfAssigned || ips.Length == 0 ? 1 : 0));
    }
}
