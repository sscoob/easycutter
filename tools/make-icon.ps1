# Draws the EasyCutter icon (black tile, two yellow trim handles, white playhead) into src\icon.ico.
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$sizes = 16, 32, 48, 256
$pngs = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($s * 0.22); $d = $r * 2; $m = [single]($s - 1)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $d, $d, 180, 90); $path.AddArc($m - $d, 0, $d, $d, 270, 90)
    $path.AddArc($m - $d, $m - $d, $d, $d, 0, 90); $path.AddArc(0, $m - $d, $d, $d, 90, 90); $path.CloseFigure()
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 11, 11, 11))), $path)
    $acc = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 204, 0))
    $sel = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(90, 255, 204, 0))
    $bw = [single][Math]::Max(2, $s * 0.12); $top = [single]($s * 0.22); $h = [single]($s * 0.56)
    $x1 = [single]($s * 0.22); $x2 = [single]($s * 0.78 - $bw)
    $g.FillRectangle($sel, $x1, [single]($s * 0.32), $x2 - $x1, [single]($s * 0.36))
    $g.FillRectangle($acc, $x1, $top, $bw, $h)
    $g.FillRectangle($acc, $x2, $top, $bw, $h)
    $pw = [single][Math]::Max(1, $s * 0.05)
    $g.FillRectangle([System.Drawing.Brushes]::White, [single]($s * 0.5 - $pw / 2), [single]($s * 0.28), $pw, [single]($s * 0.44))
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256) { $bmp.Save((Join-Path $root 'docs\icon.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
    $pngs += , $ms.ToArray()
}
# ICO container with PNG entries.
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$b); $w.Write([byte]$b); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $root 'src\icon.ico'), $out.ToArray())
Write-Output "icon written"
