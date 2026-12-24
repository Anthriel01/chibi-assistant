# Slices the bundled sheets into build\cache so the app never has to decode a full sheet.
[CmdletBinding()]
param([string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Output){$Output=Join-Path $root 'build'}
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$tool=Join-Path $Output 'Pack.exe'
$cache=Join-Path $Output 'cache'
$fresh=Join-Path $Output ('cache-'+[Guid]::NewGuid().ToString('N'))
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /warn:4 /optimize+ /platform:x64 /r:System.Drawing.dll "/out:$tool" (Join-Path $root 'src\Stage\Art.cs') (Join-Path $PSScriptRoot 'Pack.cs')
if($LASTEXITCODE){throw 'Pack tool build failed'}
& $tool (Join-Path $root 'assets') $fresh
if($LASTEXITCODE){throw 'Packing frames failed'}
if(!(Test-Path -LiteralPath $cache)){
    Move-Item -LiteralPath $fresh -Destination $cache
    return
}
# A viewer may hold an old frame open. Never delete the live cache to publish a build.
# Install changed frames atomically before updating their sheet stamps.
$tmp=Get-Item -LiteralPath $fresh
$cache=(Get-Item -LiteralPath $cache).FullName
$files=Get-ChildItem -LiteralPath $fresh -File -Recurse | Sort-Object @{Expression={$_.Name -eq 'stamp.txt'}}
foreach($file in $files){
    $dest=Join-Path $cache ($file.FullName.Substring($tmp.FullName.Length+1))
    if(Test-Path -LiteralPath $dest){
        if((Get-FileHash -LiteralPath $dest).Hash -eq (Get-FileHash -LiteralPath $file.FullName).Hash){continue}
        [IO.File]::Replace($file.FullName,$dest,($file.FullName+'.old'))
    } else {
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
        [IO.File]::Move($file.FullName,$dest)
    }
}
if($tmp.Parent.FullName -eq (Get-Item -LiteralPath $Output).FullName -and $tmp.Name -match '^cache-[a-f0-9]{32}$'){
    [IO.Directory]::Delete($tmp.FullName,$true)
}
