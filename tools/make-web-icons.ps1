# Makes the website's icon files from the app's own icon (src/RommFrontend.Desktop/Assets/app-1024.png):
# resized copies for the header, the browser tab, phones' home screens and link previews, and a favicon.ico.
#
#   ./tools/make-web-icons.ps1

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'src/RommFrontend.Desktop/Assets/app-1024.png'
$out = Join-Path $root 'src/RommClient.Web/wwwroot/img'
New-Item -ItemType Directory -Force $out | Out-Null

function Save-Resized([System.Drawing.Image]$image, [int]$size, [string]$path) {
    $bitmap = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.DrawImage($image, 0, 0, $size, $size)
    $g.Dispose()
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
}

$image = [System.Drawing.Image]::FromFile($source)
try {
    foreach ($size in 32, 48, 64, 128, 180, 192, 512) { Save-Resized $image $size (Join-Path $out "icon-$size.png") }
} finally { $image.Dispose() }

# favicon.ico: a container holding the 32 and 48 pixel PNGs.
$images = foreach ($size in 32, 48) { , @($size, [IO.File]::ReadAllBytes((Join-Path $out "icon-$size.png"))) }
$stream = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $stream
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $w.Write([byte]$i[0]); $w.Write([byte]$i[0]); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$offset)
    $offset += $i[1].Length
}
foreach ($i in $images) { $w.Write($i[1]) }
[IO.File]::WriteAllBytes((Join-Path $root 'src/RommClient.Web/wwwroot/favicon.ico'), $stream.ToArray())
$w.Dispose()

Get-ChildItem $out -Filter 'icon-*.png' | ForEach-Object { '{0,-14} {1,8:N0} bytes' -f $_.Name, $_.Length }
