using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using AirBridge.Core;
using Microsoft.Win32;

namespace AirBridge.App;

public partial class MainWindow
{
    private bool _driverBusy;
    private string DriverTitle => T("DWA-F18-Treiber", "DWA-F18 driver");
    private bool CanShowDriverUi => IsVisible && !_closeRequested && !_allowClose &&
        !_suspended && !_checkAfterResume && !Dispatcher.HasShutdownStarted;

    private void UpdateDriverControls()
    {
        bool idle = !_driverBusy && !_busy && !_suspended && !_checkAfterResume &&
            !_closeRequested && !_stopping && _startCancellation == null;
        DriverInstallButton.IsEnabled = DriverRollbackButton.IsEnabled = idle &&
            _lastStatus is { CanStop: false, WifiActive: false } && !IsPendingState(_lastStatus.State) &&
            !NeedsManualHotspotCheck(_lastStatus.State);
        DriverSourceButton.IsEnabled = !_driverBusy;
    }

    private async void ChangeDriver_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { IsEnabled: true } button || _driverBusy || _busy || !CanShowDriverUi) return;
        bool rollback = button == DriverRollbackButton;
        int cycle = _wakeCycle;
        _busy = _driverBusy = true;
        HidePassword();
        UpdateControls();
        button.SetResourceReference(ContentControl.ContentProperty, "UiDriverChecking");
        bool refresh = false;
        string? download = null;
        try
        {
            var check = await Task.Run(() => DriverInstallation.Check(rollback));
            if (!CanShowDriverUi || cycle != _wakeCycle) return;
            if (check.Plan is not { } plan)
            {
                DriverMessage(check.RecoveryUnavailable
                    ? T("Die Rücksetzdaten dieser DWA-F18 lassen sich nicht prüfen. Es wurde nichts geändert. Prüfe die Sicherung unter %ProgramFiles%\\Quest Air Bridge Driver Recovery.",
                        "The restore point for this DWA-F18 could not be verified. No changes were made. Check the backup in %ProgramFiles%\\Quest Air Bridge Driver Recovery.")
                    : DriverReason(check.Current, rollback));
                return;
            }

            var blocked = await Task.Run(() => DriverInstallation.CheckHotspot(plan));
            if (!CanShowDriverUi || cycle != _wakeCycle) return;
            if (blocked is { } reason)
            {
                DriverMessage(DriverOutcome(reason, plan.Rollback), true);
                return;
            }
            string? source = null;
            if (!plan.Rollback)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                var store = Path.Combine(Environment.SystemDirectory, "DriverStore", "FileRepository");
                source = await Task.Run(() => FindLocalDriverAsync(AppContext.BaseDirectory, store, limit.Token));
                if (!CanShowDriverUi || cycle != _wakeCycle) return;
                if (source == null)
                {
                    var choice = MessageBox.Show(this, T(
                        "Das geprüfte Paket ist lokal nicht vorhanden.\n\nJa – Ordner mit netrtwlanufb.inf auswählen\nNein – im eigenen GitHub-Projekt nachsehen und das Paket falls verfügbar herunterladen (ca. 13 MB)\nAbbrechen – nichts ändern",
                        "The verified package is missing locally.\n\nYes – select the folder containing netrtwlanufb.inf\nNo – check this project's GitHub repository and download the package if available (about 13 MB)\nCancel – make no changes"),
                        DriverTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                    if (choice == MessageBoxResult.Yes) source = PickDriverFolder();
                    else if (choice == MessageBoxResult.No)
                    {
                        if (!ConfirmDriver(T("Bei Justin1337/Quest-Air-Bridge nach Realtek 1.27.831.2023 suchen und das Paket herunterladen?",
                            "Check Justin1337/Quest-Air-Bridge for Realtek 1.27.831.2023 and download the package?"))) return;
                        button.SetResourceReference(ContentControl.ContentProperty, "UiDriverDownloading");
                        download = source = await Task.Run(() => DriverSource.DownloadAsync(Path.GetTempPath(), limit.Token));
                    }
                    if (source == null) return;
                    if (!await Task.Run(() => DriverSource.IsVerifiedAsync(source, limit.Token)))
                        throw new InvalidDataException();
                }
            }

            if (!CanShowDriverUi || cycle != _wakeCycle || !ConfirmDriver(DriverQuestion(plan))) return;
            if (!CanShowDriverUi || cycle != _wakeCycle) return;
            button.SetResourceReference(ContentControl.ContentProperty, "UiDriverApplying");
            var result = await Task.Run(() => DriverInstallation.ApplyAsync(plan, source, CancellationToken.None));
            refresh = result is not (DriverResult.Canceled or DriverResult.InvalidHelper or DriverResult.StillRunning);
            if (CanShowDriverUi && cycle == _wakeCycle)
                DriverMessage(DriverOutcome(result, plan.Rollback), result is not (DriverResult.Completed or DriverResult.Canceled));
        }
        catch (Exception ex)
        {
            if (CanShowDriverUi) DriverMessage(ex switch
            {
                FileNotFoundException => T("Das Paket ist im Projekt nicht vollständig verfügbar. Wähle eine lokale Kopie oder prüfe die optionalen Windows-Updates.",
                    "The project has no complete package. Select a local copy or check optional Windows updates."),
                InvalidDataException => InvalidDriverFolder,
                OperationCanceledException => T("Zeitlimit erreicht. Bitte erneut versuchen.", "Timed out. Please try again."),
                HttpRequestException => T("Download fehlgeschlagen. Prüfe deine Verbindung.", "Download failed. Check your connection."),
                _ => T("Treiberprüfung fehlgeschlagen. Prüfe den Ordner und die Zugriffsrechte.",
                    "Driver check failed. Check the folder and permissions.")
            }, true);
        }
        finally
        {
            if (download != null) DriverSource.RemoveDownload(download);
            button.SetResourceReference(ContentControl.ContentProperty,
                button == MissingDriverButton ? "UiCheckDriver" : button == DriverRollbackButton ? "UiRollbackDriver" : "UiInstallDriver");
            _busy = _driverBusy = false;
            UpdateControls();
            if (_checkAfterResume) await CheckAfterResumeAsync();
            else if (_closeRequested && !_suspended) await ContinueCloseAsync();
            else if (refresh && !_suspended) await RunAsync(_bridge.DiagnoseAsync, T("Geräte werden geprüft …", "Checking devices …"));
        }
    }

    internal string DriverReason(DriverInfo current, bool rollback)
    {
        if (current.State == DriverState.Absent) return T("Stecke die DWA-F18 ein.", "Connect your DWA-F18.");
        if (current.State == DriverState.Multiple) return T("Schließe nur eine DWA-F18 an.", "Connect only one DWA-F18.");
        if (current.State == DriverState.Disabled)
            return T("Aktiviere die DWA-F18 im Geräte-Manager.", "Enable the DWA-F18 in Device Manager.");
        if (rollback) return T("Für diese DWA-F18 und die aktuelle Treiberversion gibt es keinen passenden Rücksetzpunkt.",
            "No matching restore point for this DWA-F18 and its current driver version.");
        if (current.State == DriverState.Ready && current.Installed >= DriverSource.Version)
            return T($"Installiert ist {current.Installed}. Das Projekt bietet {DriverSource.Version} an. Kein Update nötig.",
                $"Installed version {current.Installed}. Project version {DriverSource.Version}. No update needed.");
        return T("Gerät oder Treiberversion nicht eindeutig. Prüfe den Geräte-Manager. Es wurde nichts geändert.",
            "Device or driver version unclear. Check Device Manager. No changes were made.");
    }

    internal string DriverQuestion(DriverPlan plan)
    {
        if (plan is { Rollback: true, Current.State: DriverState.Missing, Previous: not null })
            return T($"Nach dem Update fehlt der DWA-F18 der Treiber (Code 28). Die Sicherung bleibt erhalten.\n\nVersion {plan.Previous} wiederherstellen? Windows fragt nach Administratorrechten.",
                $"The DWA-F18 has no driver after the update (Code 28). Your backup will be kept.\n\nRestore version {plan.Previous}? Windows will request administrator approval.");
        if (plan.Rollback && plan.Previous == null)
            return T("Vor der Installation hatte diese DWA-F18 keinen Treiber. Zuordnung aufheben und Geräteeinstellungen zurücksetzen?\n\nDas Paket bleibt in Windows und kann erneut zugeordnet werden.",
                "This DWA-F18 previously had no driver. Remove the driver association and reset device settings?\n\nWindows keeps the package and may assign it again.");
        var from = plan.Current.Installed?.ToString() ?? T("kein Treiber", "no driver");
        var to = plan.Rollback ? plan.Previous : DriverSource.Version;
        var action = plan.Rollback ? T("Gesicherte Version wiederherstellen?", "Restore the backup version?")
            : plan.Current.Installed == null ? T("Treiber installieren?", "Install the driver?")
            : T("Bisherigen Treiber sichern und Update installieren?", "Back up the current driver and install the update?");
        return $"D-Link DWA-F18\n{from} → {to}\n\n{action}\n\n" +
            T("Windows fragt nach Administratorrechten. Die WLAN-Verbindung der DWA-F18 kann unterbrochen werden.",
                "Windows will request administrator approval. The DWA-F18 connection may be interrupted.");
    }

    private string DriverOutcome(DriverResult result, bool rollback) => result switch
    {
        DriverResult.Completed => rollback ? T("Vorheriger Zustand bestätigt.", "Previous driver state confirmed.")
            : T("Treiber installiert und Gerät gestartet.", "Driver installed and device started."),
        DriverResult.Reboot => T("Windows benötigt einen Neustart. Speichere deine Arbeit und starte den PC selbst neu.",
            "Windows requires a restart. Save your work and restart your PC when ready."),
        DriverResult.Changed => T("Gerät oder Version hat sich geändert. Bitte erneut prüfen.", "Device or version changed. Check again."),
        DriverResult.InUse => T("Trenne eine laufende DWA-F18-Verbindung und warte andere Installationen ab.",
            "Disconnect the DWA-F18 network and wait for any other installation to finish."),
        DriverResult.HotspotActive => T("Beende zuerst den aktiven Hotspot oder die Wi-Fi-Direct-Verbindung.",
            "Stop the active hotspot or Wi-Fi Direct connection first."),
        DriverResult.HotspotUnknown => T("Windows konnte den Hotspot-Status nicht lesen. Prüfe den mobilen Hotspot und versuche es erneut.",
            "Windows could not read the hotspot status. Check Mobile hotspot and try again."),
        DriverResult.NoBackup => T("Sicherung fehlgeschlagen oder beschädigt. Kein Treiberwechsel.",
            "Backup failed or is damaged. No driver change."),
        DriverResult.Canceled => T("Abgebrochen.", "Canceled."),
        DriverResult.StillRunning => T("Windows arbeitet möglicherweise noch. Warte den Abschluss ab, bevor du den Vorgang erneut startest.",
            "Windows may still be working. Wait for it to finish before trying again."),
        DriverResult.InvalidHelper => T("Installationshelfer fehlt oder ist verändert. Repariere die App über das Setup.",
            "Installation helper missing or changed. Repair the app using Setup."),
        _ => T("Zustand nicht bestätigt. Prüfe den Geräte-Manager und bei Bedarf „Zurücksetzen …“. Sicherungen findest du unter %ProgramFiles%\\Quest Air Bridge Driver Recovery.",
            "State unconfirmed. Check Device Manager and use “Roll back …” if needed. Backups are in %ProgramFiles%\\Quest Air Bridge Driver Recovery.")
    };

    private bool ConfirmDriver(string text) => MessageBox.Show(this, text, DriverTitle, MessageBoxButton.YesNo,
        MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void DriverMessage(string text, bool warning = false) => MessageBox.Show(this, text, DriverTitle,
        MessageBoxButton.OK, warning ? MessageBoxImage.Warning : MessageBoxImage.Information);

    private string InvalidDriverFolder => T("Wähle den Ordner mit genau den zehn unveränderten Dateien von Realtek 1.27.831.2023.",
        "Select the folder containing exactly the ten original Realtek 1.27.831.2023 files.");

    private string? PickDriverFolder()
    {
        var picker = new OpenFolderDialog { Title = T("Ordner mit netrtwlanufb.inf auswählen", "Select the folder containing netrtwlanufb.inf") };
        return picker.ShowDialog(this) == true && CanShowDriverUi ? picker.FolderName : null;
    }

    private async void DriverSource_Click(object sender, RoutedEventArgs e)
    {
        if (_driverBusy || !CanShowDriverUi) return;
        _driverBusy = true;
        UpdateDriverControls();
        try
        {
            var folder = PickDriverFolder();
            if (folder == null) return;
            DriverSourceButton.SetResourceReference(ContentControl.ContentProperty, "UiDriverChecking");
            bool ok = await Task.Run(() => DriverSource.IsVerifiedAsync(folder, CancellationToken.None));
            if (CanShowDriverUi)
                DriverMessage(ok ? T("Alle zehn Dateien stimmen mit Realtek 1.27.831.2023 überein.",
                    "All ten files match Realtek 1.27.831.2023.") : InvalidDriverFolder, !ok);
        }
        catch (Exception) { if (CanShowDriverUi) DriverMessage(InvalidDriverFolder, true); }
        finally
        {
            _driverBusy = false;
            DriverSourceButton.SetResourceReference(ContentControl.ContentProperty, "UiDriverSource");
            UpdateDriverControls();
        }
    }

    // Nur nach einem Klick suchen. Ein Ordnername allein bestätigt keine Treiberversion.
    internal static async Task<string?> FindLocalDriverAsync(string baseDir, string driverStore, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var local = Path.Combine(baseDir, "drivers", DriverSource.PackageFolder);
        if (await DriverSource.IsVerifiedAsync(local, token).ConfigureAwait(false)) return local;
        try
        {
            var options = new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.ReparsePoint,
                MatchCasing = MatchCasing.CaseInsensitive,
                IgnoreInaccessible = true
            };
            foreach (var folder in Directory.EnumerateDirectories(driverStore, "netrtwlanufb.inf_amd64_*", options))
            {
                token.ThrowIfCancellationRequested();
                if (await DriverSource.IsVerifiedAsync(folder, token).ConfigureAwait(false)) return folder;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Der Treiberspeicher kann auf diesem PC fehlen oder gesperrt sein.
        }
        token.ThrowIfCancellationRequested();
        return null;
    }
}
