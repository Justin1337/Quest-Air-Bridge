#Requires -Version 7.1
<#
  Lesender Vergleich vor und nach einem Hotspot-Test. Alle Kennungen bleiben
  im Arbeitsspeicher der aktuellen PowerShell. Ein Verbindungswechsel von
  „Getrennt“ zu „Aktiv“ ist normal und ändert die Adapteridentität nicht.
#>
[CmdletBinding()]
param([PSCustomObject]$Referenz)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-InventoryKey([string]$Identity) {
    if ([string]::IsNullOrWhiteSpace($Identity)) {
        throw 'Eine Gerätekennung fehlt. Kein belastbarer Vergleich möglich.'
    }
    $bytes = [Text.Encoding]::UTF8.GetBytes($Identity.ToUpperInvariant())
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
}

# Beide Windows-Ansichten getrennt betrachten. Nicht jedes Netzwerkgerät
# besitzt eine Schnittstelle. Umgekehrt können ausgeblendete Schnittstellen
# ohne Zuordnung zu einem derzeit angeschlossenen Gerät bestehen bleiben.
$devices = @(Get-PnpDevice -Class Net)
$present = @(Get-PnpDevice -Class Net -PresentOnly)
$interfaces = @(Get-NetAdapter -IncludeHidden)
if (!$devices.Count -or !$present.Count -or !$interfaces.Count) {
    throw 'Windows lieferte eine leere Adapterliste. Bitte die Prüfung wiederholen.'
}
$snapshot = [PSCustomObject]@{
    Schnittstellen = @($interfaces | ForEach-Object { Get-InventoryKey $_.InterfaceGuid })
    Netzwerkgeraete = @($devices | ForEach-Object { Get-InventoryKey $_.InstanceId })
    DavonVorhanden = @($present | ForEach-Object { Get-InventoryKey $_.InstanceId })
}
if (!$PSBoundParameters.ContainsKey('Referenz')) {
    return $snapshot
}

foreach ($key in 'Schnittstellen', 'Netzwerkgeraete', 'DavonVorhanden') {
    $before = @($Referenz.$key)
    $after = @($snapshot.$key)
    $delta = @(Compare-Object -ReferenceObject $before -DifferenceObject $after)
    [PSCustomObject]@{
        Bestand = $key
        Vorher = $before.Count
        Jetzt = $after.Count
        Neu = @($delta | Where-Object SideIndicator -eq '=>').Count
        Entfallen = @($delta | Where-Object SideIndicator -eq '<=').Count
    }
}
