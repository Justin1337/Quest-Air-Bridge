using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AirBridge.Core;

internal static class PackageIdentity
{
    private const int ErrorInsufficientBuffer = 122;
    private const int AppModelErrorNoPackage = 15700;

    /// <summary>
    /// Prüft ausschließlich die Identität des aktuellen Prozesses. Der
    /// Paketname wird weder abgerufen noch gespeichert. Andere Rückgabecodes
    /// als 122 und 15700 sind echte Fehler und werden nicht als „unverpackt“
    /// oder als Freigabe für einen Start interpretiert.
    /// </summary>
    internal static bool IsPackagedProcess()
    {
        var length = 0;
        var result = GetCurrentPackageFullName(ref length, IntPtr.Zero);
        return result switch
        {
            ErrorInsufficientBuffer => true,
            AppModelErrorNoPackage => false,
            _ => throw new Win32Exception(result, $"Paketidentität konnte nicht gelesen werden (Win32 {result}).")
        };
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, IntPtr packageFullName);
}
