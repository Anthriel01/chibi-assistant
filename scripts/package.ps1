# Package only the application, reviewed artwork and optional setup scripts.
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dist=Join-Path $root 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$stage=Join-Path $dist ('stage-'+[Guid]::NewGuid().ToString('N'))
$app=Join-Path $stage 'build'
$art=Join-Path $app 'assets'
$tools=Join-Path $stage 'scripts'
New-Item -ItemType Directory -Path $art,$tools | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'Asistan.exe') -Destination $stage
foreach($file in 'ChibiAssistant.exe','Chibi.Vosk.exe'){
    Copy-Item -LiteralPath (Join-Path $root "build\$file") -Destination $app
}
foreach($file in 'setup-voice.ps1','setup-dictation.ps1'){
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $tools
}
foreach($file in 'Mavi\hero','Mavi\action','Poyraz\hero','Kivilcim\hero','Kivilcim\action','guests','duel','spells','dragon','cat','rabbit','raven','pizza','fox','dante','geralt','nel','little-nel','mango'){
    $dest=Join-Path $art "$file.png"
    New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $root "assets\$file.png") -Destination $dest
}
& (Join-Path $root 'build\Pack.exe') $art (Join-Path $app 'cache')
if($LASTEXITCODE){throw 'Art packaging failed'}
@'
Chibi Assistant · Windows x64
Arşivi bir klasöre çıkar. Asistan.exe uygulamasını başlat.
Saatin yanındaki T ile yaz, Enter ile onayla. T3 Code kapalıysa açılır. Her taslak Scratch içinde Sonnet 5.6 High ile yeni bir sohbet başlatır.
Mikrofon ve T simgeleri görünmüyorsa bildirim alanındaki ^ menüsüne bak.
Sağ tıklayarak barı gizleyebilir, karakterin altına taşıyabilir veya sabitlemeyi kaldırabilirsin.
Her açılışta ses bu bilgisayarda çözümlenir. AGY'yi ayrıca seçip onaylarsan dikte sesi Google'a gider.
Mikrofonu kullanmak için önce arşivi çıkardığın klasörde PowerShell üzerinden iki kurulumu çalıştır.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\setup-voice.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\setup-dictation.ps1
Mikrofona bir kez tıkla ve Mavi diye seslen. Çift tık tek sefer dinler. X mikrofonu kapatır.
'@ | Set-Content -LiteralPath (Join-Path $stage 'BASLA.txt') -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
$out=Join-Path $dist ("chibi-assistant-win-x64-"+(Get-Date -Format 'yyyyMMdd-HHmmss')+'.zip')
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$out)
Write-Output $out

