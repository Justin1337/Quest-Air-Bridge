using System.Collections;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace AirBridge.Core;

internal enum IcsInspectionState : byte
{
    Unknown = 0,
    Clear = 1,
    Conflict = 2
}

internal sealed record IcsInspection(IcsInspectionState State, string Detail)
{
    internal bool Clear => State == IcsInspectionState.Clear;
}

internal static class IcsShareInspector
{
    internal static IcsInspection Inspect()
    {
        object? manager = null;
        object? collection = null;
        var stage = "ICS-COM-Manager erstellen";
        try
        {
            // HNetCfg.HNetShare wird ausschließlich zum Lesen bestehender
            // Freigaben verwendet. EnableSharing/DisableSharing werden nie
            // aufgerufen. Ist die COM-Sicht gesperrt, startet die App nicht.
            var type = Type.GetTypeFromProgID("HNetCfg.HNetShare", throwOnError: true)
                ?? throw new InvalidOperationException("ICS-COM-Manager fehlt.");
            manager = Activator.CreateInstance(type)
                ?? throw new InvalidOperationException("ICS-COM-Manager konnte nicht erstellt werden.");
            dynamic sharing = manager;
            stage = "alle Netzwerkverbindungen auflisten";
            // EnumEveryConnection ist laut Microsoft eine COM-Eigenschaft,
            // kein parameterloser Methodenaufruf. Auch das Lesen kann durch
            // Windows/DCOM mit E_ACCESSDENIED verweigert werden.
            collection = sharing.EnumEveryConnection;
            if (collection is not IEnumerable connections)
                throw new InvalidOperationException("ICS-Verbindungsliste ist nicht enumerierbar.");

            var count = 0;
            foreach (object connection in connections)
            {
                object? configuration = null;
                try
                {
                    count++;
                    stage = "Freigabestatus einer Verbindung lesen";
                    configuration = sharing.INetSharingConfigurationForINetConnection(connection);
                    dynamic config = configuration;
                    if ((bool)config.SharingEnabled)
                        return new IcsInspection(IcsInspectionState.Conflict, "Eine vorhandene Windows-Internetfreigabe ist aktiv. Kein Start und keine Änderung dieser Freigabe.");
                }
                finally
                {
                    Release(configuration);
                    Release(connection);
                }
            }
            stage = "IPv4-Kollisionen prüfen";
            // Windows kann für die eingebaute Freigabe 192.168.137.0/24
            // wählen. Der Bereich wird hier nur auf Kollisionen geprüft und
            // weder konfiguriert noch als Zieladresse erzwungen.
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            foreach (var address in nic.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                var prefix = address.PrefixLength;
                if (prefix is < 0 or > 32)
                    throw new InvalidOperationException("IPv4-Präfixlänge unlesbar.");
                var bytes = address.Address.GetAddressBytes();
                var ip = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
                var mask = prefix == 0 ? 0u : uint.MaxValue << (32 - prefix);
                var first = ip & mask;
                var last = first | ~mask;
                const uint shareFirst = 0xC0A88900; // 192.168.137.0
                const uint shareLast = 0xC0A889FF;  // 192.168.137.255
                if (first <= shareLast && last >= shareFirst)
                    return new IcsInspection(IcsInspectionState.Conflict, $"Bestehendes IPv4-Präfix auf {nic.Name} überschneidet 192.168.137.0/24. Kein Start.");
            }
            return new IcsInspection(IcsInspectionState.Clear, $"{count} Verbindungen geprüft, keine aktive ICS-Freigabe oder bekannte IPv4-Kollision.");
        }
        catch (Exception ex)
        {
            // EnumPublic/EnumPrivate sind zusätzliche, ebenfalls nur lesende
            // COM-Sichten. Sie liefern hier Diagnosekontext. Ein leerer
            // Fallback ersetzt die fehlgeschlagene Vollprüfung noch nicht:
            // der Start benötigt dann die einmalige erhöhte Vollprüfung.
            var alternative = manager is null ? "" : ProbeSharedCollections(manager);
            var reason = ex.HResult == unchecked((int)0x80070005)
                ? "Zugriff verweigert (E_ACCESSDENIED, 0x80070005)"
                : $"{ex.GetType().Name} (0x{ex.HResult:X8})";
            return new IcsInspection(IcsInspectionState.Unknown,
                $"ICS-Prüfung bei „{stage}“ fehlgeschlagen: {reason}. {alternative} Beim Start ist eine einmalige lesende Adminprüfung nötig.");
        }
        finally
        {
            Release(collection);
            Release(manager);
        }
    }

    private static string ProbeSharedCollections(object manager)
    {
        object? publicCollection = null;
        object? privateCollection = null;
        try
        {
            dynamic sharing = manager;
            // ICSSC_DEFAULT = 0. Beide Aufrufe sind Abfragen und ändern keine
            // Freigabe. Bei einem Fehler wird auch daraus kein Freigabebeweis.
            publicCollection = sharing.EnumPublicConnections(0);
            privateCollection = sharing.EnumPrivateConnections(0);
            dynamic publicList = publicCollection;
            dynamic privateList = privateCollection;
            var publicCount = (int)publicList.Count;
            var privateCount = (int)privateList.Count;
            return $"Zusatzabfrage: {publicCount} öffentliche, {privateCount} private Freigabeverbindungen; Vollprüfung weiterhin offen.";
        }
        catch (Exception ex)
        {
            return $"Auch öffentliche/private Freigabeverbindungen sind nicht lesbar (0x{ex.HResult:X8}).";
        }
        finally
        {
            Release(publicCollection);
            Release(privateCollection);
        }
    }

    private static void Release(object? value)
    {
        try
        {
            if (value is not null && Marshal.IsComObject(value))
                Marshal.FinalReleaseComObject(value);
        }
        catch
        {
            // Fehler bei der Freigabe eines lokalen COM-Wrappers dürfen die
            // bereits ermittelte fail-closed Diagnose nicht verdecken.
        }
    }
}
