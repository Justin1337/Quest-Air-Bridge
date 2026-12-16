#Requires -Version 7.1
# Optionaler Neuaufbau des mitgelieferten Symbols unter Windows mit pwsh -STA.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function New-HeadsetFrame([int]$Size) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($Size/64, $Size/64))

    function Add-Shape([string]$Path, [string]$Color, [string]$Bottom = '') {
        $brush = if ($Bottom) {
            [Windows.Media.LinearGradientBrush]::new([Windows.Media.Color]$Color, [Windows.Media.Color]$Bottom, 75.0)
        } else { [Windows.Media.SolidColorBrush]::new([Windows.Media.Color]$Color) }
        $dc.DrawGeometry($brush, $null, [Windows.Media.Geometry]::Parse($Path))
    }

    # Kopfband mit Mittelschlaufe, innenliegendes Polster und seitliche Halter.
    Add-Shape 'M3,32 Q4,6 25,6 H39 Q60,6 61,32 Z' '#0A192C'
    Add-Shape 'M6,27 Q8,8 25,8 H39 Q56,8 58,27 H53 Q51,13 38,13 H26 Q13,13 11,27 Z' '#FBFFFF' '#97ADBF'
    Add-Shape 'M21,18 L22,8 Q22,4 26,4 H38 Q42,4 42,8 L43,18 Z' '#11243B'
    Add-Shape 'M24,18 L24.5,8 Q24.5,6 27,6 H37 Q39.5,6 39.5,8 L40,18 Z' '#FDFEFF' '#ADC1D3'
    if ($Size -ge 48) {
        Add-Shape 'M26,8 H38 L38.2,9 H25.8 Z' '#FFFFFF'
    }
    Add-Shape 'M9,42 H55 V48 Q54,59 44,59 C37,59 37,53 32,53 C27,53 27,59 20,59 Q10,59 9,48 Z' '#071628'
    Add-Shape 'M12,47 H52 Q51,56 44,56 C38,56 38,51 32,51 C26,51 26,56 20,56 Q13,56 12,47 Z' '#0C1C30' '#30445C'
    Add-Shape 'M1,25 Q1,21 7,21 H57 Q63,21 63,25 V36 Q63,40 57,40 H7 Q1,40 1,36 Z' '#0A1B31'
    Add-Shape 'M2.5,25 Q2.5,23 6,23 H58 Q61.5,23 61.5,25 V36 Q61.5,38 58,38 H6 Q2.5,38 2.5,36 Z' '#F4FAFF' '#8DA6BD'

    # Gewölbte Front, unten durch einen schmalen Schatten vom Polster abgesetzt.
    Add-Shape 'M4,26 C5,16 11,14 19,13 Q32,11 45,13 C53,14 59,16 60,26 L61,38 Q62,51 51,53 Q45,54 39,52 Q32,49 25,52 Q19,54 13,53 Q2,51 3,38 Z' '#081A30'
    Add-Shape 'M6,26 C7,18 12,16 20,15 Q32,13 44,15 C52,16 57,18 58,26 L59,38 Q60,49 51,50 Q45,51 39,49 Q32,46 25,49 Q19,51 13,50 Q4,49 5,38 Z' '#EDF5FB' '#8DA8C2'
    Add-Shape 'M7,27 C8,19 13,17 20,16 Q32,14 44,16 C51,17 56,19 57,27 L57.5,37 Q58,46 50,47 Q45,48 39,46 Q32,44 25,46 Q19,48 14,47 Q6,46 6.5,37 Z' '#FFFFFF' '#DAE5F0'
    if ($Size -ge 48) {
        Add-Shape 'M10,23 C14,14 49,13 54,23 C47,17 18,17 10,23 Z' '#FFFFFF'
        Add-Shape 'M19,49 Q32,44 45,49 Q32,46.6 19,49 Z' '#61E1D2'
    }

    # Alle drei Sensorschächte auf echte Pixel ausrichten. Bei 16 px bleiben
    # zwei volle dunkle Pixel pro Schacht und zwei helle Pixel dazwischen.
    $unit = 64.0 / $Size
    $width = [Math]::Max(2, [int][Math]::Round($Size * 0.091))
    $height = [int][Math]::Round($Size * 0.285)
    if (($Size - $height) % 2 -ne 0) { $height++ }
    $step = [int][Math]::Round($Size * 0.244)
    foreach ($index in -1,0,1) {
        $x = 32 + $index * $step * $unit
        $r = $width * $unit / 2
        $h = $height * $unit / 2
        if ($Size -ge 48) {
            $rim = [Windows.Rect]::new(($x-$r-0.65), (32-$h-0.65), (2*$r+1.3), (2*$h+1.3))
            $dc.DrawRoundedRectangle([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#A5B6C7'), $null, $rim, ($r+0.65), ($r+0.65))
        }
        $slot = [Windows.Rect]::new(($x-$r), (32-$h), (2*$r), (2*$h))
        $dc.DrawRoundedRectangle([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#060E19'), $null, $slot, $r, $r)
        if ($Size -ge 64) {
            foreach ($y in 27,37) {
                $dc.DrawEllipse([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#1D3047'), $null, [Windows.Point]::new($x,$y), 1.94, 1.94)
                $dc.DrawEllipse([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#060B12'), $null, [Windows.Point]::new($x,$y), 1.39, 1.39)
                $dc.DrawEllipse([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#7BDCCD'), $null, [Windows.Point]::new(($x-0.43), ($y-0.55)), 0.46, 0.46)
            }
        }
    }
    $dc.Pop()
    $dc.Close()
    $frame = [Windows.Media.Imaging.RenderTargetBitmap]::new($Size, $Size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $frame.Render($visual)
    return $frame
}

# Standard-ICO mit verlustlosen PNG-Einträgen für Windows 10 und 11.
$frames = foreach ($size in 256,128,96,64,48,40,32,24,20,16) {
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create((New-HeadsetFrame $size)))
    $stream = [IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        [pscustomobject]@{ Size = $size; Data = $stream.ToArray() }
    } finally { $stream.Dispose() }
}

$output = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($output)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $side = [byte]($frame.Size % 256)
        $writer.Write([byte[]]@($side, $side, 0, 0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Data.Length)
        $writer.Write([uint32]$offset)
        $offset += $frame.Data.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Data) }
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'Assets\QuestAirBridge.ico'), $output.ToArray())
} finally { $writer.Dispose() }
