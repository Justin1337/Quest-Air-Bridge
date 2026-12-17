#Requires -Version 7.0
<#
  Baut das klassische x64-Setup in einem neuen Ordner unter packaging/out.
  -IncludeLocalDriver prüft vor dem Packen die private Treiberkopie.
  Setup und Treiber werden weder installiert noch ausgeführt.
#>
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$PassThru,
    [switch]$IncludeLocalDriver,
    [string]$IsccPath = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# Eine Versionsquelle für App, Lesehelfer und Installationsprogramm.
$appProject = Join-Path $root 'AirBridge.App\AirBridge.App.csproj'
$version = ([xml](Get-Content -LiteralPath $appProject -Raw)).Project.PropertyGroup.Version
if ($version -isnot [string] -or $version -notmatch '^\d+\.\d+\.\d+$') {
    throw 'Die Desktop-App benötigt eine dreiteilige Versionsnummer.'
}
$scriptFile = Join-Path $PSScriptRoot 'QuestAirBridge.iss'
$icon = Join-Path $PSScriptRoot 'Assets\QuestAirBridge.ico'
foreach ($file in @($IsccPath, $scriptFile, $icon)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Datei fehlt: $file" }
}
$compiler = (Get-Item -LiteralPath $IsccPath).FullName
$dotnet = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$variant = if ($IncludeLocalDriver) { 'Offline-Setup' } else { 'Setup' }
$out = Join-Path $PSScriptRoot ("out\$variant-" + [guid]::NewGuid().ToString('N'))
$setup = Join-Path $out "Quest-Air-Bridge-$version-x64-$variant.exe"
$defines = @("/DPublishDir=$out", "/DProductVersion=$version")
New-Item -ItemType Directory -Path $out | Out-Null

function Publish-QuestBinary([string]$Project, [string[]]$Properties = @()) {
    $publish = Join-Path $out $Project
    # Keine lokalen PDB-Pfade in die drei Programme und ihre Projektverweise einbetten.
    $options = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-p:DebugType=None', '-p:DebugSymbols=false', "-p:PathMap=$root=/_",
        '-p:TargetLatestRuntimePatch=true', '-p:PublishSingleFile=true', "-p:Version=$version")
    if ($NoRestore) { $options += '--no-restore' }
    & $dotnet publish "$Project\$Project.csproj" @options @Properties -o $publish | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Veröffentlichen fehlgeschlagen: $Project" }
}

# global.json wird vom Projektordner aus ausgewertet. Erst den fertigen
# ICS-Helfer hashen, dann genau diesen Wert in die Anwendung einbetten.
Push-Location $root
try {
    Publish-QuestBinary 'AirBridge.IcsProbe'
    $helper = Join-Path $out 'AirBridge.IcsProbe\AirBridge.IcsProbe.exe'
    $helperHash = (Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash.ToUpperInvariant()
    Publish-QuestBinary 'AirBridge.DriverInstall'
    $driverHelper = Join-Path $out 'AirBridge.DriverInstall\AirBridge.DriverInstall.exe'
    $driverHelperHash = (Get-FileHash -LiteralPath $driverHelper -Algorithm SHA256).Hash
    Publish-QuestBinary 'AirBridge.App' -Properties @("-p:IcsHelperHash=$helperHash", "-p:DriverHelperHash=$driverHelperHash")
    if ($IncludeLocalDriver) {
        # Ausschließlich die durch den gemeinsamen Prüfer bereitgestellten
        # Dateien packen. Keine Downloads und kein Rückgriff auf alte Ausgaben.
        $folder = 'DWA-F18-1.27.831.2023'
        $source = Join-Path $root "drivers\$folder"
        $destinationParent = Join-Path $out 'drivers'
        New-Item -ItemType Directory -Path $destinationParent | Out-Null
        $runOptions = @()
        if ($NoRestore) { $runOptions += '--no-restore' }
        $stager = Join-Path $PSScriptRoot 'StageDriver\StageDriver.csproj'
        & $dotnet run --project $stager -c Release @runOptions -- $source $destinationParent | Out-Host
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $destinationParent $folder) -PathType Container)) {
            throw 'Die lokale Treiberkopie konnte nicht geprüft und bereitgestellt werden.'
        }
        $defines += '/DIncludeLocalDriver=1'
    }
}
finally { Pop-Location }

if ((Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash -cne $helperHash) {
    throw 'Der veröffentlichte ICS-Helfer wurde während des Builds geändert.'
}
if ((Get-FileHash -LiteralPath $driverHelper -Algorithm SHA256).Hash -cne $driverHelperHash) {
    throw 'Der Treiberhelfer wurde während des Builds geändert.'
}
& $compiler @defines $scriptFile | Out-Host
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $setup -PathType Leaf)) {
    throw 'Inno Setup konnte das Installationsprogramm nicht erstellen.'
}
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
if ($PassThru) {
    return [pscustomobject]@{
        Setup = $setup
        Sha256 = $hash
        Version = $version
        IcsHelperHash = $helperHash
        DriverHelperHash = $driverHelperHash
    }
}
Write-Output "Setup  $setup"
Write-Output "SHA256 $hash"
