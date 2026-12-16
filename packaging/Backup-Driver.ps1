#Requires -Version 7.4
<#
  Die Prüfung ändert nichts am Treiberbestand. Nur der ausdrückliche Aufruf
  mit bestätigter OEM-INF und neuem Zielverzeichnis löst einen Export aus.
  Siehe docs/DRIVER.md. Das Skript erhöht seine Rechte nicht selbst.
#>
[CmdletBinding(DefaultParameterSetName = 'Inspect')]
param(
    [Parameter(ParameterSetName = 'Inspect')][switch] $CheckOnly,
    [Parameter(Mandatory, ParameterSetName = 'Export')]
    [ValidatePattern('^oem[0-9]+\.inf\z')][string] $ConfirmInf,
    [Parameter(Mandatory, ParameterSetName = 'Export')]
    [ValidateNotNullOrEmpty()][string] $Destination
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'Windows und PowerShell 7.4 oder neuer für x64 erforderlich.'
}
$hardwareId = 'USB\VID_2001&PID_3323'
$publisher = 'Microsoft Windows Hardware Compatibility Publisher'

function Get-BridgeDriverSignature([string] $Path) {
    $sig = Get-AuthenticodeSignature -LiteralPath $Path
    if ($sig.Status -ne 'Valid' -or -not $sig.SignerCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName', $false) -ne $publisher) {
        throw "Die Microsoft-Treibersignatur ist nicht bestätigt. Datei $([IO.Path]::GetFileName($Path)), Status $($sig.Status)."
    }
    return $sig
}

function Get-BridgeCatalogName([string] $InfPath) {
    # Nur eine vollständige Modell-ID vor Kommentar oder Zeilenende zählt.
    # Ein ähnlicher PID, eine Beschreibung oder ein auskommentierter Eintrag
    # genügt nicht. Bei mehrdeutigen Katalogen brechen wir ab.
    $lines = @(Get-Content -LiteralPath $InfPath | ForEach-Object { ($_ -split ';', 2)[0].Trim() })
    $pattern = '^[^=]+=\s*[^,]+,\s*"?'+ [regex]::Escape($hardwareId) + '"?\s*(,|$)'
    if (-not ($lines -match $pattern) -or -not ($lines -match '^Class\s*=\s*"?Net"?$')) {
        throw "Die INF enthält keinen passenden Netzwerkadapter mit $hardwareId."
    }
    $names = @($lines | ForEach-Object {
        if ($_ -match '^CatalogFile(?:\.NT(?:amd64)?)?\s*=\s*"?([a-z0-9_.-]+\.cat)"?$') { $Matches[1] }
    } | Sort-Object -Unique)
    if ($names.Count -ne 1) { throw 'Kein eindeutiger Windows-x64-Treiberkatalog in der INF.' }
    return $names[0]
}

function Get-ActiveBridgeDriver {
    # Die exakte ID muss in der Hardware-ID-Liste eines präsenten Netzgeräts
    # stehen. Instanzkennungen mit Seriennummer verlassen den Prozess nicht.
    $devices = @(Get-CimInstance -ClassName Win32_PnPEntity -Filter "PNPClass='Net' AND Present=True" |
        Where-Object { $_.HardwareID -contains $hardwareId })
    if ($devices.Count -ne 1) { throw 'Genau eine DWA-F18 mit aktivem Netzwerktreiber anschließen.' }
    $device = $devices[0]
    if ($device.Status -ne 'OK' -or $device.ConfigManagerErrorCode -ne 0) {
        throw "Windows meldet ein Geräteproblem (Code $($device.ConfigManagerErrorCode))."
    }
    $drivers = @(Get-CimInstance -ClassName Win32_PnPSignedDriver -Filter "DeviceClass='NET'" |
        Where-Object { $_.DeviceID -eq $device.DeviceID })
    if ($drivers.Count -ne 1 -or -not $drivers[0].IsSigned -or $drivers[0].InfName -notmatch '^oem[0-9]+\.inf\z') {
        throw 'Der DWA-F18 ist keine eindeutige signierte OEM-INF zugeordnet.'
    }
    $driver = $drivers[0]
    $infPath = Join-Path ([Environment]::GetFolderPath('Windows')) ('INF\' + $driver.InfName)
    $signature = Get-BridgeDriverSignature $infPath
    if ($signature.SignatureType -ne 'Catalog') { throw 'Keine Katalogsignatur für die aktive OEM-INF gefunden.' }
    [pscustomobject]@{
        InfName = $driver.InfName
        Version = $driver.DriverVersion
        Catalog = Get-BridgeCatalogName $infPath
        InfSHA256 = (Get-FileHash -LiteralPath $infPath -Algorithm SHA256).Hash
        Signer = $publisher
        Thumbprint = $signature.SignerCertificate.Thumbprint
    }
}

$active = Get-ActiveBridgeDriver
if ($PSCmdlet.ParameterSetName -eq 'Inspect') { return $active }
if ($ConfirmInf -ne $active.InfName) { throw 'Bestätigte INF weicht vom aktiven Treiber ab. Erneut mit -CheckOnly prüfen.' }
$principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Für den Export die PowerShell selbst als Administrator öffnen.'
}
$signTool = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe'
if (-not (Test-Path -LiteralPath $signTool -PathType Leaf)) {
    throw 'Für die Katalogprüfung fehlt SignTool aus dem Windows SDK 10.0.26100.0 (x64).'
}

