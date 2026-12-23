$ErrorActionPreference='Stop'
$root=Join-Path (Split-Path -Parent $PSScriptRoot) 'build\dictation'
New-Item -ItemType Directory -Force -Path $root | Out-Null
function Get-VerifiedFile([string]$Url,[string]$Path,[string]$Hash) {
    if((Test-Path -LiteralPath $Path) -and (Get-FileHash -LiteralPath $Path).Hash -eq $Hash){ return }
    $temp=$Path+'.partial'
    curl.exe --fail --location --retry 3 --proto '=https' --output $temp $Url
    if($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $temp).Hash -ne $Hash){throw 'Download verification failed'}
    Move-Item -LiteralPath $temp -Destination $Path -Force
}
$archive=Join-Path (Split-Path -Parent $root) 'whisper.zip'
Get-VerifiedFile 'https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip' $archive 'ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b'
Get-VerifiedFile 'https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin' (Join-Path $root 'small.bin') 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'
Expand-Archive -LiteralPath $archive -DestinationPath $root -Force
Write-Host 'Whisper multilingual small Q5 ready.'
