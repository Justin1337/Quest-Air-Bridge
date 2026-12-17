using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirBridge.Core;

public enum PowerPlanReason { Unknown, NoAcConfirmed, NoEligiblePlan, ChangedExternally, Failed }

/// <summary>Optionale, temporäre Einstellungen. Aufrufe im Wächter serialisieren.</summary>
public sealed class PerformanceTuning : IDisposable
{
    internal sealed record Plan(Guid Before, Guid After);
    internal sealed record Change(int Pid, long Born, ProcessPriorityClass Before, ProcessPriorityClass After);
    internal sealed record Journal(int Version, Plan? Power, Change[] Processes);
    internal sealed record Candidate(int Pid, long Born, ProcessPriorityClass Priority,
        ProcessPriorityClass Target, bool Eligible = true);
    internal interface ISystem
    {
        bool OnAc { get; }
        Guid Active { get; }
        Guid? SelectUltimate(Guid active);
        bool IsUltimate(Guid id);
        void SetPlan(Guid id);
        IEnumerable<int> Candidates();
        Candidate? Read(int pid, bool forRestore);
        // true erst nach dem Rücklesen des gewünschten Werts am selben Prozesshandle.
        bool SetPriority(Change change, bool restore);
        Journal? Load();
        void Save(Journal? journal);
    }

