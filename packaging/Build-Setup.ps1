#Requires -Version 7.0
<#
  Baut das klassische x64-Setup in einem neuen Ordner unter packaging/out.
  Es wird keine Anwendung installiert, signiert oder gestartet.
#>
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$PassThru,
    [string]$IsccPath = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$version = '0.4.3'
$root = Split-Path -Parent $PSScriptRoot
$scriptFile = Join-Path $PSScriptRoot 'QuestAirBridge.iss'
$icon = Join-Path $PSScriptRoot 'Assets\QuestAirBridge.ico'
foreach ($file in @($IsccPath, $scriptFile, $icon)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Datei fehlt: $file" }
}
$compiler = (Get-Item -LiteralPath $IsccPath).FullName
$dotnet = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$out = Join-Path $PSScriptRoot ('out\Setup-' + [guid]::NewGuid().ToString('N'))
$setup = Join-Path $out "Quest-Air-Bridge-$version-x64-Setup.exe"
New-Item -ItemType Directory -Path $out | Out-Null

function Publish-QuestBinary([string]$Project, [string[]]$Properties = @()) {
    $publish = Join-Path $out $Project
    $options = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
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
    Publish-QuestBinary 'AirBridge.App' -Properties @("-p:IcsHelperHash=$helperHash")
}
finally { Pop-Location }

if ((Get-FileHash -LiteralPath $helper -Algorithm SHA256).Hash -cne $helperHash) {
    throw 'Der veröffentlichte ICS-Helfer wurde während des Builds geändert.'
}
& $compiler "/DPublishDir=$out" "/DProductVersion=$version" $scriptFile | Out-Host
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
    }
}
Write-Output "Setup  $setup"
Write-Output "SHA256 $hash"