# Keine Freigaben, vorhandenen Ordner, umgeleiteten Pfade oder Projektdateien.
# Nur der letzte Ordner wird neu angelegt. Auch bei Fehlern wird nichts gelöscht.
if ($Destination -notmatch '^[a-z]:\\' -or $Destination.Substring(2) -match '[:*?]' -or
    $Destination -match '[. ]($|\\)' -or $Destination.Contains('/')) {
    throw 'Einen absoluten lokalen Pfad für einen neuen Ordner angeben.'
}
$target = [IO.Path]::GetFullPath($Destination).TrimEnd('\')
$root = [IO.Path]::GetPathRoot($target)
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot)).TrimEnd('\')
if (-not $root -or [IO.DriveInfo]::new($root).DriveType -notin 'Fixed','Removable' -or
    $target.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $target)) {
    throw 'Ein neues lokales Ziel außerhalb des Projektordners wählen.'
}
$parent = [IO.Directory]::GetParent($target)
while ($null -ne $parent) {
    if (-not $parent.Exists -or ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Der übergeordnete Ordner muss existieren und darf keine Umleitung enthalten.'
    }
    $parent = $parent.Parent
}
$created = New-Item -ItemType Directory -Path $target
if ($created.FullName -ne $target -or ($created.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    @(Get-ChildItem -LiteralPath $target -Force).Count) { throw 'Das neue Ziel ist nicht eindeutig leer.' }

try {
    $pnp = Join-Path ([Environment]::SystemDirectory) 'pnputil.exe'
    & $pnp /export-driver $active.InfName $target | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "PnPUtil meldete Fehler $LASTEXITCODE." }
    $items = @(Get-ChildItem -LiteralPath $target -Recurse -Force)
    if ($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) {
        throw 'Unerwartete Umleitung im Export.'
    }
    $files = @($items | Where-Object { -not $_.PSIsContainer })
    $inf = @($files | Where-Object Extension -eq '.inf')
    $cat = @($files | Where-Object Extension -eq '.cat')
    if ($inf.Count -ne 1 -or $cat.Count -ne 1 -or -not ($files.Extension -contains '.sys') -or
        $inf[0].DirectoryName -ne $cat[0].DirectoryName -or $cat[0].Name -ne $active.Catalog -or
        (Get-FileHash -LiteralPath $inf[0].FullName -Algorithm SHA256).Hash -ne $active.InfSHA256 -or
        (Get-BridgeCatalogName $inf[0].FullName) -ne $active.Catalog) {
        throw 'Der Export ist unvollständig oder stimmt nicht mit der aktiven INF überein.'
    }
    $signature = Get-BridgeDriverSignature $cat[0].FullName
    if ($signature.SignerCertificate.Thumbprint -ne $active.Thumbprint) { throw 'Abweichender Katalogunterzeichner.' }
    # Eine gültige CAT allein beweist die Zugehörigkeit der Dateien nicht.
    # SignTool prüft jede Datei einschließlich INF und SYS gegen diese CAT.
    $members = @($files | Where-Object Extension -ne '.cat' | Select-Object -ExpandProperty FullName)
    & $signTool verify /kp /c $cat[0].FullName @members | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'SignTool konnte nicht alle Dateien dem signierten Katalog zuordnen.' }
    [pscustomobject]@{ InfName = $active.InfName; Version = $active.Version; Files = $files.Count; Destination = $target }
}
catch {
    throw "Sicherung nicht bestätigt. Den Zielordner nicht zur Installation verwenden. $($_.Exception.Message)"
}
