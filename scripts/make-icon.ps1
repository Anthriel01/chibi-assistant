# Builds assets\asistan.ico from the head of Mavi's first pose. Run again after changing that artwork.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent $PSScriptRoot
$sheet=New-Object System.Drawing.Bitmap (Join-Path $root 'assets\Mavi\hero.png')
try {
    $unit=$sheet.Width/1254.0
    $source=New-Object System.Drawing.RectangleF (90*$unit),(3*$unit),(200*$unit),(200*$unit)
    $sizes=16,20,24,32,48,64,128,256
    $images=@()
    foreach($size in $sizes){
        $bitmap=New-Object System.Drawing.Bitmap $size,$size,([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g=[System.Drawing.Graphics]::FromImage($bitmap)
        $g.InterpolationMode='HighQualityBicubic';$g.PixelOffsetMode='HighQuality';$g.SmoothingMode='AntiAlias'
        # Clip below the chin so the shoulders do not end in a hard line.
        $path=New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddEllipse([single](-.08*$size),[single](-.3*$size),[single](1.16*$size),[single](1.24*$size))
        $g.SetClip($path)
        $g.DrawImage($sheet,(New-Object System.Drawing.RectangleF 0,0,$size,$size),$source,[System.Drawing.GraphicsUnit]::Pixel)
        $g.Dispose();$path.Dispose()
        $stream=New-Object IO.MemoryStream
        $bitmap.Save($stream,[System.Drawing.Imaging.ImageFormat]::Png);$bitmap.Dispose()
        $images+=,$stream.ToArray()
    }
    $file=New-Object IO.MemoryStream
    $w=New-Object IO.BinaryWriter $file
    $w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++){
        $edge=[byte]($sizes[$i]%256)
        $w.Write($edge);$w.Write($edge);$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32)
        $w.Write([uint32]$images[$i].Length);$w.Write([uint32]$offset);$offset+=$images[$i].Length
    }
    foreach($image in $images){$w.Write([byte[]]$image)}
    $w.Flush()
    [IO.File]::WriteAllBytes((Join-Path $root 'assets\asistan.ico'),$file.ToArray())
} finally {$sheet.Dispose()}
Write-Output 'assets\asistan.ico'
