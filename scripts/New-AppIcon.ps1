# Regenerates assets/app.ico (a battery glyph) at the standard Windows icon sizes.
# Run from the repository root: powershell -File scripts/New-AppIcon.ps1
Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 32.0
    $body = New-Object System.Drawing.RectangleF (2 * $s), (8 * $s), (25 * $s), (16 * $s)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 0x2D, 0x8C, 0xFF)), ([Math]::Max(1.5, 2.2 * $s))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = 3 * $s
    $path.AddArc($body.X, $body.Y, $r * 2, $r * 2, 180, 90)
    $path.AddArc($body.Right - $r * 2, $body.Y, $r * 2, $r * 2, 270, 90)
    $path.AddArc($body.Right - $r * 2, $body.Bottom - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc($body.X, $body.Bottom - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    $g.DrawPath($pen, $path)

    $fill = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x30, 0xC0, 0x6A))
    $g.FillRectangle($fill, 5.5 * $s, 11.5 * $s, 13 * $s, 9 * $s)
    $tip = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0x2D, 0x8C, 0xFF))
    $g.FillRectangle($tip, 27.5 * $s, 13 * $s, 2.5 * $s, 6 * $s)
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Flush()

$target = Join-Path $PSScriptRoot '..\assets\app.ico'
New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
[System.IO.File]::WriteAllBytes((Resolve-Path (Split-Path $target)).Path + '\app.ico', $out.ToArray())
Write-Host "Wrote $target"
