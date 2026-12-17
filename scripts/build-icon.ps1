# Draws the .Diff icon at several sizes and writes Assets\Diff.png and Assets\Diff.ico.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root "src\DecompDiff.App\Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

function New-Color([int]$r, [int]$g, [int]$b) {
    return [System.Drawing.Color]::FromArgb(255, $r, $g, $b)
}

function Add-RoundRect($path, [single]$x, [single]$y, [single]$w, [single]$h, [single]$radius) {
    $radius = [Math]::Min($radius, [Math]::Min($w, $h) / 2)
    $d = $radius * 2
    if ($d -lt 1) {
        $path.AddRectangle((New-Object System.Drawing.RectangleF $x, $y, $w, $h))
        return
    }
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
}

function New-DiffBitmap([int]$size) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $navy = New-Color 11 35 68
    $blue = New-Color 37 99 214
    $teal = New-Color 26 156 168
    $divider = New-Color 46 214 204
    $paper = New-Color 236 244 252
    $changed = New-Color 110 236 224
    $foldBlue = New-Color 143 186 255
    $foldTeal = New-Color 126 214 214

    $pad = [Math]::Max(1, $size * 0.055)
    $plate = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-RoundRect $plate $pad $pad ($size - 2 * $pad) ($size - 2 * $pad) ($size * 0.22)
    $brush = New-Object System.Drawing.SolidBrush $navy
    $graphics.FillPath($brush, $plate)
    $brush.Dispose()
    $plate.Dispose()

    $content = $size * 0.62
    $docH = $size * 0.50
    $gap = [Math]::Max(2, $size * 0.045)
    $docW = ($content - $gap) / 2
    $left = ($size - $content) / 2
    $top = ($size - $docH) / 2
    $radius = [Math]::Max(2, $size * 0.045)
    $detailed = $size -ge 48

    Draw-Document $graphics $left $top $docW $docH $radius $blue $foldBlue $paper $paper $detailed
    Draw-Document $graphics ($left + $docW + $gap) $top $docW $docH $radius $teal $foldTeal $paper $changed $detailed

    $barW = [Math]::Max(2, $size * 0.018)
    $barH = $docH * 0.62
    $barX = $size / 2 - $barW / 2
    $barY = ($size - $barH) / 2
    $bar = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-RoundRect $bar $barX $barY $barW $barH ($barW / 2)
    $barBrush = New-Object System.Drawing.SolidBrush $divider
    $graphics.FillPath($barBrush, $bar)
    $barBrush.Dispose()
    $bar.Dispose()
    $graphics.Dispose()
    return $bitmap
}

function Draw-Document($graphics, [single]$x, [single]$y, [single]$w, [single]$h, [single]$radius, $fill, $fold, $line, $middle, [bool]$detailed) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-RoundRect $path $x $y $w $h $radius
    $brush = New-Object System.Drawing.SolidBrush $fill
    $graphics.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()

    if ($detailed) {
        $foldSize = [Math]::Min($w, $h) * 0.22
        $points = @(
            (New-Object System.Drawing.PointF ($x + $w - $foldSize), $y),
            (New-Object System.Drawing.PointF ($x + $w), ($y + $foldSize * 0.15)),
            (New-Object System.Drawing.PointF ($x + $w - $foldSize), ($y + $foldSize))
        )
        $foldBrush = New-Object System.Drawing.SolidBrush $fold
        $graphics.FillPolygon($foldBrush, $points)
        $foldBrush.Dispose()
    }

    $lineH = [Math]::Max(1.5, $h * 0.075)
    $lineGap = $h * 0.16
    $lineY = $y + $h * 0.30
    $widths = @(0.62, 0.48, 0.40)
    for ($i = 0; $i -lt 3; $i++) {
        $color = $line
        if ($i -eq 1) { $color = $middle }
        $lw = $w * $widths[$i]
        $lx = $x + $w * 0.14
        $ly = $lineY + ($i * $lineGap)
        $linePath = New-Object System.Drawing.Drawing2D.GraphicsPath
        Add-RoundRect $linePath $lx $ly $lw $lineH ($lineH / 2)
        $lineBrush = New-Object System.Drawing.SolidBrush $color
        $graphics.FillPath($lineBrush, $linePath)
        $lineBrush.Dispose()
        $linePath.Dispose()
    }
}

function Convert-BitmapToDib([System.Drawing.Bitmap]$bitmap) {
    $width = $bitmap.Width
    $height = $bitmap.Height
    $rect = New-Object System.Drawing.Rectangle 0, 0, $width, $height
    $data = $bitmap.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
        $sourceStride = $data.Stride
        $source = New-Object byte[] ($sourceStride * $height)
        [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $source, 0, $source.Length)
    }
    finally {
        $bitmap.UnlockBits($data)
    }

    $rowBytes = $width * 4
    $xor = New-Object System.Collections.Generic.List[byte]
    for ($y = $height - 1; $y -ge 0; $y--) {
        $start = $y * $sourceStride
        for ($index = 0; $index -lt $rowBytes; $index++) {
            $xor.Add($source[$start + $index])
        }
    }

    $maskStride = [int]([Math]::Ceiling($width / 32.0) * 4)
    $mask = New-Object byte[] ($maskStride * $height)
    $imageBytes = $xor.Count + $mask.Length
    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $stream
    $writer.Write([uint32]40)
    $writer.Write([int32]$width)
    $writer.Write([int32]($height * 2))
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]0)
    $writer.Write([uint32]$imageBytes)
    $writer.Write([int32]0)
    $writer.Write([int32]0)
    $writer.Write([uint32]0)
    $writer.Write([uint32]0)
    $writer.Write($xor.ToArray())
    $writer.Write($mask)
    $writer.Flush()
    $bytes = $stream.ToArray()
    $writer.Dispose()
    $stream.Dispose()
    return $bytes
}

function Write-Icon([string]$path, $entries) {
    $count = $entries.Count
    $offset = 6 + (16 * $count)
    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $stream
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$count)
    foreach ($entry in $entries) {
        $dimension = [int]$entry.Size
        $widthByte = [byte]$(if ($dimension -ge 256) { 0 } else { $dimension })
        $writer.Write($widthByte)
        $writer.Write($widthByte)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$entry.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $entry.Bytes.Length
    }
    foreach ($entry in $entries) {
        [byte[]]$payload = $entry.Bytes
        $stream.Write($payload, 0, $payload.Length)
    }
    $writer.Flush()
    [System.IO.File]::WriteAllBytes($path, $stream.ToArray())
    $writer.Dispose()
    $stream.Dispose()
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$entries = New-Object System.Collections.Generic.List[object]
foreach ($size in $sizes) {
    $bitmap = New-DiffBitmap $size
    $pngStream = New-Object System.IO.MemoryStream
    $bitmap.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($size -eq 256) {
        [System.IO.File]::WriteAllBytes((Join-Path $assets "Diff.png"), $pngStream.ToArray())
    }
    $pngStream.Dispose()
    $entries.Add([pscustomobject]@{ Size = $size; Bytes = (Convert-BitmapToDib $bitmap) })
    $bitmap.Dispose()
}

$ico = Join-Path $assets "Diff.ico"
Write-Icon $ico $entries
Write-Host "PNG $(Join-Path $assets 'Diff.png')"
Write-Host "ICO $ico"
