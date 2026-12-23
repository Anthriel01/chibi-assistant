# Slices the bundled sheets into build\cache so the app never has to decode a full sheet.
[CmdletBinding()]
param([string]$Output)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(!$Output){$Output=Join-Path $root 'build'}
New-Item -ItemType Directory -Force -Path $Output | Out-Null
$tool=Join-Path $Output 'Pack.exe'
$cache=Join-Path $Output 'cache'
$fresh=Join-Path $Output 'cache.new'
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /warn:4 /optimize+ /platform:x64 /r:System.Drawing.dll "/out:$tool" (Join-Path $root 'src\Stage\Art.cs') (Join-Path $PSScriptRoot 'Pack.cs')
if($LASTEXITCODE){throw 'Pack tool build failed'}
if(Test-Path -LiteralPath $fresh){Remove-Item -LiteralPath $fresh -Recurse -Force}
& $tool (Join-Path $root 'assets') $fresh
if($LASTEXITCODE){throw 'Packing frames failed'}
# Swap only after a complete run, so a failure keeps the previous cache.
if(Test-Path -LiteralPath $cache){Remove-Item -LiteralPath $cache -Recurse -Force}
Move-Item -LiteralPath $fresh -Destination $cache