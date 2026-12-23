# A private full-length reference for the local articulated guest. Never pack it for distribution.
$root=Split-Path -Parent $PSScriptRoot
$source=Join-Path $root 'ref\geralt\geraltingame (1).jpg'
$local=Join-Path $root 'build\local'
if(Test-Path -LiteralPath $source -PathType Leaf){
    New-Item -ItemType Directory -Path $local -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination (Join-Path $local 'visitor-rig.jpg') -Force
}
