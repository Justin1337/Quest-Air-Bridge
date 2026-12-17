using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace AirBridge.Core;

public enum DriverState { Unknown, Absent, Multiple, Ready, Disabled, Missing, OtherProblem }

public readonly record struct DriverInfo(DriverState State, Version? Installed)
{
    public bool CanInstall => State == DriverState.Missing ||
        (State == DriverState.Ready && Installed is not null && Installed < DriverSource.Version);
}

internal sealed record DriverTarget(string InstanceId, DriverInfo Info, string? InfName);

public static class DriverDetection
{
    public static DriverState Inspect() => Read().State;
    public static DriverInfo Read() => Read(PnpNetworkAdapter.PresentUsbTargets(), out _);

    internal static DriverTarget? ReadTarget()
    {
        Read(PnpNetworkAdapter.PresentUsbTargets(), out var target);
        return target;
    }

    internal static DriverInfo Read(IEnumerable<DriverTarget> states, out DriverTarget? target)
    {
        target = null;
        try
        {
            using var devices = states.GetEnumerator();
            if (!devices.MoveNext()) return new(DriverState.Absent, null);
            var first = devices.Current;
            if (devices.MoveNext()) return new(DriverState.Multiple, null);
            if (first.Info.State != DriverState.Unknown) target = first;
            return first.Info;
        }
        catch (Exception)
        {
            target = null;
            return new(DriverState.Unknown, null);
        }
    }

    internal static DriverTarget Resolve(string instance, DriverState state, bool bound, string? version, string? inf)
    {
        if (!bound)
            return new(instance, new(state == DriverState.Ready ? DriverState.Unknown : state, null), null);
        // Ein Eintrag trotz Code 28 ist keine Erstinstallation. Bei einer
        // unklaren INF darf ein laufender Treiber nicht ersetzt werden.
        if (inf is not { Length: > 7 } || !inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase) ||
            !inf.EndsWith(".inf", StringComparison.OrdinalIgnoreCase) || !inf[3..^4].All(char.IsAsciiDigit))
            inf = null;
        if (state == DriverState.Missing || (state == DriverState.Ready && inf is null))
            state = DriverState.OtherProblem;
        return new(instance, new(state, ParseVersion(version)), inf?.ToLowerInvariant());
    }

    // Nur vier numerische Teile aus dem Registrywert, ohne Anbieter oder Freitext.
    private static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Any(c => c != '.' && !char.IsAsciiDigit(c)) ||
            !Version.TryParse(text, out var version) || version.Revision < 0 ||
            version.Major > ushort.MaxValue || version.Minor > ushort.MaxValue ||
            version.Build > ushort.MaxValue || version.Revision > ushort.MaxValue)
            return null;
        return version;
    }
}

