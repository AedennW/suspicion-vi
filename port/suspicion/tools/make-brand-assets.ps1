# Builds the Suspicion VI S-mark icon: a dark midnight rounded tile with a
# cyan-to-lavender geometric S band. Writes the multi-size ICO and PNG
# previews into brand\, installs the ICO into both executables' asset folders,
# and writes the transparent S-mark PNGs used in-app. No external tools required.
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$brandDir = Join-Path $OutDir 'brand'
$launcherAssets = Join-Path $OutDir 'launcher-src\SuspicionLauncher\Assets'
$engineAssets = Join-Path $OutDir 'engine-src\crates\suspect-gpu\assets'

function New-RoundRectPath([System.Drawing.RectangleF]$Rect, [single]$Radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [single]($Radius * 2.0)
    $path.AddArc($Rect.X, $Rect.Y, $d, $d, 180, 90)
    $path.AddArc([single]($Rect.Right - $d), $Rect.Y, $d, $d, 270, 90)
    $path.AddArc([single]($Rect.Right - $d), [single]($Rect.Bottom - $d), $d, $d, 0, 90)
    $path.AddArc($Rect.X, [single]($Rect.Bottom - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Map-MarkPoint([double]$x, [double]$y, [double]$ox, [double]$oy, [double]$scale) {
    return New-Object System.Drawing.PointF([single]($ox + $x * $scale), [single]($oy + $y * $scale))
}

function Draw-SMark([System.Drawing.Graphics]$G, [System.Drawing.RectangleF]$Box) {
    # View box 42 x 46: a 9.6-unit band on two 9.0-radius arcs centred at (21, 14) and (21, 32), tangent at
    # (21, 23), upper terminal cut at -40 degrees and lower at 140 degrees; point-symmetric about (21, 23).
    $scale = [Math]::Min($Box.Width / 42.0, $Box.Height / 46.0)
    $ox = $Box.X + ($Box.Width - 42.0 * $scale) / 2.0
    $oy = $Box.Y + ($Box.Height - 46.0 * $scale) / 2.0

    $outline = New-Object System.Collections.Generic.List[System.Drawing.PointF]
    $addArc = {
        param([double]$cx, [double]$cy, [double]$r, [double]$a0, [double]$a1)
        $n = [Math]::Max(1, [Math]::Round([Math]::Abs($a1 - $a0) / 7.5))
        for ($i = 0; $i -le $n; $i++) {
            $a = ($a0 + ($a1 - $a0) * $i / $n) * [Math]::PI / 180.0
            $outline.Add((Map-MarkPoint ($cx + $r * [Math]::Cos($a)) ($cy + $r * [Math]::Sin($a)) $ox $oy $scale))
        }
    }
    & $addArc 21.0 14.0 13.8 -40.0 -270.0
    & $addArc 21.0 32.0 4.2 -90.0 140.0
    & $addArc 21.0 32.0 13.8 140.0 -90.0
    & $addArc 21.0 14.0 4.2 90.0 320.0

    $p0 = New-Object System.Drawing.PointF([single]$ox, [single]$oy)
    $p1 = New-Object System.Drawing.PointF([single]($ox + 42.0 * $scale), [single]($oy + 46.0 * $scale))
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p0, $p1,
        [System.Drawing.Color]::FromArgb(255, 0x3F, 0xE7, 0xFF),
        [System.Drawing.Color]::FromArgb(255, 0xB2, 0x8C, 0xFF))
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors[0] = [System.Drawing.Color]::FromArgb(255, 0x3F, 0xE7, 0xFF)
    $blend.Colors[1] = [System.Drawing.Color]::FromArgb(255, 0xEC, 0xF8, 0xFF)
    $blend.Colors[2] = [System.Drawing.Color]::FromArgb(255, 0xB2, 0x8C, 0xFF)
    $blend.Positions[0] = 0.0
    $blend.Positions[1] = 0.5
    $blend.Positions[2] = 1.0
    $grad.InterpolationColors = $blend
    $G.FillPolygon($grad, $outline.ToArray(), [System.Drawing.Drawing2D.FillMode]::Winding)
    $grad.Dispose()
}

function New-SuspicionBitmap([int]$Size, [bool]$Tile) {
    $ss = 4
    $px = $Size * $ss
    $bmp = New-Object System.Drawing.Bitmap($px, $px, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    if ($Tile) {
        # Midnight rounded tile with an aurora rim (cyan -> lavender), same face as Brand.DrawAppMark.
        $rad = [single]($px * 0.27)
        $tilePath = New-RoundRectPath (New-Object System.Drawing.RectangleF(0, 0, $px, $px)) $rad
        $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            (New-Object System.Drawing.RectangleF(0, 0, $px, $px)),
            [System.Drawing.Color]::FromArgb(255, 0x19, 0x23, 0x38),
            [System.Drawing.Color]::FromArgb(255, 0x06, 0x09, 0x12), 62.0)
        $g.FillPath($bg, $tilePath)
        $bg.Dispose()

        $stroke = [single][Math]::Max(1.0, $px * 0.040)
        $half = $stroke / 2.0
        $rimRect = New-Object System.Drawing.RectangleF($half, $half, [single]($px - $stroke), [single]($px - $stroke))
        $rimRad = [single]($rad - $half)
        if ($rimRad -lt 0) { $rimRad = 0 }
        $rimPath = New-RoundRectPath $rimRect $rimRad
        $rim = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rimRect,
            [System.Drawing.Color]::FromArgb(230, 0x3F, 0xE7, 0xFF),
            [System.Drawing.Color]::FromArgb(230, 0xB2, 0x8C, 0xFF), 45.0)
        $rimPen = New-Object System.Drawing.Pen($rim, $stroke)
        $g.DrawPath($rimPen, $rimPath)
        $rimPen.Dispose(); $rim.Dispose(); $rimPath.Dispose(); $tilePath.Dispose()

        $inset = $px * 0.205
        $box = New-Object System.Drawing.RectangleF([single]$inset, [single]($inset * 0.92),
            [single]($px - 2.0 * $inset), [single]($px - 2.0 * $inset * 0.92))
    } else {
        $margin = 0.06 * $px
        $box = New-Object System.Drawing.RectangleF([single]$margin, [single]$margin,
            [single]($px - 2.0 * $margin), [single]($px - 2.0 * $margin))
    }

    Draw-SMark $g $box
    $g.Dispose()

    $out = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g2 = [System.Drawing.Graphics]::FromImage($out)
    $g2.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g2.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g2.DrawImage($bmp, 0, 0, $Size, $Size)
    $g2.Dispose()
    $bmp.Dispose()
    return $out
}

function Get-PngBytes([System.Drawing.Bitmap]$Bitmap) {
    $ms = New-Object System.IO.MemoryStream
    $Bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return $ms.ToArray()
}

function Write-IcoFromEntries([string]$Path, $Entries, [int[]]$Sizes) {
    $fs = [System.IO.File]::Create($Path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$Entries.Count)
        $offset = 6 + 16 * $Entries.Count
        foreach ($p in $Entries) {
            $s = [int]$p[0]; $bytes = [byte[]]$p[1]
            $w = if ($s -ge 256) { 0 } else { $s }
            $bw.Write([byte]$w); $bw.Write([byte]$w); $bw.Write([byte]0); $bw.Write([byte]0)
            $bw.Write([uint16]1); $bw.Write([uint16]32)
            $bw.Write([uint32]$bytes.Length); $bw.Write([uint32]$offset)
            $offset += $bytes.Length
        }
        foreach ($p in $Entries) { $bw.Write([byte[]]$p[1]) }
        $bw.Flush()
    } finally {
        $bw.Dispose(); $fs.Dispose()
    }
}

