# Uygulama simgesini (app.ico) üretir: koyu yuvarlak kare üzerinde sarı güneş.
# Kullanım: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
param([string]$Out = (Join-Path $PSScriptRoot '..\app.ico'))

Add-Type -AssemblyName System.Drawing

function New-SunPng([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $r = [float]($s * 0.22)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $m = [float]($s * 0.04); $w = [float]($s - 2 * $m); $d = 2 * $r
    $path.AddArc($m, $m, $d, $d, 180, 90)
    $path.AddArc($m + $w - $d, $m, $d, $d, 270, 90)
    $path.AddArc($m + $w - $d, $m + $w - $d, $d, $d, 0, 90)
    $path.AddArc($m, $m + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.PointF]::new(0,0)), ([System.Drawing.PointF]::new($s,$s)), ([System.Drawing.Color]::FromArgb(45,52,70)), ([System.Drawing.Color]::FromArgb(22,25,35))
    $g.FillPath($bg, $path)

    $sun = [System.Drawing.Color]::FromArgb(255, 196, 46)
    $c = $s / 2.0
    $pen = New-Object System.Drawing.Pen $sun, ([Math]::Max(1.5, $s / 14.0))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    for ($i = 0; $i -lt 8; $i++) {
        $a = $i * [Math]::PI / 4
        $r1 = $s * 0.27; $r2 = $s * 0.38
        $g.DrawLine($pen, [float]($c + [Math]::Cos($a) * $r1), [float]($c + [Math]::Sin($a) * $r1),
                          [float]($c + [Math]::Cos($a) * $r2), [float]($c + [Math]::Sin($a) * $r2))
    }
    $cr = $s * 0.17
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $sun), [float]($c - $cr), [float]($c - $cr), [float](2 * $cr), [float](2 * $cr))
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { ,(New-SunPng $s) }

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
Write-Host "Simge yazıldı: $Out"
