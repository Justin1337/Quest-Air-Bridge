#Requires -Version 7.0
<#
  Prüft das zweisprachige Setup und den optionalen lokalen Offline-Build.
  ISCC /O- prüft das Skript und kann trotzdem seinen Ausgabeordner bereinigen.
  Deshalb liegen Skript, Platzhalter und Ausgabe ausschließlich im Testordner.
#>
[CmdletBinding()]
param([string]$IsccPath = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe")
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$compiler = (Get-Item -LiteralPath $IsccPath).FullName
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'AirBridge.App\AirBridge.App.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($version -isnot [string] -or $version -notmatch '^\d+\.\d+\.\d+$') {
    throw 'Unerwartetes Versionsformat.'
}

$temp = (Get-Item -LiteralPath ([IO.Path]::GetTempPath())).FullName
$scratch = Join-Path $temp ("Quest Air Bridge Test " + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $scripts = Join-Path $scratch 'packaging'
    $assets = Join-Path $scripts 'Assets'
    $stage = Join-Path $scratch 'staging'
    $offline = Join-Path $stage 'drivers\DWA-F18-1.27.831.2023'
    New-Item -ItemType Directory -Path $assets, $offline | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Assets\QuestAirBridge.ico') -Destination $assets
    Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.txt') -Destination $scratch
    $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'QuestAirBridge.iss') -Raw
    $scriptFile = Join-Path $scripts 'QuestAirBridge.iss'
    $expanded = Join-Path $scripts 'Preprocessed.iss'
    $source += [Environment]::NewLine + '#call SaveToFile(AddBackslash(SourcePath) + "Preprocessed.iss")'
    Set-Content -LiteralPath $scriptFile -Value $source -Encoding utf8BOM

    # Nur einfache Dateinamen mit höchstens einem Unterordner zulassen.
    $pattern = '(?m)^Source: "\{#(PublishDir|DriverStage)\}\\((?:[\w-][\w.-]*\\)?[\w-][\w.-]*)"'
    foreach ($match in [regex]::Matches($source, $pattern)) {
        $base = if ($match.Groups[1].Value -eq 'DriverStage') { $offline } else { $stage }
        $file = Join-Path $base $match.Groups[2].Value
        [IO.Directory]::CreateDirectory((Split-Path -Parent $file)) | Out-Null
        Set-Content -LiteralPath $file -Value 'Test' -Encoding ascii
    }

    foreach ($variant in 'Setup', 'Offline-Setup') {
        $options = @('/Q', '/O-', "/DPublishDir=$stage", "/DProductVersion=$version")
        if ($variant -eq 'Offline-Setup') { $options += '/DIncludeLocalDriver=1' }
        & $compiler @options $scriptFile
        if ($LASTEXITCODE -ne 0) { throw "ISCC meldet einen Fehler für $variant." }

        $text = Get-Content -LiteralPath $expanded -Raw
        $lines = $text -split '\r?\n' | ForEach-Object { $_.Trim() }
        $languages = $lines -cmatch '^Name: ".*"; MessagesFile:'
        if ($languages.Count -ne 2 -or
            $languages[0] -cne 'Name: "de"; MessagesFile: "compiler:Languages\German.isl"' -or
            $languages[1] -cne 'Name: "en"; MessagesFile: "compiler:Default.isl"') {
            throw 'Die native Sprachwahl muss Deutsch und Englisch anbieten.'
        }
        $checks = @(
            "OutputBaseFilename=Quest-Air-Bridge-$version-x64-$variant",
            'LanguageDetectionMethod=none', 'UsePreviousLanguage=no', 'ShowLanguageDialog=yes',
            'WizardStyle=modern', 'if not WizardSilent then PinSetup(WizardForm.Handle, True);',
            'Filename: "{app}\AirBridge.Quest3.exe"; Parameters: "--after-setup"; WorkingDir: "{app}"; Description: "{cm:StartNow}"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser',
            'if not KnownDesktopVersion(Version) then Exit;',
            "if Version = '$version' then Exit;", 'for Patch := 0 to 3 do', 'for Patch := 0 to 25 do'
        )
        foreach ($check in $checks) {
            if ($lines -cnotcontains $check) { throw "Erwarteter Eintrag fehlt in $variant – $check" }
        }
        if ($text.Contains('function DriverDigest(') -ne ($variant -eq 'Offline-Setup')) {
            throw 'Unerwartete Treiberprüfung.'
        }
        Write-Output "OK $variant $version (DE + EN)"
    }
}
finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).ProviderPath
    if ($resolved -ne $scratch -or (Get-Item -LiteralPath $resolved).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'Testordner wurde umgeleitet. Keine automatische Bereinigung.'
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
