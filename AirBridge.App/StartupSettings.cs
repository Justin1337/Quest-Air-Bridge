using Microsoft.Win32;
using System.IO;

namespace AirBridge.App;

internal sealed class StartupSettings
{
    private const string Normal = "--autostart";
    private const string Hidden = "--autostart-minimized";
    private readonly IStore _store;
    private readonly Func<string?> _executable;
    private bool _observed;
    private string? _lastCommand;

    internal interface IStore
    {
        string? ReadCommand();
        bool? ReadMinimized();
        void WriteMinimized(bool minimized);
        void ReplaceCommand(string? expected, string? next);
    }

    internal StartupSettings() : this(new UserRegistry(), () =>
    {
        var path = Environment.ProcessPath;
        return File.Exists(path) ? path : null;
    }) { }

    internal StartupSettings(IStore store, Func<string?> executable)
    {
        _store = store;
        _executable = executable;
    }

    internal enum Launch { Interactive, Auto, AutoMinimized, ManualStartRequired }

    // Nur ein Autostart darf ein bereits minimiertes Fenster verborgen lassen.
    internal static Launch LaunchMode(string[] args, Func<bool> isElevated) => args switch
    {
        [Hidden] => Launch.AutoMinimized,
        [Normal] => Launch.Auto,
        ["--after-setup"] when isElevated() => Launch.ManualStartRequired,
        _ => Launch.Interactive
    };

    internal (bool Enabled, bool Minimized) Read()
    {
        var command = _store.ReadCommand();
        bool minimized = command is null ? _store.ReadMinimized() ?? false : Parse(command);
        _lastCommand = command;
        _observed = true;
        return (command is not null, minimized);
    }

    // Nur ein ausdrücklicher Klick darf die Registrierung ändern. Ein extern
    // entfernter Eintrag wird beim Wechsel der Fensteroption nicht neu angelegt.
    internal void Save(bool enabled, bool minimized)
    {
        var current = _store.ReadCommand();
        if (_observed && current != _lastCommand) throw new InvalidOperationException();
        if (current is not null) _ = Parse(current);
        var next = enabled ? Prefix() + (minimized ? Hidden : Normal) : null;
        // Windows unterstützt für die Run-Befehlszeile höchstens 260 Zeichen.
        if (next is { Length: > 260 }) throw new InvalidOperationException();
        if (_store.ReadMinimized() != minimized) _store.WriteMinimized(minimized);
        if (current != next) _store.ReplaceCommand(current, next);
        _lastCommand = next;
        _observed = true;
    }

    private string Prefix()
    {
        var path = _executable();
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
            path.IndexOfAny(['"', '\r', '\n', '\0']) >= 0 ||
            !string.Equals(Path.GetFileName(path), "AirBridge.Quest3.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException();
        return $"\"{path}\" ";
    }

    private bool Parse(string command)
    {
        var prefix = Prefix();
        if (!command.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException();
        return command[prefix.Length..] switch
        {
            Normal => false,
            Hidden => true,
            _ => throw new InvalidOperationException()
        };
    }

    private sealed class UserRegistry : IStore
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "QuestAirBridge";
        private const string SettingsKey = @"Software\QuestAirBridge";
        private const string Preference = "StartupMinimized";

        private static object? ReadValue(RegistryKey? key, string name, RegistryValueKind kind)
        {
            if (key is null || !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
            if (key.GetValueKind(name) != kind) throw new InvalidOperationException();
            return key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)
                ?? throw new InvalidOperationException();
        }

        public string? ReadCommand()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return (string?)ReadValue(key, RunName, RegistryValueKind.String);
        }

        public bool? ReadMinimized()
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
            return ReadValue(key, Preference, RegistryValueKind.DWord) switch
            {
                null => null,
                0 => false,
                1 => true,
                _ => throw new InvalidOperationException()
            };
        }

        public void WriteMinimized(bool minimized)
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            key.SetValue(Preference, minimized ? 1 : 0, RegistryValueKind.DWord);
        }

        public void ReplaceCommand(string? expected, string? next)
        {
            using var key = expected is null ? Registry.CurrentUser.CreateSubKey(RunKey)
                : Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            // Am schreibbaren Schlüssel noch einmal prüfen, bevor wir genau
            // den eigenen Wert setzen oder entfernen.
            if (key is null || (string?)ReadValue(key, RunName, RegistryValueKind.String) != expected)
                throw new InvalidOperationException();
            if (next is null) key.DeleteValue(RunName);
            else key.SetValue(RunName, next, RegistryValueKind.String);
        }
    }
}