if (!(Test-Path -LiteralPath $brandDir)) { New-Item -ItemType Directory -Path $brandDir -Force | Out-Null }
foreach ($d in @($launcherAssets, $engineAssets)) {
    if (!(Test-Path -LiteralPath $d)) { New-Item -ItemType Directory -Path $d -Force | Out-Null }
}

# Multi-size application icon: midnight tile + S mark.
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$entries = @()
foreach ($s in $sizes) {
    $bmp = New-SuspicionBitmap $s $true
    try {
        $entries += , @($s, (Get-PngBytes $bmp))
    } finally {
        $bmp.Dispose()
    }
}
$icoPath = Join-Path $brandDir 'suspicion.ico'
Write-IcoFromEntries $icoPath $entries $sizes
Write-Output "ico: $icoPath ($((Get-Item $icoPath).Length) bytes)"

foreach ($s in @(256, 512)) {
    $bmp = New-SuspicionBitmap $s $true
    try {
        $pngPath = Join-Path $brandDir "suspicion-icon-$s.png"
        $bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Output "png: $pngPath"
    } finally {
        $bmp.Dispose()
    }
}

# Install the application icon into both executables' asset folders.
foreach ($dest in @(
        (Join-Path $launcherAssets 'suspicion.ico'),
        (Join-Path $engineAssets 'suspicion.ico'))) {
    Copy-Item -LiteralPath $icoPath -Destination $dest -Force
    Write-Output "ico: $dest ($((Get-Item $dest).Length) bytes)"
}

# Transparent S-mark PNGs for in-app surfaces.
foreach ($s in @(256, 512)) {
    $bmp = New-SuspicionBitmap $s $false
    try {
        $outPath = Join-Path $launcherAssets "suspicion-mark-$s.png"
        $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Output "png: $outPath"
        if ($s -eq 256) {
            $engineOut = Join-Path $engineAssets 'suspicion-mark-256.png'
            $bmp.Save($engineOut, [System.Drawing.Imaging.ImageFormat]::Png)
            Write-Output "png: $engineOut"
        }
    } finally {
        $bmp.Dispose()
    }
}

Write-Output 'done'
