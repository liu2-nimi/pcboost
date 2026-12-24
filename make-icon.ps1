$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$outPath = Join-Path $root 'src\app.ico'
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = New-Object System.Collections.ArrayList

foreach ($size in $sizes) {
    $bitmap = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $width = [single]$size
    $radius = [single]($size * 0.23)
    $diameter = [single]($radius * 2)
    $rect = New-Object System.Drawing.RectangleF(0, 0, $width, $width)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc([single]0, [single]0, $diameter, $diameter, [single]180, [single]90)
    $path.AddArc([single]($width - $diameter), [single]0, $diameter, $diameter, [single]270, [single]90)
    $path.AddArc([single]($width - $diameter), [single]($width - $diameter), $diameter, $diameter, [single]0, [single]90)
    $path.AddArc([single]0, [single]($width - $diameter), $diameter, $diameter, [single]90, [single]90)
    $path.CloseFigure()
    $background = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(126, 244, 232),
        [System.Drawing.Color]::FromArgb(37, 165, 235),
        [single]45)
    $graphics.FillPath($background, $path)
    $background.Dispose()
    $path.Dispose()

    $coords = @(
        @(0.64, 0.07), @(0.12, 0.56), @(0.43, 0.56), @(0.30, 0.94),
        @(0.90, 0.40), @(0.58, 0.40), @(0.72, 0.07)
    )
    $points = New-Object 'System.Drawing.PointF[]' $coords.Count
    for ($i = 0; $i -lt $coords.Count; $i++) {
        $points[$i] = New-Object System.Drawing.PointF(
            [single]($coords[$i][0] * $size), [single]($coords[$i][1] * $size))
    }
    $boltBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(5, 28, 43))
    $graphics.FillPolygon($boltBrush, $points)
    $boltBrush.Dispose()
    $graphics.Dispose()

    $memory = New-Object System.IO.MemoryStream
    $bitmap.Save($memory, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$images.Add($memory.ToArray())
    $memory.Dispose()
    $bitmap.Dispose()
}

$stream = [System.IO.File]::Create($outPath)
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $data = $images[$i]
    $dimension = if ($size -ge 256) { [byte]0 } else { [byte]$size }
    $writer.Write($dimension)
    $writer.Write($dimension)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$data.Length)
    $writer.Write([UInt32]$offset)
    $offset += $data.Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $data = $images[$i]
    $writer.Write($data, 0, $data.Length)
}
$writer.Dispose()
$stream.Dispose()
Write-Host "Icon written: $outPath"
