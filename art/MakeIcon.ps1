# Rebuild the geometric mark using Windows PowerShell.
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 128,128
$graphics = [Drawing.Graphics]::FromImage($bmp)
$graphics.SmoothingMode = 'AntiAlias'
$graphics.Clear([Drawing.Color]::FromArgb(15,20,26))
foreach ($offset in 0,38) {
    $brush = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(185,248,99))
    $xy = @(16,28,44,28,68,64,44,100,16,100,40,64)
    $poly = for ($i=0; $i -lt $xy.Count; $i+=2) {
        New-Object Drawing.Point ($xy[$i]+$offset),$xy[$i+1]
    }
    $graphics.FillPolygon($brush,[Drawing.Point[]]$poly)
    $brush.Dispose()
}
$graphics.Dispose()
$mem = New-Object IO.MemoryStream
$bmp.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
$writer = New-Object IO.BinaryWriter ([IO.File]::Create((Join-Path $PSScriptRoot 'FFG.ico')))
$writer.Write([byte[]]@(0,0,1,0,1,0,128,128,0,0,1,0,32,0))
$writer.Write([int]$mem.Length)
$writer.Write([int]22)
$writer.Write($mem.ToArray())
$writer.Dispose()
$mem.Dispose()