    private const int Limit = 64;
    // Nach einer Uhrkorrektur kann der echte Prozessstart vorübergehend in der Zukunft liegen.
    private static readonly long LastFileTime = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc).ToFileTimeUtc();
    private readonly ISystem _system;
    private readonly Dictionary<int, Change> _changes = [];
    private readonly HashSet<(int Pid, long Born)> _superseded = [];
    private Plan? _plan;
    private Guid? _selected;
    private bool _initialized, _picked, _unreadable, _unsaved;
    public int BoostedCount
    {
        get
        {
            int count = 0;
            foreach (var item in _changes.Values)
                if (item.After == ProcessPriorityClass.AboveNormal) count++;
            return count;
        }
    }
    public int LoweredCount => _changes.Count - BoostedCount;
    public bool UltimateActive { get; private set; }
    public PowerPlanReason PlanReason { get; private set; }
    public bool HadErrors { get; private set; }
    // Nach einer Rücknahme sind nur noch Wiederholungen des Rückbaus erlaubt.
    public bool Finished { get; private set; }
    public bool RestorePending => _unreadable || _unsaved || _plan != null || _changes.Count > 0;
    public static bool HasJournal => File.Exists(WindowsSystem.JournalFile);

    public PerformanceTuning() : this(false) { }
    public PerformanceTuning(bool desktop) : this(new WindowsSystem(desktop)) { }
    internal PerformanceTuning(ISystem system) => _system = system;

    // Kein Journalinhalt wird als Programmname oder Befehl ausgeführt.
    public void RestoreStale()
    {
        if (_initialized || Finished) return;
        _initialized = true;
        try
        {
            if (_system.Load() is not { } journal) return;
            if (!Valid(journal)) throw new InvalidDataException();
            _plan = journal.Power;
            foreach (var item in journal.Processes) _changes.Add(item.Pid, item);
            // Ein leeres Altjournal enthält nichts mehr zum Zurücknehmen.
            if (_changes.Count == 0 && _plan is null) _unsaved = true;
            RestoreAll();
            Finished = RestorePending;
        }
        catch { Finished = HadErrors = _unreadable = true; }
    }

    internal static bool Valid(Journal j) =>
        j.Version == 1 && j.Processes is { Length: <= Limit } &&
        (j.Power is not { } p || (p.Before != Guid.Empty && p.After != Guid.Empty && p.Before != p.After)) &&
        j.Processes.All(c => c is not null && c.Pid > 0 && c.Born > 0 &&
            c.Born <= LastFileTime &&
            c.Before == ProcessPriorityClass.Normal &&
            c.After is ProcessPriorityClass.AboveNormal or ProcessPriorityClass.BelowNormal) &&
        j.Processes.Select(c => c.Pid).Distinct().Count() == j.Processes.Length;

    private bool Persist()
    {
        try
        {
            _system.Save(_plan == null && _changes.Count == 0 ? null : new(1, _plan, [.. _changes.Values]));
            _unsaved = false;
            return true;
        }
        catch { _unsaved = HadErrors = true; return false; }
    }

    public void Refresh() => Refresh(null);

    public void Refresh(Func<bool>? stopRequested)
    {
        if (!_initialized) RestoreStale();
        if (Finished) return;
        try
        {
            if (!CheckStop(stopRequested)) ApplyChanges(stopRequested);
        }
        finally
        {
            if (Finished || _unsaved) Dispose();
        }
    }

    // Auch während einer langsamen Journalsicherung kann die App beendet werden.
    // Eine fehlgeschlagene Besitzerprüfung erlaubt keine neuen Änderungen.
    private bool CheckStop(Func<bool>? stopRequested)
    {
        try { if (stopRequested?.Invoke() != true) return false; }
        catch { HadErrors = true; }
        Finished = true;
        return true;
    }

    private void ApplyChanges(Func<bool>? stopRequested)
    {
        try { CheckPlan(stopRequested); }
        catch { HadErrors = true; UltimateActive = false; PlanReason = PowerPlanReason.Failed; }
        if (Finished || _unsaved) return;
        try
        {
            // Laufende Änderungen prüfen, auch wenn ein Spiel den Fokus verloren hat.
            CheckProcesses(restore: false);
            if (_unsaved || _changes.Count >= Limit) return;
            foreach (var pid in _system.Candidates())
            {
                if (_changes.Count >= Limit || _unsaved) break;
                if (_changes.ContainsKey(pid)) continue;
                try
                {
                    if (_system.Read(pid, false) is not { Priority: ProcessPriorityClass.Normal, Eligible: true } c ||
                        _superseded.Contains((pid, c.Born))) continue;
                    if (CheckStop(stopRequested)) return;
                    var item = new Change(pid, c.Born, c.Priority, c.Target);
                    _changes.Add(pid, item);
                    if (!Persist()) { _changes.Remove(pid); break; }
                    if (CheckStop(stopRequested))
                    {
                        // Nur vorgemerkt. Einen zwischenzeitlich fremd gewählten Wert nie zurücksetzen.
                        _changes.Remove(pid);
                        _unsaved = true;
                        return;
                    }
                    // Die Prozessinstanz und Priorität direkt vor dem Schreiben erneut prüfen.
                    if (!_system.SetPriority(item, restore: false))
                    {
                        // Ein Fokuswechsel vor dem Setzen ist kein manueller Eingriff.
                        // Eine fehlgeschlagene Rücklese bleibt bis zur Klärung im Journal.
                        var now = _system.Read(pid, true);
                        if (now?.Born == item.Born && now.Priority != item.Before)
                            _superseded.Add((pid, c.Born));
                        _changes.Remove(pid);
                        Persist();
                    }
                }
                catch
                {
                    HadErrors = true;
                    // Fehlende Rechte allein sind keine erfolgreiche Umstellung.
                    if (_changes.TryGetValue(pid, out var item)) CheckProcess(item, restore: false);
                }
            }
        }
        catch { HadErrors = true; }
    }

    private void CheckPlan(Func<bool>? stopRequested)
    {
        // Ohne gewählten Plan und ohne offene Rücknahme gibt es bis zum
        // nächsten Einschalten keine weitere Entscheidung zum Energieplan.
        if (_picked && _selected is null && _plan is null) return;
        // Eine ausstehende Rücknahme auch dann wiederholen, wenn der PC
        // inzwischen wieder am Netz hängt.
        if ((_selected is null && _plan is not null) || !_system.OnAc)
        {
            _picked = true;
            _selected = null;
            UltimateActive = false;
            RestorePower();
            PlanReason = _plan is null ? PowerPlanReason.NoAcConfirmed : PowerPlanReason.Failed;
            return;
        }
        var active = _system.Active;
        if (!_picked)
        {
            _picked = true;
            _selected = _system.SelectUltimate(active);
            if (_selected is not Guid target)
            {
                PlanReason = PowerPlanReason.NoEligiblePlan;
                return;
            }
            if (target != active)
            {
                if (CheckStop(stopRequested) || ChangePlanOnce(active, target, stopRequested) is not Guid observed) return;
                active = observed;
            }
        }
        UltimateActive = active == _selected;
        if (UltimateActive) { PlanReason = PowerPlanReason.Unknown; return; }

        // Von außen gewählte Pläne auch beim späteren Stopp beibehalten.
        if (PlanReason != PowerPlanReason.Failed || _plan?.Before != active)
            PlanReason = PowerPlanReason.ChangedExternally;
        _selected = null;
        ForgetPlan();
    }

    private Guid? ChangePlanOnce(Guid before, Guid target, Func<bool>? stopRequested)
    {
        _plan = new(before, target);
        if (!Persist()) { _plan = null; PlanReason = PowerPlanReason.Failed; return null; }
        bool submitted = false;
        try
        {
            if (CheckStop(stopRequested)) return null;
            if (!_system.OnAc)
            {
                _selected = null;
                PlanReason = PowerPlanReason.NoAcConfirmed;
                return null;
            }
            var current = _system.Active;
            if (current != before) return current;
            if (CheckStop(stopRequested)) return null;
            submitted = true;
            _system.SetPlan(target);
            current = _system.Active;
            if (current == before) { HadErrors = true; PlanReason = PowerPlanReason.Failed; }
            return current;
        }
        catch when (!submitted)
        {
            _selected = null;
            throw;
        }
        finally
        {
            // Auch wenn jemand inzwischen genau den Zielplan gewählt hat,
            // gehört dieser Plan ohne eigenen Schreibversuch nicht der App.
            if (!submitted) ForgetPlan();
        }
    }

    private void ForgetPlan()
    {
        if (_plan is null) return;
        _plan = null;
        Persist();
    }

    private void CheckProcesses(bool restore)
    {
        if (_changes.Count == 0) return;
        // CheckProcess kann Einträge entfernen. Nur die höchstens 64 IDs
        // zwischenspeichern, ohne bei jedem Durchlauf ein Array anzulegen.
        Span<int> ids = stackalloc int[_changes.Count];
        int index = 0;
        foreach (var pid in _changes.Keys) ids[index++] = pid;
        foreach (var pid in ids)
        {
            CheckProcess(_changes[pid], restore);
            if (!restore && _unsaved) return;
        }
    }

    private void CheckProcess(Change item, bool restore)
    {
        try
        {
            var current = _system.Read(item.Pid, true);
            if (current?.Born == item.Born && current.Target == item.After && current.Priority == item.After)
            {
                // Den Fokuswechsel bei Spielen und Web-Oberflächen beachten.
                // Der nächste passende Fokus darf sie wieder berücksichtigen.
                if (!restore && current.Eligible) return;
                if (!ReleasePriority(item, stopping: restore)) { HadErrors = true; return; }
            }
            else if (!restore && current?.Born == item.Born)
                _superseded.Add((item.Pid, item.Born));
            _changes.Remove(item.Pid);
            // Nur veraltete Prozessinstanzen zusammen bereinigen. Lebende
            // sofort austragen, bevor der Benutzer denselben Wert neu wählt.
            if (restore && current?.Born != item.Born) _unsaved = true;
            else Persist();
        }
        catch { HadErrors = true; }
    }

    private bool ReleasePriority(Change item, bool stopping)
    {
        bool restored = _system.SetPriority(item, restore: true);
        // Beim Beenden genügt die Bestätigung am ursprünglichen Prozesshandle.
        if (stopping && restored) return true;
        Candidate? after;
        try { after = _system.Read(item.Pid, true); }
        catch when (restored)
        {
            // Ein späterer Lesefehler macht eine bestätigte Rücknahme nicht wieder offen.
            HadErrors = true;
            return true;
        }
        if (after?.Born != item.Born) return true;
        if (!restored && after.Priority == item.After) return false;
        // Auch der frühere Zielwert kann nach der Rücknahme erneut von außen gewählt werden.
        if (!stopping && (!restored || after.Priority != item.Before))
            _superseded.Add((item.Pid, item.Born));
        return true;
    }

    private void RestorePower()
    {
        if (_plan is not { } old) return;
        if (_system.Active == old.After)
        {
            // Ein inzwischen veränderter Plan sperrt nur die Planrücknahme.
            if (!_system.IsUltimate(old.After)) { HadErrors = true; return; }
            // Die Prüfung der Planeigenschaften kann einen Wechsel überbrücken.
            if (_system.Active == old.After)
            {
                _system.SetPlan(old.Before);
                if (_system.Active == old.After) { HadErrors = true; return; }
            }
        }
        ForgetPlan();
    }

    private void RestoreAll()
    {
        CheckProcesses(restore: true);
        try { RestorePower(); }
        catch { HadErrors = true; }
        if (_unsaved) Persist();
    }

    public void Dispose()
    {
        Finished = true;
        UltimateActive = false;
        if (_initialized && !_unreadable) RestoreAll();
    }

    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "vrserver", "vrcompositor", "OVRServer_x64", "VirtualDesktop.Streamer", "steam", "ALVR Dashboard"
    };

    // Nur Web-Oberflächen bzw. Updater. Keine Treiber, Audio-, System- oder Schutzdienste.
    private static readonly HashSet<string> Background = new(StringComparer.OrdinalIgnoreCase)
    {
        "steamwebhelper", "OneDriveStandaloneUpdater", "EpicWebHelper"
    };

    private static readonly HashSet<string> DesktopHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "MrBackgroundHost", "RemoteDesktopCompanion", "VirtualDesktop.Streamer"
    };

    internal static bool IsListed(ReadOnlySpan<char> name, bool desktop = false) => desktop
        ? DesktopHosts.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name)
        : Hosts.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name) ||
          Background.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);

    // Beim Arbeiten reicht der Dateiname nicht. Nur die bekannten Installationsorte
    // zulassen, beim Store-Paket darf sich ausschließlich die Version ändern.
    private static readonly string ProgramFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static bool DesktopHost(string name, string? path)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (path is null || ProgramFiles.Length == 0 || !DesktopHosts.Contains(name) ||
            !path.StartsWith(ProgramFiles, comparison)) return false;
        var relative = path.AsSpan(ProgramFiles.Length);
        if (name.Equals("RemoteDesktopCompanion", comparison))
            return relative.Equals(@"\Meta Horizon\Support\oculus-remote-desktop\RemoteDesktopCompanion.exe", comparison);
        if (name.Equals("VirtualDesktop.Streamer", comparison))
            return relative.Equals(@"\Virtual Desktop Streamer\VirtualDesktop.Streamer.exe", comparison);

        const string prefix = @"\WindowsApps\Microsoft.MixedRealityLink_";
        const string suffix = @"_x64__8wekyb3d8bbwe\Platform\MrBackgroundHost.exe";
        if (relative.Length <= prefix.Length + suffix.Length || !relative.StartsWith(prefix, comparison) ||
            !relative.EndsWith(suffix, comparison)) return false;
        var digits = relative[prefix.Length..^suffix.Length];
        return Version.TryParse(digits, out var version) && version.Revision >= 0 &&
            version.Major <= ushort.MaxValue && version.Minor <= ushort.MaxValue &&
            version.Build <= ushort.MaxValue && version.Revision <= ushort.MaxValue &&
            digits.SequenceEqual(version.ToString());
    }

    internal static ProcessPriorityClass? Classify(string name, bool front, string? path, bool restore,
        bool desktop = false)
    {
        // Ein Altjournal kann aus beiden Profilen stammen. Neue Änderungen
        // im Arbeitsprofil betreffen nur die Desktop-Übertragung, nie Spiele.
        if (desktop && !restore)
            return DesktopHost(name, path) ? ProcessPriorityClass.AboveNormal : null;
        if (Hosts.Contains(name)) return ProcessPriorityClass.AboveNormal;
        if (restore && DesktopHost(name, path)) return ProcessPriorityClass.AboveNormal;
        if (Background.Contains(name)) return !front || restore ? ProcessPriorityClass.BelowNormal : null;
        if ((front || restore) && path is not null &&
            path.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("setup", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("unins", StringComparison.OrdinalIgnoreCase) &&
            !name.Contains("crash", StringComparison.OrdinalIgnoreCase))
            return ProcessPriorityClass.AboveNormal;
        return null;
    }

    // Beim Zurücksetzen zählt die ursprüngliche Zuordnung auch dann,
    // wenn sich Fokus oder Profil seit dem Schreiben geändert haben.
    internal static ProcessPriorityClass? SelectPriority(string path, int pid, int front, bool forRestore,
        bool desktop, out bool eligible)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        var active = Classify(name, front == pid, path, restore: false, desktop);
        eligible = active.HasValue && (front > 0 || active != ProcessPriorityClass.BelowNormal);
        if (eligible) return active;
        return forRestore ? Classify(name, front == pid, path, restore: true) : null;
    }

    private sealed class WindowsSystem(bool desktop) : ISystem
    {
        private static readonly Guid Ultimate = new("e9a42b02-d5df-448d-aa00-03f14749eb61");
        private static readonly Guid Processor = new("54533251-82be-4824-96c1-47b60b740d00");
        private static readonly Guid MaxCpu = new("bc5038f7-23e0-4960-96da-33abaf5935ec");

        public bool OnAc => GetSystemPowerStatus(out var power) && power.Ac == 1;
        public Guid Active
        {
            get
            {
                var error = PowerGetActiveScheme(0, out var ptr);
                if (error != 0 || ptr == 0) throw new Win32Exception((int)error);
                try { return Marshal.PtrToStructure<Guid>(ptr); }
                finally { LocalFree(ptr); }
            }
        }

        public Guid? SelectUltimate(Guid active)
        {
            // Mehrere gleichnamige Kopien sind möglich. Vorhandenen aktiven
            // Plan bevorzugen, sonst über die GUID reproduzierbar auswählen.
            if (IsUltimate(active)) return active;
            var ids = new SortedSet<Guid>();
            for (uint i = 0; i < 1024; i++)
            {
                uint size = 16;
                var error = PowerEnumerate(0, 0, 0, 16, i, out var id, ref size); // ACCESS_SCHEME
                if (error == 259) break;
                if (error != 0 || size != 16) throw new Win32Exception((int)error);
                if (id != Guid.Empty) ids.Add(id);
            }
            if (ids.Contains(Ultimate) && IsUltimate(Ultimate)) return Ultimate;
            foreach (var id in ids) if (IsUltimate(id)) return id;
            return null;
        }

        public bool IsUltimate(Guid id)
        {
            if (PowerReadACValueIndex(0, in id, in Processor, in MaxCpu, out var percent) != 0 || percent != 100)
                return false;
            if (id == Ultimate) return true;
            var buffer = new byte[1024];
            uint size = (uint)buffer.Length;
            if (PowerReadFriendlyName(0, in id, 0, 0, buffer, ref size) != 0 || size > buffer.Length)
                return false;
            var name = Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0').Trim();
            return name.Equals("Ultimative Leistung", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("Ultimate Performance", StringComparison.OrdinalIgnoreCase);
        }

        public void SetPlan(Guid id)
        {
            var error = PowerSetActiveScheme(0, in id);
            if (error != 0) throw new Win32Exception((int)error);
        }

        private readonly List<int> _candidates = new(16);
        public IEnumerable<int> Candidates() =>
            PerformanceProcesses.Candidates(desktop ? 0 : PerformanceProcesses.Foreground(), _candidates, desktop);
        public Candidate? Read(int pid, bool forRestore) => PerformanceProcesses.Read(pid, forRestore, desktop);
        public bool SetPriority(Change change, bool restore) => PerformanceProcesses.SetPriority(change, restore, desktop);

        internal static readonly string JournalFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QuestAirBridge", "performance-restore.json");

        private static void CheckLocation()
        {
            var parent = Path.GetDirectoryName(JournalFile)!;
            if ((Directory.Exists(parent) && File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint)) ||
                (File.Exists(JournalFile) && File.GetAttributes(JournalFile).HasFlag(FileAttributes.ReparsePoint)))
                throw new IOException();
        }

        public Journal? Load()
        {
            CheckLocation();
            if (!File.Exists(JournalFile)) return null;
            using var stream = File.OpenRead(JournalFile);
            if (stream.Length is < 2 or > 32768) throw new InvalidDataException();
            return JsonSerializer.Deserialize<Journal>(stream, new JsonSerializerOptions
            {
                MaxDepth = 5, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                AllowDuplicateProperties = false
            }) ?? throw new InvalidDataException();
        }

        public void Save(Journal? journal)
        {
            CheckLocation();
            if (journal is null) { File.Delete(JournalFile); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(JournalFile)!);
            var temp = JournalFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    JsonSerializer.Serialize(stream, journal);
                    stream.Flush(true);
                }
                File.Move(temp, JournalFile, overwrite: true);
                created = false;
            }
            finally { if (created) File.Delete(temp); }
        }

        [StructLayout(LayoutKind.Sequential, Size = 12)]
        private struct PowerStatus { public byte Ac; }
        [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
        [DllImport("kernel32.dll")] private static extern nint LocalFree(nint ptr);
        [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(nint root, out nint ptr);
        [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(nint root, in Guid id);
        [DllImport("powrprof.dll")] private static extern uint PowerEnumerate(nint root, nint plan, nint group,
            uint type, uint index, out Guid scheme, ref uint length);
        [DllImport("powrprof.dll")] private static extern uint PowerReadFriendlyName(nint root, in Guid scheme,
            nint group, nint setting, [Out] byte[] value, ref uint length);
        [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(nint root, in Guid scheme,
            in Guid group, in Guid setting, out uint value);
    }
}
