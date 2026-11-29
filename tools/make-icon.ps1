# Generates src\app.ico and the website favicons from the QUB mark.
# Usage (from the repository root):  powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$ink  = [System.Drawing.ColorTranslator]::FromHtml('#0C0F14')
$gold = [System.Drawing.ColorTranslator]::FromHtml('#A87C3A')

function New-Mark([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 64.0
    # Rounded square
    $r = 14 * $s
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, 2*$r, 2*$r, 180, 90)
    $path.AddArc($size - 2*$r, 0, 2*$r, 2*$r, 270, 90)
    $path.AddArc($size - 2*$r, $size - 2*$r, 2*$r, 2*$r, 0, 90)
    $path.AddArc(0, $size - 2*$r, 2*$r, 2*$r, 90, 90)
    $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush $ink), $path)
    # Q ring + tail
    $pen = New-Object System.Drawing.Pen $gold, ([single](6 * $s))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawEllipse($pen, [single](17*$s), [single](17*$s), [single](26*$s), [single](26*$s))
    $g.DrawLine($pen, [single](33*$s), [single](33*$s), [single](47*$s), [single](47*$s))
    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

# ---- ICO (PNG-compressed entries, Vista+) ----
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @()
foreach ($sz in $sizes) { $images += ,(Get-PngBytes (New-Mark $sz)) }

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $len = $images[$i].Length
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
}
foreach ($img in $images) { $bw.Write($img) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $root 'src\app.ico'), $out.ToArray())

# ---- Website favicons ----
(New-Mark 32).Save((Join-Path $root 'docs\assets\favicon-32.png'), [System.Drawing.Imaging.ImageFormat]::Png)
(New-Mark 180).Save((Join-Path $root 'docs\assets\apple-touch-icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
Write-Host "Icons written."
