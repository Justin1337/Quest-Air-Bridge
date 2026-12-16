using Windows.Networking.NetworkOperators;

namespace AirBridge.Core;

internal static class StartOwnership
{
    /// <summary>
    /// Windows hat keinen an die App gebundenen Sitzungstoken. Deshalb darf
    /// der beobachtete Zustand On allein nie zum Besitzbeweis werden: eine
    /// fremde Sitzung könnte nach unserem letzten Off-Check gestartet sein.
    /// Nur der erfolgreiche eigene WinRT-Start UND tatsächlich On erlauben
    /// einen späteren Stop durch diese App.
    /// </summary>
    internal static bool MayOwn(TetheringOperationStatus result,
        TetheringOperationalState actualState) =>
        result == TetheringOperationStatus.Success && actualState == TetheringOperationalState.On;
}
