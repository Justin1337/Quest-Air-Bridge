using Microsoft.Win32.SafeHandles;
using System.Buffers;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tuning = AirBridge.Core.PerformanceTuning;

namespace AirBridge.Core;

// Nur im eingeschalteten Leistungsmodus. Namen dienen der Vorauswahl,
// jede Änderung erfordert eine erneute Prüfung mit demselben Prozesshandle.
internal static class PerformanceProcesses
{
    private const uint Query = 0x1000, SetInfo = 0x0200;
    private const int NoMoreFiles = 18, InvalidParameter = 87, InsufficientBuffer = 122;
    private static readonly int Session = SessionOf(Environment.ProcessId);

    private static int SessionOf(int pid) => ProcessIdToSessionId(pid, out var id)
        ? id : throw new Win32Exception(Marshal.GetLastWin32Error());

    internal static int Foreground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
        return pid;
    }

    // Ein kompakter Windows-Schnappschuss statt eines .NET-Objekts mit
    // Threadinformationen für jeden Prozess auf dem PC.
    internal static List<int> Candidates(int front, List<int> ids)
    {
        // Nur den Speicher erneut nutzen. Die Prozessliste jedes Mal neu lesen.
        ids.Clear();
        const uint processesOnly = 2;
        using var snapshot = CreateToolhelp32Snapshot(processesOnly, 0);
        if (snapshot.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
        var row = new ProcessEntry { Size = (uint)Unsafe.SizeOf<ProcessEntry>() };
        bool hasRow = Process32FirstW(snapshot, ref row);
        while (hasRow)
        {
            ReadOnlySpan<ushort> buffer = row.FileName;
            var file = MemoryMarshal.Cast<ushort, char>(buffer);
            var end = file.IndexOf('\0');
            if (row.Id > 0 && (front == row.Id ||
                (end > 0 && Tuning.IsListed(Path.GetFileNameWithoutExtension(file[..end])))))
                ids.Add(row.Id);
            hasRow = Process32NextW(snapshot, ref row);
        }
        var error = Marshal.GetLastWin32Error();
        if (error != NoMoreFiles) throw new Win32Exception(error);
        return ids;
    }

    internal static Tuning.Candidate? Read(int pid, bool forRestore)
    {
        if (pid <= 0) return null;
        using var process = OpenProcess(Query, false, pid);
        if (!process.IsInvalid) return Inspect(process, pid, forRestore);
        // Nur eine nicht mehr gültige PID gilt als beendet. Bei unklaren
        // Lesefehlern behält der Wächter den Eintrag für die Rücknahme.
        var error = Marshal.GetLastWin32Error();
        if (error == InvalidParameter) return null;
        throw new Win32Exception(error);
    }

    private static Tuning.Candidate? Inspect(SafeProcessHandle process, int pid, bool forRestore)
    {
        // Fremde Handles können die PID nach dem Ende am Leben halten.
        // Der Prozess kann auch während der Pfad- oder Prioritätsabfrage enden.
        if (HasExited(process)) return null;
        try { return InspectRunning(process, pid, forRestore); }
        catch (Win32Exception) when (HasExited(process)) { return null; }
    }

    private static bool HasExited(SafeProcessHandle process) =>
        ExitConfirmed(GetExitCodeProcess(process, out var code), code);

    internal static bool ExitConfirmed(bool readable, uint code)
    {
        const uint stillActive = 259;
        return readable && code != stillActive;
    }

    private static Tuning.Candidate? InspectRunning(SafeProcessHandle process, int pid, bool forRestore)
    {
        if (Session == 0 || SessionOf(pid) != Session) return null;
        var path = ImagePath(process);
        var name = Path.GetFileNameWithoutExtension(path);
        var front = Foreground();
        var target = Tuning.Classify(name, front == pid, path, restore: true);
        if (target is null) return null;
        bool eligible = Tuning.Classify(name, front == pid, path, restore: false) == target &&
            (front > 0 || target != ProcessPriorityClass.BelowNormal);
        if (!forRestore && !eligible) return null;
        if (!GetProcessTimes(process, out var born, out _, out _, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        var priority = GetPriorityClass(process);
        if (priority == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new(pid, born, priority, target.Value, eligible);
    }

    internal static string ImagePath(SafeProcessHandle process)
    {
        for (int size = 512; size <= 32768; size *= 2)
        {
            var buffer = ArrayPool<char>.Shared.Rent(size);
            try
            {
                int count = size;
                if (QueryFullProcessImageNameW(process, 0, buffer, ref count))
                    return new string(buffer, 0, count);
                var error = Marshal.GetLastWin32Error();
                if (error != InsufficientBuffer) throw new Win32Exception(error);
            }
            finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
        }
        throw new Win32Exception(InsufficientBuffer);
    }

    internal static bool SetPriority(Tuning.Change change, bool restore)
    {
        using var process = OpenProcess(Query | SetInfo, false, change.Pid);
        if (process.IsInvalid)
        {
            var error = Marshal.GetLastWin32Error();
            if (error == InvalidParameter) return false;
            throw new Win32Exception(error);
        }
        try
        {
            var current = Inspect(process, change.Pid, restore);
            var expected = restore ? change.After : change.Before;
            if (current?.Born != change.Born || current.Target != change.After ||
                current.Priority != expected || GetPriorityClass(process) != expected) return false;
            var desired = restore ? change.Before : change.After;
            if (!SetPriorityClass(process, desired)) throw new Win32Exception(Marshal.GetLastWin32Error());
            var actual = GetPriorityClass(process);
            if (actual == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
            return actual == desired;
        }
        catch (Win32Exception) when (HasExited(process)) { return false; }
    }

    // PROCESSENTRY32W aus tlhelp32.h. Den Namenspuffer ohne Zeichenketten
    // im verwalteten Speicher durchsuchen und den Snapshot sofort freigeben.
    [InlineArray(260)]
    private struct FileBuffer { private ushort _first; }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessEntry
    {
        public uint Size, Usage;
        public int Id;
        public nuint Heap;
        public uint Module, Threads, Parent;
        public int BasePriority;
        public uint Flags;
        public FileBuffer FileName;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, int pid);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry row);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry row);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags,
        [Out] char[] buffer, ref int length);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ProcessIdToSessionId(int pid, out int session);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint rights, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created,
        out long ended, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ProcessPriorityClass GetPriorityClass(SafeProcessHandle process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetPriorityClass(SafeProcessHandle process, ProcessPriorityClass priority);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
}
