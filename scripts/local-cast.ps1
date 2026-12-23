# Optional personal art is decoded only into the ignored local build.
$root=Split-Path -Parent $PSScriptRoot
$source=Join-Path $root 'ref\geralt'
if(!(Test-Path -LiteralPath $source)){return}
Add-Type -AssemblyName PresentationCore
$local=Join-Path $root 'build\local'
New-Item -ItemType Directory -Path $local -Force | Out-Null
$cards=@{Visitor='geraltingame (1).png';Aard='aard.webp';Igni='igni.jpg';Quen='quen.jpg';Yrden='yrden.jpg';Axii='axii.webp'}
foreach($name in $cards.Keys) {
    $path=Join-Path $source $cards[$name]
    if(!(Test-Path -LiteralPath $path)){continue}
    try {
        $image=New-Object System.Windows.Media.Imaging.BitmapImage
        $image.BeginInit()
        $image.CacheOption=[System.Windows.Media.Imaging.BitmapCacheOption]::OnLoad
        $image.DecodePixelWidth=280
        $image.UriSource=[uri]$path
        $image.EndInit()
        $encoder=New-Object System.Windows.Media.Imaging.PngBitmapEncoder
        $encoder.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($image))
        $stream=[IO.File]::Create((Join-Path $local "$name.png"))
        try { $encoder.Save($stream) } finally { $stream.Dispose() }
    } catch { Write-Warning "Optional portrait unavailable ($name)" }
}
