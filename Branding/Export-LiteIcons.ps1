#Requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing.Common
$Root = Split-Path $PSScriptRoot -Parent
$Master = Join-Path $PSScriptRoot 'death-hand-lite-master.png'
$Windows = Join-Path $Root 'Client/assets/death_hand_lite.ico'
$Android = Join-Path $PSScriptRoot 'Android/death_hand_lite_adaptive_foreground.png'
$Source = [Drawing.Bitmap]::FromFile($Master)
if ($Source.Width -ne $Source.Height) { $Source.Dispose(); throw 'Use a square launcher-icon master.' }

function Render-Master([int]$Size, [double]$Inset, [bool]$Rounded) {
    $Image = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $G = [Drawing.Graphics]::FromImage($Image)
    try {
        $G.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $G.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $G.Clear([Drawing.Color]::Transparent)
        $Offset = [int][Math]::Round($Inset * $Size)
        $Width = $Size - 2 * $Offset
        $G.DrawImage($Source, $Offset, $Offset, $Width, $Width)
    } finally { $G.Dispose() }

    if ($Rounded) {
        $Radius = $Size * 0.20
        for ($Y = 0; $Y -lt $Size; $Y++) {
            for ($X = 0; $X -lt $Size; $X++) {
                $Dx = [Math]::Max(0.0, [Math]::Abs($X + 0.5 - $Size * 0.5) - ($Size * 0.5 - $Radius))
                $Dy = [Math]::Max(0.0, [Math]::Abs($Y + 0.5 - $Size * 0.5) - ($Size * 0.5 - $Radius))
                $A = [int][Math]::Clamp(255.0 * ($Radius + 0.5 - [Math]::Sqrt($Dx*$Dx + $Dy*$Dy)), 0.0, 255.0)
                if ($A -lt 255) { $p = $Image.GetPixel($X,$Y); $Image.SetPixel($X,$Y,[Drawing.Color]::FromArgb($A,$p.R,$p.G,$p.B)) }
            }
        }
    } else {
        $Feather = $Size * 0.06
        for ($Y = $Offset; $Y -lt $Size-$Offset; $Y++) {
            for ($X = $Offset; $X -lt $Size-$Offset; $X++) {
                $Edge = [Math]::Min([Math]::Min($X-$Offset,$Size-$Offset-1-$X),[Math]::Min($Y-$Offset,$Size-$Offset-1-$Y))
                if ($Edge -ge $Feather) { continue }
                $p = $Image.GetPixel($X,$Y)
                $A = [int][Math]::Round($p.A * $Edge / $Feather)
                $Image.SetPixel($X,$Y,[Drawing.Color]::FromArgb($A,$p.R,$p.G,$p.B))
            }
        }
    }
    return $Image
}

try {
    $Frames = @(
        foreach ($Size in @(16,24,32,48,64,128,256)) {
            $Image = Render-Master $Size 0 $true
            $Stream = [IO.MemoryStream]::new()
            try {
                $Image.Save($Stream,[Drawing.Imaging.ImageFormat]::Png)
                [pscustomobject]@{Size=$Size; Bytes=$Stream.ToArray()}
            } finally { $Stream.Dispose(); $Image.Dispose() }
        }
    )
    $Writer = [IO.BinaryWriter]::new([IO.File]::Create($Windows))
    try {
        $Writer.Write([uint16]0); $Writer.Write([uint16]1); $Writer.Write([uint16]$Frames.Count)
        $FileOffset = 6 + 16 * $Frames.Count
        foreach ($Frame in $Frames) {
            $ShortSize = [byte]($Frame.Size % 256)
            $Writer.Write($ShortSize); $Writer.Write($ShortSize)
            $Writer.Write([uint16]0); $Writer.Write([uint16]1); $Writer.Write([uint16]32)
            $Writer.Write([uint32]$Frame.Bytes.Length); $Writer.Write([uint32]$FileOffset)
            $FileOffset += $Frame.Bytes.Length
        }
        foreach ($Frame in $Frames) { $Writer.Write([byte[]]$Frame.Bytes) }
    } finally { $Writer.Dispose() }

    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Android)) | Out-Null
    $Foreground = Render-Master 432 0.14 $false
    try { $Foreground.Save($Android,[Drawing.Imaging.ImageFormat]::Png) } finally { $Foreground.Dispose() }
} finally { $Source.Dispose() }
