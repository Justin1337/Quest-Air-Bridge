; Mit Build-Setup.ps1 kompilieren. Nur der explizite Offline-Build
; enthält zusätzlich das geprüfte lokale Treiberpaket.
#ifndef PublishDir
  #error "Bitte packaging\Build-Setup.ps1 verwenden."
#endif
#define Product "Quest Air Bridge"
#define ServiceDir "{autopf64}\" + Product + " Desktop"
#define VrIcon "QuestAirBridge-Headset.ico"
#define DriverFolder "DWA-F18-1.27.831.2023"
#ifdef IncludeLocalDriver
  #define DriverStage PublishDir + "\drivers\" + DriverFolder
  #define DriverDest "{app}\drivers\" + DriverFolder
  #define DriverHash(str FileName) GetSHA256OfFile(DriverStage + "\" + FileName)
#endif

[Setup]
AppId={{879ED633-21CE-4C95-A572-013E67007A58}
AppName={#Product}
AppVersion={#ProductVersion}
AppPublisher={#Product} Project
VersionInfoVersion={#ProductVersion}.0
VersionInfoProductName={#Product}
VersionInfoDescription={#Product} Setup
VersionInfoCompany={#Product} Project
OutputDir={#PublishDir}
#ifdef IncludeLocalDriver
OutputBaseFilename=Quest-Air-Bridge-{#ProductVersion}-x64-Offline-Setup
#else
OutputBaseFilename=Quest-Air-Bridge-{#ProductVersion}-x64-Setup
#endif
SetupIconFile=Assets\QuestAirBridge.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
; Der Helfer steht vor der GUI. Mit 128 MiB reicht das Wörterbuch bis
; zum gemeinsamen .NET-Code in der rund 96 MiB großen Helferdatei zurück.
; Der separate x64-Kompressor benötigt beim Build etwa 1,5 GiB RAM.
LZMAUseSeparateProcess=yes
LZMADictionarySize=131072
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
PrivilegesRequired=admin
DefaultDirName={#ServiceDir}
DisableDirPage=no
AlwaysShowDirOnReadyPage=yes
AllowUNCPath=no
AllowNetworkDrive=no
AllowRootDirectory=no
UninstallFilesDir={#ServiceDir}
UsePreviousAppDir=no
DirExistsWarning=no
DisableProgramGroupPage=yes
UsePreviousGroup=no
UsePreviousTasks=yes
UninstallLogMode=append
LanguageDetectionMethod=none
UsePreviousLanguage=no
ShowLanguageDialog=yes
SetupMutex=Global\QuestAirBridge.Desktop.Setup
AppMutex=Local\QuestAirBridge.Desktop.Running
CloseApplications=no
RestartApplications=no
Uninstallable=yes
UninstallDisplayName={#Product} {#ProductVersion} (x64)
UninstallDisplayIcon={#ServiceDir}\{#VrIcon}

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Messages]
de.SelectDirBrowseLabel=Wähle mit „Durchsuchen …“ den Ordner für die App. Der Helfer für die Freigabeprüfung und das Deinstallationsprogramm bleiben unter „Programme“.
en.SelectDirBrowseLabel=Choose the app folder with Browse. The sharing helper and uninstaller stay in Program Files.

[CustomMessages]
de.StartNow=Quest Air Bridge jetzt starten
en.StartNow=Launch Quest Air Bridge now
de.DriverFolderBlocked=Der Treiberordner enthält fremde oder geänderte Dateien oder ist umgeleitet. Bitte prüfe den Ordner %1.
en.DriverFolderBlocked=The driver folder contains unexpected or modified files or is redirected. Please check %1.
de.FixedPath=Bitte wähle einen lokalen Ordner ohne Umleitung. Netzlaufwerke und Laufwerkswurzeln sind nicht möglich.
en.FixedPath=Choose a local folder without redirection. Network drives and drive roots are not supported.
de.TargetOccupied=Der Ordner %1 ist belegt. Bitte wähle einen neuen oder leeren Ordner.
en.TargetOccupied=The folder %1 is in use. Please select a new or empty folder.
de.ToolsOccupied=Der geschützte Ordner %1 ist bereits belegt. Bitte prüfe die bisherige Installation. Es wurde nichts überschrieben.
en.ToolsOccupied=The protected folder %1 is already in use. Check the existing installation. Nothing was overwritten.
de.Maintenance=Quest Air Bridge ist bereits installiert
en.Maintenance=Quest Air Bridge is already installed
de.Action=Was möchtest du tun?
en.Action=What would you like to do?
de.Repair=Aktualisieren oder reparieren – Programmdateien im bisherigen Ordner erneuern
en.Repair=Update or repair – restore the program files in the current folder
de.Move=Installationsordner wechseln – bisherigen Stand vor der Neuinstallation entfernen
en.Move=Change installation folder – remove this version before installing in the new folder
de.Uninstall=Deinstallieren – nur die klassische App entfernen
en.Uninstall=Uninstall – remove the classic app only
de.Blocked=Die vorhandene Installation konnte nicht eindeutig geprüft werden oder ist neuer. Bitte den Eintrag unter „Installierte Apps“ prüfen. Es wurde nichts entfernt.
en.Blocked=The installation could not be verified or is newer. Check Installed apps. Nothing was removed.
de.OtherFolder=Wähle einen anderen, leeren Ordner. Wenn der bisherige Pfad bleiben soll, wähle „Zurück“ und dann „Aktualisieren oder reparieren“.
en.OtherFolder=Choose a different empty folder. To keep the current folder, click Back and select Update or repair.
de.UninstallPending=Die Deinstallation wurde abgebrochen oder ist noch nicht abgeschlossen. Prüfe den Eintrag in „Installierte Apps“ und versuche es erneut.
en.UninstallPending=Uninstall was canceled or is still pending. Check Installed apps and try again.
de.ConfirmMove=Die bisherige Version wird zuerst deinstalliert. Falls die anschließende Installation fehlschlägt, musst du das Setup erneut ausführen. Wirklich nach %1 wechseln?
en.ConfirmMove=Setup will uninstall the current version first. If installation fails, run Setup again. Move to %1?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{#ServiceDir}"; Flags: ignoreversion
; Eigener Dateiname verhindert, dass Explorer das frühere EXE-Symbol verwendet.
Source: "Assets\QuestAirBridge.ico"; DestDir: "{#ServiceDir}"; DestName: "{#VrIcon}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.IcsProbe\AirBridge.IcsProbe.exe"; DestDir: "{#ServiceDir}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.DriverInstall\AirBridge.DriverInstall.exe"; DestDir: "{#ServiceDir}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\AirBridge.Quest3.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\D3DCompiler_47_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\PenImc_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\PresentationNative_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\vcruntime140_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PublishDir}\AirBridge.App\wpfgfx_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
#ifdef IncludeLocalDriver
; Nur kopieren. Keine Treiberregistrierung und kein Aufruf der enthaltenen Programme.
Source: "{#DriverStage}\RTUWPSrvcLib.dll"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\RTUWPSrvcMain.exe"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\RTUWPUsbSwExt.dll"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\RTUWPWlanExt.dll"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\Rtlihvs.dll"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\TXPWR_ByRate.txt"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\TXPWR_LMT.txt"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\netrtwlanufb.cat"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\netrtwlanufb.inf"; DestDir: "{#DriverDest}"; Flags: ignoreversion
Source: "{#DriverStage}\rtwlanufb.sys"; DestDir: "{#DriverDest}"; Flags: ignoreversion
#endif

[Icons]
Name: "{autoprograms}\{#Product} (Desktop)"; Filename: "{app}\AirBridge.Quest3.exe"; WorkingDir: "{app}"; IconFilename: "{#ServiceDir}\{#VrIcon}"; Check: CanCreateStartLink
Name: "{autodesktop}\{#Product}"; Filename: "{app}\AirBridge.Quest3.exe"; WorkingDir: "{app}"; IconFilename: "{#ServiceDir}\{#VrIcon}"; Tasks: desktopicon; Check: CanCreateDesktopLink

[Run]
Filename: "{app}\AirBridge.Quest3.exe"; Parameters: "--after-setup"; WorkingDir: "{app}"; Description: "{cm:StartNow}"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser

[Code]
const
  AttrDirectory = $10;
  AttrReparsePoint = $400;
  AttrInvalid = -1;
  DriveFixed = 3;
  FileNotFound = 2;
  PathNotFound = 3;
  UninstallKey = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{879ED633-21CE-4C95-A572-013E67007A58}_is1';
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupName = 'QuestAirBridge';

  RepairOption = 0;
  MoveOption = 1;
  RemoveOption = 2;

var
  Maintenance: TInputOptionWizardPage;
  ExistingDir, ExistingVersion: String;
  Installed, Removed, CloseAfterRemoval: Boolean;

function SetWindowPos(Wnd: HWND; After: Integer; X, Y, W, H: Integer; Flags: Cardinal): Boolean;
  external 'SetWindowPos@user32.dll stdcall';

// Den Assistenten sichtbar halten, ohne den Fokus laufend zurückzuholen.
procedure PinSetup(Wnd: HWND; Pinned: Boolean);
var
  Order: Integer;
begin
  if Pinned then Order := -1 else Order := -2;
  SetWindowPos(Wnd, Order, 0, 0, 0, 0, $0013);
end;

function FileAttributes(Path: String): Integer;
  external 'GetFileAttributesW@kernel32.dll stdcall';
function DriveType(Root: String): Cardinal;
  external 'GetDriveTypeW@kernel32.dll stdcall';

function IsLocalProgramFolder(Path: String): Boolean;
var
  Root: String;
  Attr, ErrorCode: Integer;
begin
  Result := False;
  Root := AddBackslash(ExtractFileDrive(Path));
  if (Length(Root) <> 3) or (Length(Path) <= Length(Root)) or
     (DriveType(Root) <> DriveFixed) then Exit;
  while Length(Path) > Length(Root) do begin
    Attr := FileAttributes(Path);
    // Auch neue, verschachtelte Ordner zulassen. Bestehende Eltern dürfen
    // keine Verzeichnisumleitungen sein.
    if Attr = AttrInvalid then begin
      ErrorCode := DLLGetLastError;
      if (ErrorCode <> FileNotFound) and (ErrorCode <> PathNotFound) then Exit;
    end else if ((Attr and AttrDirectory) = 0) or
                ((Attr and AttrReparsePoint) <> 0) then Exit;
    Path := ExtractFileDir(Path);
  end;
  Result := True;
end;

// Alte Verknüpfungen auf dieselbe Desktop-App neu schreiben. Ein identischer
// Name allein genügt nicht. Fremde Ziele oder eigene Parameter behalten.
function CanWriteLink(const Name, Target: String): Boolean;
var
  Attr: Integer;
  Shell, Link: Variant;
  CurrentTarget, Arguments: String;
begin
  Result := False;
  Attr := FileAttributes(Name);
  if Attr = AttrInvalid then begin
    Result := DLLGetLastError = FileNotFound;
    Exit;
  end;
  if (Attr and (AttrDirectory or AttrReparsePoint)) <> 0 then Exit;
  try
    Shell := CreateOleObject('WScript.Shell');
    Link := Shell.CreateShortcut(Name);
    CurrentTarget := Link.TargetPath;
    Arguments := Link.Arguments;
    Result := (CompareText(CurrentTarget, Target) = 0) and (Arguments = '');
  except
    Log('Quest Air Bridge: cannot verify existing shortcut, keeping it unchanged.');
  end;
end;

function CanCreateStartLink: Boolean;
begin
  Result := CanWriteLink(ExpandConstant('{autoprograms}\{#Product} (Desktop).lnk'),
    ExpandConstant('{app}\AirBridge.Quest3.exe'));
end;

function CanCreateDesktopLink: Boolean;
begin
  Result := CanWriteLink(ExpandConstant('{autodesktop}\{#Product}.lnk'),
    ExpandConstant('{app}\AirBridge.Quest3.exe'));
end;

function DirectoryIsEmpty(const Path: String): Boolean;
var
  Found: TFindRec;
begin
  Result := False;
  if not FindFirst(AddBackslash(Path) + '*', Found) then Exit;
  try
    repeat
      if (Found.Name <> '.') and (Found.Name <> '..') then Exit;
    until not FindNext(Found);
    Result := True;
  finally
    FindClose(Found);
  end;
end;

function SameFolder(const Left, Right: String): Boolean;
begin
  Result := CompareText(RemoveBackslashUnlessRoot(Left), RemoveBackslashUnlessRoot(Right)) = 0;
end;

function Overlap(const Left, Right: String): Boolean;
var
  A, B: String;
begin
  A := Uppercase(AddBackslash(Left));
  B := Uppercase(AddBackslash(Right));
  Result := (Pos(A, B) = 1) or (Pos(B, A) = 1);
end;

function Uninstaller: String;
begin
  Result := ExpandConstant('{#ServiceDir}\unins000.exe');
end;

function RegularFile(const Name: String): Boolean;
var
  Attr: Integer;
begin
  Attr := FileAttributes(Name);
  Result := (Attr <> AttrInvalid) and ((Attr and (AttrDirectory or AttrReparsePoint)) = 0);
end;

#ifdef IncludeLocalDriver
// Eine Reparatur darf identische Dateien ersetzen und fehlende ergänzen.
// Die Vergleichswerte stammen aus demselben geprüften Build-Ordner.
function DriverDigest(const Name: String): String;
begin
  Result := '';
  if CompareText(Name, 'RTUWPSrvcLib.dll') = 0 then Result := '{#DriverHash("RTUWPSrvcLib.dll")}';
  if CompareText(Name, 'RTUWPSrvcMain.exe') = 0 then Result := '{#DriverHash("RTUWPSrvcMain.exe")}';
  if CompareText(Name, 'RTUWPUsbSwExt.dll') = 0 then Result := '{#DriverHash("RTUWPUsbSwExt.dll")}';
  if CompareText(Name, 'RTUWPWlanExt.dll') = 0 then Result := '{#DriverHash("RTUWPWlanExt.dll")}';
  if CompareText(Name, 'Rtlihvs.dll') = 0 then Result := '{#DriverHash("Rtlihvs.dll")}';
  if CompareText(Name, 'TXPWR_ByRate.txt') = 0 then Result := '{#DriverHash("TXPWR_ByRate.txt")}';
  if CompareText(Name, 'TXPWR_LMT.txt') = 0 then Result := '{#DriverHash("TXPWR_LMT.txt")}';
  if CompareText(Name, 'netrtwlanufb.cat') = 0 then Result := '{#DriverHash("netrtwlanufb.cat")}';
  if CompareText(Name, 'netrtwlanufb.inf') = 0 then Result := '{#DriverHash("netrtwlanufb.inf")}';
  if CompareText(Name, 'rtwlanufb.sys') = 0 then Result := '{#DriverHash("rtwlanufb.sys")}';
end;
#endif

function DriverFolderSafe(const Target: String): Boolean;
var
  Root, Folder: String;
  Found: TFindRec;
#ifdef IncludeLocalDriver
  Digest: String;
#endif
begin
  Result := False;
  Root := AddBackslash(Target) + 'drivers';
  Folder := AddBackslash(Root) + '{#DriverFolder}';
  if not IsLocalProgramFolder(Root) then Exit;
  if not IsLocalProgramFolder(Folder) then Exit;
  if not DirExists(Folder) then begin
    Result := True;
    Exit;
  end;
  if not FindFirst(AddBackslash(Folder) + '*', Found) then Exit;
  try
    repeat
      if (Found.Name <> '.') and (Found.Name <> '..') then begin
        if (Found.Attributes and AttrReparsePoint) <> 0 then Exit;
#ifdef IncludeLocalDriver
        if (Found.Attributes and AttrDirectory) <> 0 then Exit;
        Digest := DriverDigest(Found.Name);
        if Digest = '' then Exit;
        try
          if CompareText(GetSHA256OfFile(AddBackslash(Folder) + Found.Name), Digest) <> 0 then Exit;
        except
          Exit;
        end;
#endif
      end;
    until not FindNext(Found);
    Result := True;
  finally
    FindClose(Found);
  end;
end;

// Eine Standard-Reparatur kann ein bestehendes Offline-Protokoll fortschreiben.
// Bei der Deinstallation niemals einer Umleitung darin folgen.
function InitializeUninstall: Boolean;
begin
  Result := DriverFolderSafe(ExpandConstant('{app}'));
  if not Result then
    SuppressibleMsgBox(FmtMessage(CustomMessage('DriverFolderBlocked'), [ExpandConstant('{app}\drivers\{#DriverFolder}')]),
      mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command, Prefix: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Prefix := '"' + ExpandConstant('{app}\AirBridge.Quest3.exe') + '" ';
  if not RegQueryStringValue(HKCU64, StartupKey, StartupName, Command) then Exit;
  if (Command = Prefix + '--autostart') or (Command = Prefix + '--autostart-minimized') then
    RegDeleteValue(HKCU64, StartupKey, StartupName);
end;

// Nur die klassische, maschinenweit registrierte Ausgabe erkennen. Die MSIX-
// Testinstallation hat einen eigenen Lebenszyklus und wird hier nie angefasst.
function ReadInstallation(var Path, Version: String): Boolean;
var
  Command, Data: String;
begin
  Result := False;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'InstallLocation', Path) then Exit;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'DisplayVersion', Version) then Exit;
  if (Version <> '0.4.0') and (Version <> '0.4.1') and (Version <> '0.4.2') and
     (Version <> '0.4.3') and (Version <> '0.5.0') and (Version <> '0.5.1') and
     (Version <> '0.5.2') and (Version <> '0.5.3') and (Version <> '0.5.4') and
     (Version <> '0.5.5') and (Version <> '0.5.6') and (Version <> '0.5.7') and
     (Version <> '0.5.8') and (Version <> '0.5.9') and (Version <> '0.5.10') and
     (Version <> '0.5.11') and (Version <> '0.5.12') and (Version <> '0.5.13') and
     (Version <> '0.5.14') and (Version <> '0.5.15') and (Version <> '0.5.16') and
     (Version <> '0.5.17') and (Version <> '0.5.18') and (Version <> '0.5.19') and
     (Version <> '0.5.20') and (Version <> '0.5.21') and (Version <> '0.5.22') and (Version <> '0.5.23') and
     (Version <> '{#ProductVersion}') then Exit;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'UninstallString', Command) then Exit;
  Path := RemoveBackslashUnlessRoot(Path);
  Data := ChangeFileExt(Uninstaller, '.dat');
  // Keine Befehlszeile aus der Registry ausführen. Nur das bekannte Programm.
  if CompareText(Command, '"' + Uninstaller + '"') <> 0 then Exit;
  if not RegularFile(Uninstaller) or not RegularFile(Data) then Exit;
  if not IsLocalProgramFolder(ExpandConstant('{#ServiceDir}')) then Exit;
  if (Version = '0.4.0') and not SameFolder(Path, ExpandConstant('{#ServiceDir}')) then Exit;
  Result := IsLocalProgramFolder(Path);
end;

function StillInstalled: Boolean;
var
  Path, Version: String;
begin
  Result := ReadInstallation(Path, Version) and SameFolder(Path, ExistingDir) and
    (Version = ExistingVersion);
end;

procedure InitializeWizard;
begin
  if not WizardSilent then PinSetup(WizardForm.Handle, True);
  Installed := RegKeyExists(HKLM64, UninstallKey);
  if not Installed then Exit;
  if not ReadInstallation(ExistingDir, ExistingVersion) then
    RaiseException(CustomMessage('Blocked'));

  Maintenance := CreateInputOptionPage(wpWelcome, CustomMessage('Maintenance'),
    CustomMessage('Action'), 'Quest Air Bridge ' + ExistingVersion + #13#10 + ExistingDir, True, False);
  Maintenance.Add(CustomMessage('Repair'));
  Maintenance.Add(CustomMessage('Move'));
  Maintenance.Add(CustomMessage('Uninstall'));
  Maintenance.SelectedValueIndex := RepairOption;
  WizardForm.DirEdit.Text := ExistingDir;
end;

function IsRepair: Boolean;
begin
  Result := False;
  if Installed and not Removed then Result := Maintenance.SelectedValueIndex = RepairOption;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectDir) and IsRepair;
  if Installed and Removed then
    if PageID = Maintenance.ID then Result := True;
end;

// Keine fremden Dateien in einem neuen Ziel ersetzen. Bei einer Reparatur
// ersetzt Inno nur die explizit aufgeführten Programmdateien und das Symbol.
function CheckDestination(Target: String): String;
var
  ProtectedDir: String;
begin
  Result := CustomMessage('Blocked');
  if Installed and not Removed then begin
    if WizardSilent or not StillInstalled then Exit;
  end else if RegKeyExists(HKLM64, UninstallKey) then Exit;
  ProtectedDir := ExpandConstant('{#ServiceDir}');
  Target := RemoveBackslashUnlessRoot(ExpandFileName(Target));
  Result := CustomMessage('FixedPath');
  if not IsLocalProgramFolder(Target) or not IsLocalProgramFolder(ProtectedDir) then Exit;
#ifdef IncludeLocalDriver
  if not DriverFolderSafe(Target) then begin
    Result := FmtMessage(CustomMessage('DriverFolderBlocked'), [AddBackslash(Target) + 'drivers\{#DriverFolder}']);
    Exit;
  end;
#endif
  if IsRepair then begin
    if not SameFolder(Target, ExistingDir) then Exit;
    Result := '';
    Exit;
  end;
  if Installed and not Removed then begin
    if Overlap(Target, ExistingDir) then begin
      Result := CustomMessage('OtherFolder');
      Exit;
    end;
  end else begin
    if FileAttributes(ProtectedDir) <> AttrInvalid then begin
      Result := FmtMessage(CustomMessage('ToolsOccupied'), [ProtectedDir]);
      Exit;
    end;
    if DLLGetLastError <> FileNotFound then Exit;
  end;
  if not SameFolder(Target, ProtectedDir) then begin
    if Overlap(Target, ProtectedDir) then Exit;
    if DirExists(Target) and not DirectoryIsEmpty(Target) then begin
      Result := FmtMessage(CustomMessage('TargetOccupied'), [Target]);
      Exit;
    end;
  end;
  Result := '';
end;

function RemoveInstalled: Boolean;
var
  ExitCode, I: Integer;
begin
  Result := False;
  if WizardSilent or not StillInstalled then Exit;
  // Die Deinstallation hat ein eigenes Fenster mit einer Bestätigungsfrage.
  PinSetup(WizardForm.Handle, False);
  try
    if not Exec(Uninstaller, '', ExpandConstant('{tmp}'), SW_SHOWNORMAL,
        ewWaitUntilTerminated, ExitCode) then Exit;
  finally
    PinSetup(WizardForm.Handle, True);
  end;
  if ExitCode <> 0 then Exit;
  // Die temporäre Kopie entfernt sich und die Originaldatei zuletzt.
  for I := 1 to 50 do begin
    if not RegKeyExists(HKLM64, UninstallKey) and not FileExists(Uninstaller) then begin
      Removed := True;
      Result := True;
      Exit;
    end;
    Sleep(100);
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if CloseAfterRemoval then begin
    Cancel := True;
    Confirm := False;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if Installed and not Removed then begin
    if CurPageID = Maintenance.ID then begin
      if WizardSilent then begin
        Result := False;
        Exit;
      end;
      case Maintenance.SelectedValueIndex of
        RepairOption: WizardForm.DirEdit.Text := ExistingDir;
        MoveOption: if SameFolder(WizardDirValue, ExistingDir) then
          WizardForm.DirEdit.Text := ExpandConstant('{#ServiceDir}');
        RemoveOption: begin
          Result := False;
          if RemoveInstalled then begin
            CloseAfterRemoval := True;
            WizardForm.Close;
          end else MsgBox(CustomMessage('UninstallPending'), mbInformation, MB_OK);
          Exit;
        end;
      end;
    end;
  end;
  if CurPageID <> wpSelectDir then Exit;
  Problem := CheckDestination(WizardDirValue);
  Result := Problem = '';
  if not Result then SuppressibleMsgBox(Problem, mbInformation, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  // Erst nach Auswahl und abschließender Bestätigung wechseln.
  Result := CheckDestination(ExpandConstant('{app}'));
  if Result <> '' then Exit;
  if Installed and not Removed and not IsRepair then begin
    Result := CustomMessage('UninstallPending');
    if Maintenance.SelectedValueIndex <> MoveOption then Exit;
    if MsgBox(FmtMessage(CustomMessage('ConfirmMove'), [ExpandConstant('{app}')]),
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then Exit;
    if not RemoveInstalled then Exit;
    Result := CheckDestination(ExpandConstant('{app}'));
  end;
end;
