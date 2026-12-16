using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace AirBridge.Core;

internal sealed record PnpNetworkAdapter(
    string DeviceInstanceId,
    string HardwareId,
    string Name,
    Guid InterfaceGuid,
    string Driver,
    bool IsStarted,
    uint? ProblemCode)
{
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
            for (uint index = 0; ; index++)
            {
                var data = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref data))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == ErrorNoMoreItems) break;
                    throw new Win32Exception(error, "PnP-Geräteliste konnte nicht vollständig gelesen werden.");
                }

                var instanceId = ReadInstanceId(set, ref data);
                var ids = ReadProperty(set, ref data, SpdrpHardwareId)?.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    ?? [];
                var actualId = ids.FirstOrDefault(IsMatchingUsbId);
                if (actualId is null && !IsMatchingUsbId(instanceId))
                    continue;

                actualId ??= instanceId;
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
                var version = driver?.GetValue("DriverVersion") as string ?? "Version unbekannt";
                var provider = driver?.GetValue("ProviderName") as string ?? "Anbieter unbekannt";
                var cmResult = CmGetDevNodeStatus(out var status, out var code, data.DevInst, 0);
                if (cmResult != 0)
                    throw new InvalidOperationException($"PnP-Gerätestatus konnte nicht gelesen werden (ConfigMgr {cmResult}).");
                var problem = (status & DnHasProblem) != 0 ? code : (uint?)null;

                matches.Add(new PnpNetworkAdapter(instanceId, actualId, name, interfaceGuid,
                    $"{version} ({provider})", (status & DnStarted) != 0, problem));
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
        var any = Guid.Empty;
        const uint allClasses = 0x4;
        var set = SetupDiGetClassDevs(ref any, "USB", IntPtr.Zero, DigcfPresent | allClasses);
        if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            for (uint index = 0; ; index++)
            {
                var data = new SpDevinfoData { CbSize = (uint)Marshal.SizeOf<SpDevinfoData>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref data))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == ErrorNoMoreItems) return false;
                    throw new Win32Exception(error);
                }
                if (IsMatchingUsbId(ReadInstanceId(set, ref data))) return true;
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    internal static bool IsMatchingUsbId(string id) =>
        id.Equals(ExpectedUsbPrefix, StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(ExpectedUsbPrefix + "&", StringComparison.OrdinalIgnoreCase) ||
        id.StartsWith(ExpectedUsbPrefix + "\\", StringComparison.OrdinalIgnoreCase);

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

    private static string ReadInstanceId(IntPtr set, ref SpDevinfoData data)
    {
        var text = new StringBuilder(1024);
        if (!SetupDiGetDeviceInstanceId(set, ref data, text, text.Capacity, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "PnP-Gerätekennung konnte nicht gelesen werden.");
        return text.ToString();
    }

    private static string? ReadProperty(IntPtr set, ref SpDevinfoData data, uint property)
    {
        // SetupDiGetDeviceRegistryProperty liefert UTF-16, bei HardwareIds
        // mehrere mit NUL getrennte Kennungen. Das erste Abfragen ermittelt
        // nur die notwendige Puffergröße und ändert keinen Gerätezustand.
        if (SetupDiGetDeviceRegistryProperty(set, ref data, property, out _, null, 0, out var bytesNeeded))
            return null;
        var error = Marshal.GetLastWin32Error();
        if (error != ErrorInsufficientBuffer) return null;
        var bytes = new byte[bytesNeeded];
        if (!SetupDiGetDeviceRegistryProperty(set, ref data, property, out _, bytes, (uint)bytes.Length, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "PnP-Geräteeigenschaft konnte nicht gelesen werden.");
        return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
    }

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
