# D-Link DWA-F18 · Treiber / Driver

[Deutsch](#deutsch) · [English](#english) · [SHA-256](#sha-256)

## Deutsch

Das [Windows-Setup](../README.md#installation) enthält den Installationshelfer. Der Realtek-Treiber wird separat benötigt. Das Setup selbst wechselt keinen Treiber.

### Treiber aus der App installieren

1. Stoppe eine laufende Air Bridge und schließe genau eine DWA-F18 an.
2. Öffne **☰ → Hilfe & Details**. Wähle im Abschnitt **Treiberhilfe** die Schaltfläche **Treiber installieren …**.
3. Die App prüft die Hardware-ID `USB\VID_2001&PID_3323`, den Gerätestatus und die Treiberversion. Sie bietet Realtek `1.27.831.2023` an, wenn der Treiber fehlt ([Windows-Code 28](https://learn.microsoft.com/de-de/windows-hardware/drivers/install/cm-prob-failed-install)) oder eine ältere Version installiert ist. Bei gleicher, neuerer oder unklarer Version, einem deaktivierten Gerät, anderen Gerätefehlern oder laufender Sitzung bleibt alles unverändert.
4. Die App sucht das Paket zuerst unter `drivers\DWA-F18-1.27.831.2023` im App-Ordner und dann im Windows-Treiberspeicher. Wenn sie es dort nicht findet, kannst du einen lokalen Ordner mit `netrtwlanufb.inf` auswählen oder dem [GitHub-Abruf](#paketquellen) zustimmen.
5. Bestätige die Installation in der App und anschließend die Windows-Administratorabfrage für `AirBridge.DriverInstall.exe`. Dieser separate Helfer prüft die [SHA-256-Prüfsummen](#sha-256) aller zehn Dateien und übergibt `netrtwlanufb.inf` für die genannte Hardware-ID an [Windows](https://learn.microsoft.com/de-de/windows/win32/api/newdev/nf-newdev-updatedriverforplugandplaydevicesw). Er erzwingt keinen Treiberwechsel und startet den PC nicht neu.
6. Falls Windows einen Neustart verlangt, speichere deine Arbeit und starte den PC selbst neu. Wähle danach in der App **Erneut prüfen**.

### Treiber zurücksetzen

Vor einem Update exportiert die App mit [PnPUtil](https://learn.microsoft.com/de-de/windows-hardware/drivers/devtest/pnputil-command-syntax#export-driver) die aktuell zugewiesene OEM-INF und die zugehörigen Treiberdateien in einen eigenen Ordner unter `%ProgramFiles%\Quest Air Bridge Driver Recovery`. Schlägt die Sicherung fehl, entfällt das Update. Die Sicherung bleibt nach der Deinstallation erhalten.

Die App legt den Rücksetzpunkt an, bevor sie Windows mit der Installation beauftragt. Sie setzt den Treiber nur auf deinen Wunsch zurück. Stoppe die Air Bridge, schließe dieselbe DWA-F18 an und wähle **☰ → Treiberhilfe → Zurücksetzen …**. Bestätige die Rücknahme in der App und die Windows-Administratorabfrage.

- **Nach einem Update** kannst du den gesicherten Treiber wiederherstellen, auch wenn die DWA-F18 mit Version `1.27.831.2023` nicht startet oder Windows diese Version erst später zuweist.
- **Nach einem abgebrochenen Update** hat die Wiederherstellung Vorrang vor einer Neuinstallation, wenn Windows für dieselbe DWA-F18 Code 28 meldet und ihr eindeutig kein Treiber zugewiesen ist.
- **Bei beschädigten Rücksetzdaten** lässt du die Sicherung unter `%ProgramFiles%\Quest Air Bridge Driver Recovery` unverändert. Prüfe im Geräte-Manager, ob Windows für die DWA-F18 die Option **Vorheriger Treiber** anbietet.
- **Nach einer Erstinstallation ohne vorherigen Treiber** löst der Helfer nur die Zuordnung zum Gerät. Windows setzt dabei die Geräteeinstellungen zurück. Das Paket bleibt im Windows-Treiberspeicher und Windows kann es erneut zuweisen.

Bestätigt Windows die Rücknahme und fordert einen Neustart an, ist der Rücksetzpunkt bereits verbraucht. Die Sicherung bleibt erhalten. Starte den PC selbst neu. Bei unklarem Gerätestatus bricht die App ab. Wähle bei Bedarf im Geräte-Manager über **Treiber aktualisieren → Auf meinem Computer nach Treibern suchen** den gesicherten Treiberordner aus.

### Paketquellen

Nur nach deiner Zustimmung kann die App die Dateien aus dem [Quest-Air-Bridge-Projekt](https://github.com/Justin1337/Quest-Air-Bridge) abrufen. Dafür verwendet sie ausschließlich `drivers/DWA-F18-1.27.831.2023/` im Branch `main`. Der Abruf setzt voraus, dass das vollständige Paket dort veröffentlicht wurde. Eine Freigabe zur öffentlichen Weitergabe der Realtek-Dateien ist dem Projekt bisher nicht bekannt.

Die Treiberdateien sind derzeit nicht im Repository enthalten. Falls du keine Kopie hast, prüfe **☰ → Optionale Windows-Updates**. Fehlt der Installationshelfer, kannst du die [Installation reparieren](../README.md#bestehende-installation-ändern).

Für eine vorhandene lokale Kopie kannst du auch den Geräte-Manager verwenden.

1. Wähle in der App **☰ → Ordner prüfen …** und öffne den Ordner mit `netrtwlanufb.inf`. Die App prüft Dateinamen, Größen und [SHA-256-Prüfsummen](#sha-256) der zehn Originaldateien. Zusätzliche Dateien, Unterordner oder Umleitungen verhindern die Bestätigung. Diese Prüfung ändert nichts am System.
2. Prüfe im Geräte-Manager unter **Eigenschaften → Details → Hardware-IDs** den exakten Eintrag `USB\VID_2001&PID_3323`. Wähle **Treiber aktualisieren → Auf meinem Computer nach Treibern suchen** und gib den geprüften Ordner an. Brich bei einer Signaturwarnung ab. Starte die EXE-Dateien im Treiberordner nicht direkt.
3. Prüfe den Gerätestatus und klicke in der App auf **Erneut prüfen**.

## English

The [Windows installer](../README.en.md#installation) includes the driver installation helper. The Realtek driver is supplied separately. Setup itself leaves the Windows driver unchanged.

### Install the driver from the app

1. Stop Air Bridge if it is running and connect exactly one DWA-F18.
2. Open **☰ → Help & details**. Under **Driver help**, select **Install driver …**.
3. The app checks for hardware ID `USB\VID_2001&PID_3323` and reads the device status and driver version. It offers Realtek `1.27.831.2023` if the driver is missing ([Windows Code 28](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/cm-prob-failed-install)) or older. It makes no changes if the version is the same, newer or unknown, the device is disabled, another device error is present or a session is running.
4. The app checks `drivers\DWA-F18-1.27.831.2023` in the app folder first, then the Windows Driver Store. If the package is missing, choose a local folder containing `netrtwlanufb.inf` or approve a [GitHub download](#package-sources).
5. Confirm the installation in the app, then approve the Windows administrator prompt for `AirBridge.DriverInstall.exe`. This separate helper verifies the [SHA-256 hashes](#sha-256) of all ten files and passes `netrtwlanufb.inf` to [Windows](https://learn.microsoft.com/en-us/windows/win32/api/newdev/nf-newdev-updatedriverforplugandplaydevicesw) for the specified hardware ID. It does not force a driver change or restart the PC.
6. If Windows requests a restart, save your work and restart the PC yourself. Then select **Check again** in the app.

### Roll back the driver

Before an update, the app uses [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax#export-driver) to export the current OEM INF and its driver files to a separate folder under `%ProgramFiles%\Quest Air Bridge Driver Recovery`. If the backup fails, the update stops. Uninstalling the app leaves the backup in place.

The app creates a rollback point before asking Windows to install the driver. Rollback only runs at your request. Stop Air Bridge and connect the same DWA-F18. Select **☰ → Driver help → Roll back …**. Confirm in the app and approve the Windows administrator prompt.

- **After an update**, you can restore the previous driver even if the DWA-F18 fails to start with version `1.27.831.2023` or Windows assigns that version later.
- **After an interrupted update**, restoring the previous driver takes priority over reinstalling if Windows reports Code 28 for the same DWA-F18 and the app can confirm that no driver is assigned.
- **If the restore data is damaged**, keep the backup in `%ProgramFiles%\Quest Air Bridge Driver Recovery` intact. Check whether **Roll Back Driver** is available for the DWA-F18 in Device Manager.
- **If the device originally had no driver**, the helper only removes the driver association. Windows resets the device settings. The package stays in the Windows Driver Store and Windows may assign it again.

If Windows accepts the rollback and requests a restart, the rollback point has already been used. The backup remains available. Restart the PC yourself. If the app cannot verify the device status, it stops. To restore the backup manually, open Device Manager, select **Update driver → Browse my computer for drivers** and choose the backup folder.

### Package sources

The app needs your approval before it can download files from the [Quest Air Bridge project](https://github.com/Justin1337/Quest-Air-Bridge). It only uses `drivers/DWA-F18-1.27.831.2023/` on the `main` branch. This option requires the complete package to be published there. The project is unaware of any permission to redistribute the Realtek files publicly.

The repository currently contains no driver files. If you have no copy, check **☰ → Optional Windows updates**. If the driver installation helper is missing, you can [repair the installation](../README.en.md#change-an-existing-installation).

If you already have a local copy, you can also use Device Manager.

1. In the app, select **☰ → Check folder …** and open the folder containing `netrtwlanufb.inf`. The app checks the names, sizes and [SHA-256 hashes](#sha-256) of all ten original files. Extra files, subfolders or redirected paths prevent verification. This check makes no changes.
2. In Device Manager, check **Properties → Details → Hardware Ids** for the exact entry `USB\VID_2001&PID_3323`. Select **Update driver → Browse my computer for drivers** and choose the verified folder. Cancel if Windows displays a signature warning. Do not run the executables in the driver folder directly.
3. Check the device status and select **Check again** in the app.

## SHA-256

[Alle zehn Prüfsummen / All ten hashes](../AirBridge.Core/DriverSource.cs) · [Herkunft und Lizenz / Attribution and license](../UPSTREAM.md)

| Datei / File | SHA-256 |
| --- | --- |
| `netrtwlanufb.inf` | `A102017CD56550F3C72E063D44BB5A8C45E839482267346C1D1681297986928B` |
| `netrtwlanufb.cat` | `102338DBABE7D4CDF9EA9AE56FB2C07CD34C2D6A6917E3077EE542FAE8187E87` |
| `rtwlanufb.sys` | `E1C816B3501F170A6CE1987AA616843F00BD1870EB87007A774704E88B09AC0B` |

## Optionale Sicherung / Optional backup

[`Backup-Driver.ps1`](../packaging/Backup-Driver.ps1) · PowerShell 7.4+ (x64)

Das optionale Skript exportiert den aktiven Treiber einer angeschlossenen DWA-F18. Führe im Projektordner den ersten Befehl aus und lies `InfName` ab. Öffne für den zweiten Befehl PowerShell als Administrator. Ersetze `oem42.inf` durch den ermittelten Namen und wähle einen neuen lokalen Ordner außerhalb des Projekts. Der übergeordnete Ordner muss existieren. Das Skript prüft den Export mit SignTool aus dem Windows SDK 10.0.26100.0. Bewahre die Sicherung privat auf. Das Projekt erteilt keine Erlaubnis zur Weitergabe.

The optional script exports the active driver for a connected DWA-F18. Run the first command from the project folder and note the `InfName`. For the second command, open PowerShell as administrator. Replace `oem42.inf` with that name and choose a new local folder outside the project. Its parent folder must exist. The script checks the exported files with SignTool from Windows SDK 10.0.26100.0. Keep the backup private. This project grants no permission to redistribute the driver files.

```powershell
.\packaging\Backup-Driver.ps1 -CheckOnly
.\packaging\Backup-Driver.ps1 -ConfirmInf oem42.inf -Destination 'D:\Backups\DWA-F18'
```
