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

    # Kopfbügel und Visier mit Nasenausschnitt. Kleine Größen ohne Lichtreflexe.
    Add-Shape 'M4,31 Q6,7 25,7 H39 Q58,7 60,31 Z' '#0B1C35'
    Add-Shape 'M8,25 Q11,9 25,9 H39 Q53,9 56,25 H50 Q47,14 38,14 H26 Q17,14 14,25 Z' '#A6F8F1' '#47BDD7'
    Add-Shape 'M16,17 H48 Q60,17 62,30 L63,42 Q64,56 51,56 H43 C37,56 36,49 32,49 C28,49 27,56 21,56 H13 Q0,56 1,42 L2,30 Q4,17 16,17Z' '#0A1B33'
    Add-Shape 'M16,19 H48 Q59,19 60,31 L61,42 Q62,53 51,53 H44 C39,53 38,46 32,46 C26,46 25,53 20,53 H13 Q2,53 3,42 L4,31 Q5,19 16,19Z' '#93FFEA' '#0BD0BD'
    foreach ($x in 19,45) {
        $radius = if ($Size -le 24) { 7.5 } else { 6.5 }
        $dc.DrawEllipse([Windows.Media.SolidColorBrush]::new([Windows.Media.Color]'#0B2241'), $null, [Windows.Point]::new($x,36), $radius, $radius)
        if ($Size -ge 40) {
            $dc.DrawEllipse([Windows.Media.Brushes]::LightCyan, $null, [Windows.Point]::new($x-1.6,34.3), 1.65, 1.65)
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
