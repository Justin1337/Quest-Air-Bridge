using Windows.Foundation.Metadata;
using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

/// <summary>Ältere Systeme starten ausschließlich ein vom Benutzer vorbereitetes Profil.</summary>
public static class HotspotMode
{
    private const string Manager = "Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager";
    private const string Profile = "Windows.Networking.NetworkOperators.NetworkOperatorTetheringAccessPointConfiguration";

    public static bool UsesSavedProfile => !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100);

    // Ein fehlendes Feature auf einem aktuellen System ist kein Anlass,
    // unbemerkt das gespeicherte Windows-Profil zu verwenden.
    internal static bool Available =>
        ApiInformation.IsMethodPresent(Manager, "CreateFromConnectionProfile", 2) &&
        (UsesSavedProfile
            ? ApiInformation.IsPropertyPresent(Profile, "Band") &&
              ApiInformation.IsMethodPresent(Manager, "StartTetheringAsync", 0)
            : ApiInformation.IsMethodPresent(Manager, "StartTetheringAsync", 1) &&
              ApiInformation.IsTypePresent("Windows.Networking.NetworkOperators.NetworkOperatorTetheringSessionAccessPointConfiguration"));

    // Die optionale Energiesparabfrage ist keine Voraussetzung für den Start.
    internal static bool? ReadIdleTimeout() =>
        ApiInformation.IsMethodPresent(Manager, nameof(NetworkOperatorTetheringManager.IsNoConnectionsTimeoutEnabled), 0)
            ? NetworkOperatorTetheringManager.IsNoConnectionsTimeoutEnabled() : null;

    internal static bool Matches(NetworkOperatorTetheringManager manager, string name)
    {
        var saved = manager.GetCurrentAccessPointConfiguration();
        return saved is not null && Matches(name, saved.Ssid, saved.Band);
    }

    internal static bool Matches(string name, string? saved, TetheringWiFiBand band) =>
        band == TetheringWiFiBand.FiveGigahertz && !string.IsNullOrWhiteSpace(name) &&
        string.Equals(name, saved, StringComparison.Ordinal);
}
