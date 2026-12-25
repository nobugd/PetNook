param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\assets')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $p.AddArc($X, $Y, $d, $d, 180, 90)
    $p.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $p.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $p.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-LeafPath {
    param([single]$X1, [single]$Y1, [single]$X2, [single]$Y2, [single]$X3, [single]$Y3, [single]$X4, [single]$Y4)
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $p.AddBezier($X1, $Y1, $X2, $Y2, $X3, $Y3, $X4, $Y4)
    $p.CloseFigure()
    return $p
}

function New-IconBytes {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $scale = [single]$Size / 256.0
    $g.ScaleTransform($scale, $scale)

    # Rounded forest tile
    $bgPath = New-RoundedRectPath -X 8 -Y 8 -W 240 -H 240 -R 58
    $bgRect = New-Object System.Drawing.RectangleF(8, 8, 240, 240)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bgRect,
        [System.Drawing.Color]::FromArgb(255, 52, 96, 80),
        [System.Drawing.Color]::FromArgb(255, 23, 55, 45),
        58.0)
    $g.FillPath($bgBrush, $bgPath)

    # Soft top glow
    $glow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(26, 255, 244, 218))
    $g.FillEllipse($glow, 30, -38, 196, 150)

    # Ground shadow
    $shadow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(58, 8, 24, 18))
    $g.FillEllipse($shadow, 62, 212, 132, 22)

    # Ears
    $cream = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 243, 220))
    $creamDeep = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 246, 226, 194))
    $earInner = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 178, 154))
    $g.FillEllipse($cream, 58, 82, 52, 58)
    $g.FillEllipse($cream, 146, 82, 52, 58)
    $g.FillEllipse($earInner, 73, 98, 24, 28)
    $g.FillEllipse($earInner, 159, 98, 24, 28)

    # Sprout leaves
    $leafLeft = New-LeafPath 126 92 110 58 78 46 56 54
    $leafRight = New-LeafPath 130 90 140 52 174 38 198 48
    $leafL = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 150, 193, 151))
    $leafR = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 185, 216, 168))
    $g.FillPath($leafL, $leafLeft)
    $g.FillPath($leafR, $leafRight)
    $stemPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 214, 232, 200), 6)
    $stemPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $stemPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($stemPen, 128, 118, 128, 82)

    # Body
    $bodyPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $bodyPath.AddBezier(128, 106, 178, 106, 212, 138, 212, 180)
    $bodyPath.AddBezier(212, 180, 212, 220, 176, 236, 128, 236)
    $bodyPath.AddBezier(128, 236, 80, 236, 44, 220, 44, 180)
    $bodyPath.AddBezier(44, 180, 44, 138, 78, 106, 128, 106)
    $bodyPath.CloseFigure()
    $bodyRect = New-Object System.Drawing.RectangleF(44, 106, 168, 132)
    $bodyBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $bodyRect,
        [System.Drawing.Color]::FromArgb(255, 255, 249, 236),
        [System.Drawing.Color]::FromArgb(255, 246, 227, 197),
        90.0)
    $g.FillPath($bodyBrush, $bodyPath)

    # Belly highlight
    $belly = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(170, 255, 253, 246))
    $g.FillEllipse($belly, 90, 196, 76, 36)

    # Cheeks
    $blush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(150, 240, 154, 132))
    $g.FillEllipse($blush, 66, 176, 28, 16)
    $g.FillEllipse($blush, 162, 176, 28, 16)

    # Eyes
    $ink = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 42, 56, 48))
    $g.FillEllipse($ink, 94, 158, 15, 20)
    $g.FillEllipse($ink, 147, 158, 15, 20)
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $g.FillEllipse($white, 98, 162, 5, 5)
    $g.FillEllipse($white, 151, 162, 5, 5)

    # Mouth (small omega)
    $mouthPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 58, 68, 60), 5)
    $mouthPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $mouthPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($mouthPen, 117, 184, 11, 10, 5, 165)
    $g.DrawArc($mouthPen, 128, 184, 11, 10, 10, 165)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()

    $ms.Dispose()
    $mouthPen.Dispose()
    $ink.Dispose()
    $white.Dispose()
    $blush.Dispose()
    $belly.Dispose()
    $bodyBrush.Dispose()
    $bodyPath.Dispose()
    $stemPen.Dispose()
    $leafL.Dispose()
    $leafR.Dispose()
    $leafLeft.Dispose()
    $leafRight.Dispose()
    $earInner.Dispose()
    $creamDeep.Dispose()
    $cream.Dispose()
    $shadow.Dispose()
    $glow.Dispose()
    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    return $bytes
}

if (-not (Test-Path $OutDir)) {
    New-Item -ItemType Directory -Path $OutDir | Out-Null
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = @()
foreach ($size in $sizes) {
    $images += ,@($size, (New-IconBytes -Size $size))
}

$icoPath = Join-Path $OutDir 'app.ico'
$stream = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)

$offset = 6 + (16 * $images.Count)
foreach ($entry in $images) {
    $size = [int]$entry[0]
    $data = [byte[]]$entry[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $writer.Write([byte]$dim)
    $writer.Write([byte]$dim)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$data.Length)
    $writer.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($entry in $images) {
    $writer.Write([byte[]]$entry[1])
}
$writer.Flush()
[System.IO.File]::WriteAllBytes($icoPath, $stream.ToArray())
$writer.Dispose()
$stream.Dispose()

# Standalone 256px preview
[System.IO.File]::WriteAllBytes((Join-Path $OutDir 'app-icon.png'), [byte[]]($images[$images.Count - 1][1]))

Write-Host "Icon written: $icoPath"