internal sealed record PnpNetworkAdapter(
    string DeviceInstanceId,
    string HardwareId,
    string Name,
    Guid InterfaceGuid,
    string Driver,
    bool IsStarted,
    uint? ProblemCode)
{
    internal string? RawDriverVersion { get; init; }

    // Diese Kennung dient nur als Suchfilter. DeviceInstanceId und die
    // Schnittstellen-GUID werden bei jeder Diagnose neu aus PnP gelesen.
    private const string ExpectedUsbPrefix = @"USB\VID_2001&PID_3323";
    private static readonly Guid NetClass = new("4d36e972-e325-11ce-bfc1-08002be10318");
    private const uint DigcfPresent = 0x00000002;
    private const uint SpdrpDeviceDesc = 0x00000000;
    private const uint SpdrpHardwareId = 0x00000001;
    private const uint SpdrpDriver = 0x00000009;
    private const uint SpdrpFriendlyName = 0x0000000C;
    private const uint DnHasProblem = 0x00000400;
    private const uint DnStarted = 0x00000008;
    private const int ErrorNoMoreItems = 259;
    private const int ErrorInsufficientBuffer = 122;

    internal static PnpNetworkAdapter? Find()
    {
        // SetupAPI enumeriert ausschließlich derzeit präsente Geräte der
        // Netzwerkkartenklasse. Ein alter Treibereintrag allein reicht nicht.
        var classGuid = NetClass;
        var set = SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, DigcfPresent);
        if (set == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "PnP-Netzwerkkarten konnten nicht gelesen werden.");

        try
        {
            var matches = new List<PnpNetworkAdapter>();
            // Nur innerhalb dieser Aufzählung teilen, nie zwischen parallelen Prüfungen.
            var instanceBuffer = new StringBuilder(1024);
            for (uint index = 0; ; index++)
            {
                var data = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref data))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == ErrorNoMoreItems) break;
                    throw new Win32Exception(error, "PnP-Geräteliste konnte nicht vollständig gelesen werden.");
                }

                var instanceId = ReadInstanceId(set, ref data, instanceBuffer);
                var actualId = SelectNetworkId(ReadProperty(set, ref data, SpdrpHardwareId), instanceId);
                if (actualId is null) continue;
                var driverKey = ReadProperty(set, ref data, SpdrpDriver)?.TrimEnd('\0');
                if (string.IsNullOrWhiteSpace(driverKey))
                    throw new InvalidOperationException($"DWA-F18 ist präsent, hat aber keinen zugeordneten Netzwerktreiber ({instanceId}).");

                // Der von PnP gelieferte Klassen-Unterschlüssel enthält die
                // NetCfgInstanceId. Nur diese GUID wird mit WinRT verglichen;
                // Anzeigenamen und Interface-Indizes sind nicht stabil.
                using var driver = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driverKey);
                var guidText = driver?.GetValue("NetCfgInstanceId") as string;
                if (!Guid.TryParse(guidText, out var interfaceGuid) || interfaceGuid == Guid.Empty)
                    throw new InvalidOperationException($"DWA-F18 ist präsent, aber ihre Netzwerk-GUID fehlt ({instanceId}).");

                var name = ReadProperty(set, ref data, SpdrpFriendlyName)
                    ?? ReadProperty(set, ref data, SpdrpDeviceDesc)
                    ?? "D-Link DWA-F18";
                var version = driver?.GetValue("DriverVersion", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                var provider = driver?.GetValue("ProviderName") as string ?? "Anbieter unbekannt";
                var cmResult = CmGetDevNodeStatus(out var status, out var code, data.DevInst, 0);
                if (cmResult != 0)
                    throw new InvalidOperationException($"PnP-Gerätestatus konnte nicht gelesen werden (ConfigMgr {cmResult}).");
                var problem = (status & DnHasProblem) != 0 ? code : (uint?)null;

                matches.Add(new PnpNetworkAdapter(instanceId, actualId, name, interfaceGuid,
                    $"{version ?? "Version unbekannt"} ({provider})", (status & DnStarted) != 0, problem)
                    { RawDriverVersion = version });
            }

            if (matches.Count > 1)
                throw new InvalidOperationException("Mehrere präsente DWA-F18-Netzwerkkarten gefunden. Bitte nur eine anschließen.");
            return matches.SingleOrDefault();
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    // Ein USB-Gerät ohne installierten Treiber fehlt in der Netzwerkklasse.
    // Hier zählen nur gegenwärtig angeschlossene Geräte, keine alten Einträge.
    internal static bool UsbPresent()
    {
        var set = OpenUsbDevices();
        try { return MatchingUsb(set).Any(); }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    private static IntPtr OpenUsbDevices()
    {
        var any = Guid.Empty;
        const uint allClasses = 0x4;
        var set = SetupDiGetClassDevs(ref any, "USB", IntPtr.Zero, DigcfPresent | allClasses);
        if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return set;
    }

    private static IEnumerable<(string Instance, SpDevinfoData Data)> MatchingUsb(IntPtr set)
    {
        for (uint index = 0; ; index++)
        {
            var data = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
            if (!SetupDiEnumDeviceInfo(set, index, ref data))
            {
                var error = Marshal.GetLastWin32Error();
                if (error == ErrorNoMoreItems) yield break;
                throw new Win32Exception(error);
            }
            var instance = ReadInstanceId(set, ref data);
            if (IsMatchingUsbId(instance)) yield return (instance, data);
        }
    }

    internal static IEnumerable<DriverTarget> PresentUsbTargets()
    {
        var set = OpenUsbDevices();
        try
        {
            foreach (var (instance, data) in MatchingUsb(set))
                yield return ReadBinding(set, instance, data);
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    private static DriverTarget ReadBinding(IntPtr set, string instance, SpDevinfoData data)
    {
        var ids = ReadProperty(set, ref data, SpdrpHardwareId, requireMultiString: true);
        if (CmGetDevNodeStatus(out var status, out var code, data.DevInst, 0) != 0)
            return new(instance, new(DriverState.Unknown, null), null);
        var state = ClassifyUsb(instance, ids, status, code, data.ClassGuid == NetClass);
        if (state == DriverState.Unknown) return new(instance, new(state, null), null);

        // DEVPKEY_Device_Driver unterscheidet einen fehlenden Eintrag von
        // einem Lesefehler. Eine Netzwerk-GUID existiert beim Startfehler oft noch nicht.
        var path = DriverKey(set, ref data);
        if (path is null) return DriverDetection.Resolve(instance, state, false, null, null);
        using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + path)
            ?? throw new InvalidDataException();
        string? ReadValue(string name) =>
            key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        var result = DriverDetection.Resolve(instance, state, true, ReadValue("DriverVersion"), ReadValue("InfPath"));
        if (DriverKey(set, ref data) != path) throw new InvalidDataException();
        return result;
    }

    private static string? DriverKey(IntPtr set, ref SpDevinfoData data)
    {
        const int errorNotFound = 1168;
        const uint propertyString = 0x12;
        var key = new DevPropKey { Format = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 11 };
        var buffer = new byte[512];
        if (!SetupDiGetDevicePropertyW(set, ref data, ref key, out var type, buffer, (uint)buffer.Length, out var size, 0))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == errorNotFound) return null;
            throw new Win32Exception(error);
        }
        if (type != propertyString || size < 4 || size > buffer.Length || (size & 1) != 0 ||
            buffer[size - 1] != 0 || buffer[size - 2] != 0) throw new InvalidDataException();
        var path = Encoding.Unicode.GetString(buffer, 0, (int)size - 2);
        var prefix = data.ClassGuid.ToString("B") + "\\";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            path.Length == prefix.Length || !path[prefix.Length..].All(char.IsAsciiDigit))
            throw new InvalidDataException();
        return path;
    }

    // Nur zur Rücknahme einer eigenen Erstinstallation. Windows setzt dabei
    // die Geräteeinstellungen zurück. Das Paket bleibt im Treiberspeicher.
    internal static bool RemoveDeviceBinding(string instanceId, out bool reboot)
    {
        reboot = false;
        const uint installNullDriver = 0x4;
        try
        {
            var set = OpenUsbDevices();
            try
            {
                var (instance, data) = MatchingUsb(set).Single();
                if (!instance.Equals(instanceId, StringComparison.OrdinalIgnoreCase)) return false;
                var target = ReadBinding(set, instance, data);
                if (!CanRemoveBinding(target, instanceId)) return false;
                return DiInstallDevice(IntPtr.Zero, set, ref data, IntPtr.Zero, installNullDriver, out reboot);
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }
        catch (Exception) { return false; }
    }

    internal static bool CanRemoveBinding(DriverTarget target, string instanceId) =>
        target.InstanceId.Equals(instanceId, StringComparison.OrdinalIgnoreCase) &&
        target.Info.State is DriverState.Ready or DriverState.OtherProblem &&
        target.Info.Installed == DriverSource.Version && target.InfName is not null;

    internal static DriverState ClassifyUsb(string instance, string? ids, uint status, uint code, bool networkClass)
    {
        // Die INF unterstützt auch PID 3321. Nur ein vollständiger 3323-Eintrag
        // in der Liste der Hardware-IDs bestätigt das Zielgerät.
        if (!instance.StartsWith(ExpectedUsbPrefix + "\\", StringComparison.OrdinalIgnoreCase) ||
            instance.Length <= ExpectedUsbPrefix.Length + 1 ||
            ids?.Split('\0').Contains(ExpectedUsbPrefix, StringComparer.OrdinalIgnoreCase) != true)
            return DriverState.Unknown;
        bool started = (status & DnStarted) != 0;
        if ((status & DnHasProblem) == 0)
            return started && networkClass ? DriverState.Ready : DriverState.OtherProblem;
        if (started) return DriverState.Unknown;
        return code switch
        {
            28 => DriverState.Missing,  // CM_PROB_FAILED_INSTALL
            22 => DriverState.Disabled,
            _ => DriverState.OtherProblem
        };
    }

    internal static bool IsMatchingUsbId(string id) =>
        id.Equals(ExpectedUsbPrefix, StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(ExpectedUsbPrefix + "&", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(ExpectedUsbPrefix + "\\", StringComparison.OrdinalIgnoreCase);

    internal static string? SelectNetworkId(string? hardwareIds, string instanceId)
    {
        // Fremde Netzwerkkarten ohne String-Array prüfen. Für Kandidaten
        // entscheidet weiterhin der vollständige Vergleich inklusive Grenze.
        var ids = hardwareIds.AsSpan();
        foreach (var range in ids.Split('\0'))
        {
            var entry = ids[range];
            if (!entry.StartsWith(ExpectedUsbPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            var id = entry.ToString();
            if (IsMatchingUsbId(id)) return id;
        }
        return IsMatchingUsbId(instanceId) ? instanceId : null;
    }

    // Die virtuelle WLAN-Schnittstelle hat eine eigene GUID. Ihr übergeordnetes
    // PnP-Gerät muss genau der für diesen Start ausgewählte USB-Adapter sein.
    // So genügt ein zufällig gleichnamiges Netz in der Nachbarschaft nicht.
    internal bool IsParentOf(Guid virtualGuid)
    {
        var classGuid = NetClass;
        var set = SetupDiGetClassDevs(ref classGuid, null, IntPtr.Zero, DigcfPresent);
        if (set == new IntPtr(-1)) return false;
        try
        {
            for (uint index = 0; ; index++)
            {
                var data = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref data)) return false;
                if (CmGetParent(out var parent, data.DevInst, 0) != 0) continue;
                var instance = new StringBuilder(512);
                if (CmGetDeviceId(parent, instance, (uint)instance.Capacity, 0) != 0 ||
                    !DeviceInstanceId.Equals(instance.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
                var key = ReadProperty(set, ref data, SpdrpDriver);
                if (string.IsNullOrWhiteSpace(key)) continue;
                using var driver = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + key);
                if (Guid.TryParse(driver?.GetValue("NetCfgInstanceId") as string, out var guid) &&
                    guid == virtualGuid && guid != Guid.Empty) return true;
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Parent")]
    private static extern uint CmGetParent(out uint parent, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_Device_IDW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint CmGetDeviceId(uint devInst, StringBuilder buffer, uint size, uint flags);

    private static string ReadInstanceId(IntPtr set, ref SpDevinfoData data, StringBuilder? buffer = null)
    {
        var text = buffer?.Clear() ?? new StringBuilder(1024);
        if (!SetupDiGetDeviceInstanceId(set, ref data, text, text.Capacity, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "PnP-Gerätekennung konnte nicht gelesen werden.");
        return text.ToString();
    }

    private static string? ReadProperty(IntPtr set, ref SpDevinfoData data, uint property, bool requireMultiString = false)
    {
        // SetupDiGetDeviceRegistryProperty liefert UTF-16, bei HardwareIds
        // mehrere mit NUL getrennte Kennungen. Das erste Abfragen ermittelt
        // nur die notwendige Puffergröße und ändert keinen Gerätezustand.
        if (SetupDiGetDeviceRegistryProperty(set, ref data, property, out _, null, 0, out var bytesNeeded))
            return null;
        var error = Marshal.GetLastWin32Error();
        if (error != ErrorInsufficientBuffer) return null;
        var bytes = new byte[bytesNeeded];
        if (!SetupDiGetDeviceRegistryProperty(set, ref data, property, out var type, bytes, (uint)bytes.Length, out var length))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "PnP-Geräteeigenschaft konnte nicht gelesen werden.");
        if (requireMultiString && (type != (uint)RegistryValueKind.MultiString || length != bytes.Length ||
            length < 4 || (length & 1) != 0 || bytes[^4] != 0 || bytes[^3] != 0 || bytes[^2] != 0 || bytes[^1] != 0))
            return null;
        return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevPropKey
    {
        public Guid Format;
        public uint Id;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SpDevinfoData data, ref DevPropKey key,
        out uint type, [Out] byte[] buffer, uint bufferSize, out uint size, uint flags);

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("newdev.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref SpDevinfoData data, IntPtr driver,
        uint flags, [MarshalAs(UnmanagedType.Bool)] out bool reboot);

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevinfoData
    {
        public uint CbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr parent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SpDevinfoData data);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInstanceId(IntPtr set, ref SpDevinfoData data,
        StringBuilder instanceId, int bufferSize, out int requiredSize);

    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref SpDevinfoData data,
        uint property, out uint propertyType, byte[]? buffer, uint bufferSize, out uint requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("cfgmgr32.dll", EntryPoint = "CM_Get_DevNode_Status")]
    private static extern uint CmGetDevNodeStatus(out uint status, out uint problemNumber, uint devInst, uint flags);
}
