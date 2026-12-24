[CmdletBinding()]
param([switch]$Voice,[switch]$Run,[switch]$Test)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    New-Item -ItemType Directory -Force -Path build | Out-Null
    $options=@('/nologo','/warn:4','/optimize+','/platform:x64','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    $files=@(Get-ChildItem -LiteralPath src -Recurse -Filter *.cs | Select-Object -ExpandProperty FullName)
    & $csc @options /target:winexe /win32icon:assets\asistan.ico /out:build\ChibiAssistant.exe @files
    if($LASTEXITCODE){throw 'Application build failed'}
    & $csc @options /target:winexe /win32icon:assets\asistan.ico /out:Asistan.exe scripts\Launcher.cs
    if($LASTEXITCODE){throw 'Launcher build failed'}
    & $csc @options /out:build\Chibi.Vosk.exe scripts\RecognizerHost.cs src\Voice\VoskNative.cs src\Voice\VoiceException.cs src\Voice\VoicePaths.cs src\Voice\SessionRecognizer.cs
    if($LASTEXITCODE){throw 'Recognizer host build failed'}
    Copy-Item -LiteralPath assets -Destination build -Recurse -Force
    & .\scripts\pack.ps1
    if($Voice){
        & .\scripts\setup-voice.ps1
        & .\scripts\setup-dictation.ps1
    }
    if($Test){
        foreach($suite in @('BridgeTests','DictationTests','StageTests','AtlasTests','HudTests')){
            $suiteFiles=@("tests\$suite.cs")
            if($suite -eq 'StageTests'){ $suiteFiles+=@('tests\DuelTests.cs','tests\ReunionTests.cs','tests\PortalTests.cs') }
            & $csc @options "/main:$(if ($suite -eq 'BridgeTests'){'Chibi.'})$suite" "/out:build\$suite.exe" @files @suiteFiles
            if($LASTEXITCODE){throw "$suite build failed"}
            & ".\build\$suite.exe"
            if($LASTEXITCODE){throw "$suite failed"}
        }
        & $csc @options /out:build\VoiceTests.exe src\Voice\*.cs tests\VoiceTests.cs
        if($LASTEXITCODE){throw 'Voice test build failed'}
        & .\build\VoiceTests.exe "$PSScriptRoot\build\voice"
        if($LASTEXITCODE){throw 'Voice tests failed'}
        & $csc @options /main:WorkerTests /out:build\WorkerTests.exe @files tests\WorkerTests.cs
        if($LASTEXITCODE){throw 'Worker test build failed'}
        & .\build\WorkerTests.exe
        if($LASTEXITCODE){throw 'Worker tests failed'}
    }
    if($Run){Start-Process -FilePath "$PSScriptRoot\build\ChibiAssistant.exe" -WorkingDirectory "$PSScriptRoot\build"}
} finally { Pop-Location }
