[CmdletBinding()]
param([switch]$Remove)
# Per-user Start Menu shortcut so that typing "asistan" in Windows search finds the app.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$exe=Join-Path $root 'Asistan.exe'
$link=Join-Path ([Environment]::GetFolderPath('Programs')) 'Asistan.lnk'
$shell=New-Object -ComObject WScript.Shell
$exists=Test-Path -LiteralPath $link
if($exists){
    $target=$shell.CreateShortcut($link).TargetPath
    if(-not [string]::Equals($target,$exe,[StringComparison]::OrdinalIgnoreCase)){
        throw "Left untouched: $link points to '$target', not to '$exe'."
    }
}
if($Remove){
    if(-not $exists){Write-Output "Nothing to remove: $link does not exist.";return}
    Remove-Item -LiteralPath $link
    Write-Output "Removed $link"
    return
}
if(-not (Test-Path -LiteralPath $exe)){throw "Missing $exe. Run build.ps1 first."}
$shortcut=$shell.CreateShortcut($link)
$shortcut.TargetPath=$exe
$shortcut.WorkingDirectory=$root
$shortcut.Description='Asistan Mavi Chibi (Chibi Assistant)'
$shortcut.Save()
if($exists){Write-Output "Updated $link -> $exe"}else{Write-Output "Created $link -> $exe"}
