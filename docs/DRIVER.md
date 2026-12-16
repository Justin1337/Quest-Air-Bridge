# D-Link DWA-F18 · Treiber / Driver

[Deutsch](#deutsch) · [English](#english) · [SHA-256](#sha-256)

## Deutsch

**Behalte einen funktionierenden Treiber.** Das [Setup 0.4.3](../README.md#installation) enthält keine Treiber. Auch nach einer Reparatur oder einem Ordnerwechsel brauchst du einen funktionierenden Treiber nicht neu zu installieren. Für einen fehlenden Treiber kann die App die Dateien für Realtek `1.27.831.2023` bereitstellen.

1. Prüfe im Geräte-Manager unter **Eigenschaften → Details → Hardware-IDs**, ob die Liste den exakten Eintrag `USB\VID_2001&PID_3323` enthält. Verwende diese Dateien nur für die DWA-F18.
2. Öffne in der App **☰ → Optionale Windows-Updates**. Wenn Windows keinen passenden Treiber anbietet, kannst du eine geprüfte eigene Sicherung verwenden.
3. Über **☰ → Treiberquelle öffnen** siehst du die Quelle. Wähle **Treiber herunterladen …**, bestätige den Bezug aus AlanBackers GitHub-Projekt und wähle einen Zielordner. Die App prüft Größe und SHA-256 aller zehn Dateien, bevor sie diese in einem neuen Unterordner speichert.
4. Wähle im Geräte-Manager bei der DWA-F18 **Treiber aktualisieren → Auf meinem Computer nach Treibern suchen** und gib den geöffneten Ordner an. Lass Windows den passenden signierten Treiber auswählen. Brich bei einer Signaturwarnung ab. Starte keine der heruntergeladenen EXE-Dateien direkt.
5. Prüfe den Gerätestatus und klicke in Quest Air Bridge auf **Erneut prüfen**.

Der Test bestätigte die Größe und SHA-256 aller zehn Dateien sowie die Microsoft-Signatur des Katalogs.

## English

**Keep your existing driver if it works.** The [0.4.3 installer](../README.en.md#installation) contains no drivers. You can repair the app or change its folder without reinstalling a working driver. If the driver is missing, the app can retrieve the files for Realtek `1.27.831.2023` on request.

1. In Device Manager, check **Properties → Details → Hardware Ids** for the exact entry `USB\VID_2001&PID_3323`. Use these files only for the DWA-F18.
2. Select **☰ → Optional Windows updates**. If Windows offers no matching driver, you can use your own verified backup.
3. To review the optional download source, select **☰ → Open driver source**. Select **Download driver …**, confirm the download from AlanBacker’s GitHub project and choose a destination. The app checks the size and SHA-256 hash of all ten files before saving them in a new subfolder.
4. In Device Manager, select the DWA-F18 and choose **Update driver → Browse my computer for drivers**. Select the folder that opened after the download. Let Windows select the matching signed driver. Cancel if Windows displays a signature warning. Do not run any of the downloaded executables directly.
5. Check the device status and select **Check again** in Quest Air Bridge.

The checks confirmed all ten sizes and SHA-256 hashes and the Microsoft signature of the driver catalog.

## SHA-256

[Quelle / Source · AlanBacker, Commit 62bb80a](https://github.com/AlanBacker/VR-AirBridge-Hotspot/tree/62bb80a814e414c87fa29324850c0d798fc9e0f8/src/VRAirBridge.App/driver) · [Alle zehn Prüfsummen / All ten hashes](../AirBridge.Core/DriverSource.cs) · [Lizenzhinweis / License notice](../UPSTREAM.md)

| Datei / File | SHA-256 |
| --- | --- |
| `netrtwlanufb.inf` | `A102017CD56550F3C72E063D44BB5A8C45E839482267346C1D1681297986928B` |
| `netrtwlanufb.cat` | `102338DBABE7D4CDF9EA9AE56FB2C07CD34C2D6A6917E3077EE542FAE8187E87` |
| `rtwlanufb.sys` | `E1C816B3501F170A6CE1987AA616843F00BD1870EB87007A774704E88B09AC0B` |

## Optionale Sicherung / Optional backup

Bewahre deine Treibersicherung lokal außerhalb des Repositorys auf. Dieses Projekt erteilt keine Erlaubnis zur Weitergabe der Treiberdateien. Für die App-Installation ist dieses Werkzeug nicht erforderlich. Öffne PowerShell ab 7.4 (x64) und lies mit dem ersten Befehl den Wert `InfName` aus. Für den zweiten Befehl PowerShell als Administrator öffnen, den Beispielnamen ersetzen und einen neuen lokalen Ordner außerhalb des Projekts unter einem vorhandenen Verzeichnis wählen. Die Sicherung erfordert SignTool aus dem Windows SDK 10.0.26100.0.

Keep your local driver backup outside the repository. This project grants no permission to redistribute the driver files. The app installer does not require it. In PowerShell 7.4 or later (x64), run the first command to find the active `InfName`. For the second command, open PowerShell as administrator, replace the example INF name and choose a new local folder outside the project under an existing directory. Backup requires SignTool from Windows SDK 10.0.26100.0.

```powershell
.\packaging\Backup-Driver.ps1 -CheckOnly
.\packaging\Backup-Driver.ps1 -ConfirmInf oem42.inf -Destination 'D:\Backups\DWA-F18'
```
