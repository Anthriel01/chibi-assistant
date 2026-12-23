<#
.SYNOPSIS
    Downloads, hash-verifies, and installs the official Vosk Windows x64 runtime
    and Turkish speech recognition model into build\voice.

.DESCRIPTION
    Reproducible, offline-ready voice setup for Chibi Assistant.
    Downloads:
      - vosk-win64-0.3.45.zip (Alpha Cephei official GitHub release)
      - vosk-model-small-tr-0.3.zip (Alpha Cephei official Turkish small model)
    Verifies exact file size and cryptographic hashes (SHA-256 for both archives,
    plus official MD5 from alphacephei.com/vosk/models/model-list.json for the model).
    Guards against Zip-Slip path traversal, stages extraction in a temporary folder,
    and cleans up all temporary downloads before exiting.
#>
[CmdletBinding()]
param(
    [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Pinned official release metadata
$VoskVersion      = '0.3.45'
$VoskUrl          = 'https://github.com/alphacep/vosk-api/releases/download/v0.3.45/vosk-win64-0.3.45.zip'
$VoskExpectedSize = 14882445
$VoskExpectedSha  = 'F1DCC9CCA460630F81EA8F71794F69C80BED6556D2A4E6237B5785E1D2DFF34B'

$ModelName         = 'vosk-model-small-tr-0.3'
$ModelUrl          = 'https://alphacephei.com/vosk/models/vosk-model-small-tr-0.3.zip'
$ModelExpectedSize = 36855784
$ModelExpectedSha  = '8C8D07CEC1BCE31ADD14967C16891C84152CDF76D391E33C08278119B9EA96E5'
$ModelExpectedMd5  = '198511631860597639A0EBF779263FCF'

$RequiredRuntimeFiles = @(
    'libvosk.dll',
    'libstdc++-6.dll',
    'libwinpthread-1.dll',
    'libgcc_s_seh-1.dll'
)

$RequiredModelFiles = @(
    'final.mdl',
    'Gr.fst',
    'HCLr.fst',
    'mfcc.conf',
    'ivector\final.ie'
)

$repoRoot = Split-Path -Parent $PSScriptRoot
$TargetDir = Join-Path $repoRoot 'build\voice'
$TargetDir = [System.IO.Path]::GetFullPath($TargetDir)

function Test-InstalledVoice {
    param([string]$Root)
    if (-not (Test-Path -LiteralPath $Root)) { return $false }

    $manifestPath = Join-Path $Root 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { return $false }

    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        return $false
    }

    if ($manifest.voskVersion -ne $VoskVersion -or
        $manifest.voskSha256 -ne $VoskExpectedSha -or
        $manifest.modelName -ne $ModelName -or
        $manifest.modelSha256 -ne $ModelExpectedSha) {
        return $false
    }

    foreach ($dll in $RequiredRuntimeFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $Root $dll))) { return $false }
    }

    $modelDir = Join-Path $Root 'model'
    foreach ($rel in $RequiredModelFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $modelDir $rel))) { return $false }
    }

    return $true
}

function Invoke-VerifiedDownload {
    param(
        [string]$Url,
        [string]$OutFile,
        [long]$ExpectedSize,
        [string]$ExpectedSha256,
        [string]$ExpectedMd5 = ''
    )

    if (-not $Url.StartsWith('https://', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing non-HTTPS URL: $Url"
    }

    Write-Host "Downloading $Url ..."
    $prevProgress = $ProgressPreference
    $ProgressPreference = 'SilentlyContinue'
    try {
        Invoke-WebRequest -Uri $Url -OutFile $OutFile -UseBasicParsing -Headers @{ 'User-Agent' = 'chibi-assistant-setup/1.0' }
    } finally {
        $ProgressPreference = $prevProgress
    }

    $actualSize = (Get-Item -LiteralPath $OutFile).Length
    if ($actualSize -ne $ExpectedSize) {
        throw "Size mismatch for $Url. Expected $ExpectedSize bytes, got $actualSize bytes."
    }

    $actualSha = (Get-FileHash -LiteralPath $OutFile -Algorithm SHA256).Hash.ToUpperInvariant()
    if ($actualSha -ne $ExpectedSha256.ToUpperInvariant()) {
        throw "SHA-256 mismatch for $Url. Expected $ExpectedSha256, got $actualSha."
    }

    if (-not [string]::IsNullOrEmpty($ExpectedMd5)) {
        $actualMd5 = (Get-FileHash -LiteralPath $OutFile -Algorithm MD5).Hash.ToUpperInvariant()
        if ($actualMd5 -ne $ExpectedMd5.ToUpperInvariant()) {
            throw "MD5 mismatch for $Url. Expected $ExpectedMd5, got $actualMd5."
        }
    }

    Write-Host "Verified SHA-256: $actualSha"
}

function Expand-ZipSafe {
    param(
        [string]$ZipPath,
        [string]$DestinationRoot,
        [string]$StripTopFolder,
        [string[]]$OnlyFiles = $null
    )

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $destFull = [System.IO.Path]::GetFullPath($DestinationRoot)
    if (-not $destFull.EndsWith([System.IO.Path]::DirectorySeparatorChar)) {
        $destFull += [System.IO.Path]::DirectorySeparatorChar
    }
    New-Item -ItemType Directory -Path $destFull -Force | Out-Null

    $prefix = $StripTopFolder.TrimEnd('/') + '/'
    $zip = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        foreach ($entry in $zip.Entries) {
            $entryName = $entry.FullName.Replace('\', '/')
            if ($entryName.EndsWith('/')) { continue }

            if (-not $entryName.StartsWith($prefix, [System.StringComparison]::Ordinal)) {
                throw "Unexpected archive entry outside '$prefix': $entryName"
            }

            $relative = $entryName.Substring($prefix.Length)
            if ([string]::IsNullOrWhiteSpace($relative)) { continue }

            if ($null -ne $OnlyFiles -and ($OnlyFiles -notcontains $relative)) {
                continue
            }

            $outPath = [System.IO.Path]::GetFullPath((Join-Path $destFull $relative))
            if (-not $outPath.StartsWith($destFull, [System.StringComparison]::OrdinalIgnoreCase)) {
                throw "Zip-Slip path traversal detected for entry: $entryName"
            }

            $parent = Split-Path -Parent $outPath
            if (-not (Test-Path -LiteralPath $parent)) {
                New-Item -ItemType Directory -Path $parent -Force | Out-Null
            }

            $inStream = $entry.Open()
            try {
                $outStream = [System.IO.File]::Open($outPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
                try {
                    $inStream.CopyTo($outStream)
                } finally {
                    $outStream.Dispose()
                }
            } finally {
                $inStream.Dispose()
            }
        }
    } finally {
        $zip.Dispose()
    }
}

if (-not $Force -and (Test-InstalledVoice -Root $TargetDir)) {
    Write-Host "Voice runtime ($VoskVersion) and model ($ModelName) already installed and verified at: $TargetDir"
    exit 0
}

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$workRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('chibi-voice-setup-' + [Guid]::NewGuid().ToString('N'))
$downloadDir = Join-Path $workRoot 'dl'
$stageDir    = Join-Path $workRoot 'stage'

try {
    New-Item -ItemType Directory -Path $downloadDir -Force | Out-Null
    New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

    $voskZip  = Join-Path $downloadDir "vosk-win64-$VoskVersion.zip"
    $modelZip = Join-Path $downloadDir "$ModelName.zip"

    Invoke-VerifiedDownload -Url $VoskUrl  -OutFile $voskZip  -ExpectedSize $VoskExpectedSize  -ExpectedSha256 $VoskExpectedSha
    Invoke-VerifiedDownload -Url $ModelUrl -OutFile $modelZip -ExpectedSize $ModelExpectedSize -ExpectedSha256 $ModelExpectedSha -ExpectedMd5 $ModelExpectedMd5

    Write-Host 'Extracting Vosk Windows x64 runtime DLLs...'
    Expand-ZipSafe -ZipPath $voskZip -DestinationRoot $stageDir -StripTopFolder "vosk-win64-$VoskVersion" -OnlyFiles $RequiredRuntimeFiles

    Write-Host 'Extracting Vosk Turkish model...'
    $stageModelDir = Join-Path $stageDir 'model'
    Expand-ZipSafe -ZipPath $modelZip -DestinationRoot $stageModelDir -StripTopFolder $ModelName

    foreach ($dll in $RequiredRuntimeFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $stageDir $dll))) {
            throw "Missing expected runtime DLL after extraction: $dll"
        }
    }
    foreach ($rel in $RequiredModelFiles) {
        if (-not (Test-Path -LiteralPath (Join-Path $stageModelDir $rel))) {
            throw "Missing expected model file after extraction: $rel"
        }
    }

    $manifestObj = [ordered]@{
        voskVersion = $VoskVersion
        voskUrl     = $VoskUrl
        voskSha256  = $VoskExpectedSha
        modelName   = $ModelName
        modelUrl    = $ModelUrl
        modelSha256 = $ModelExpectedSha
        modelMd5    = $ModelExpectedMd5
        installedAt = (Get-Date).ToUniversalTime().ToString('o')
    }
    $manifestJson = $manifestObj | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $stageDir 'manifest.json'), $manifestJson, (New-Object System.Text.UTF8Encoding($false)))

    $targetParent = Split-Path -Parent $TargetDir
    if (-not (Test-Path -LiteralPath $targetParent)) {
        New-Item -ItemType Directory -Path $targetParent -Force | Out-Null
    }

    $backupDir = $null
    if (Test-Path -LiteralPath $TargetDir) {
        $backupDir = $TargetDir + '.old-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
        Move-Item -LiteralPath $TargetDir -Destination $backupDir
    }

    try {
        # Copy instead of Move across drives if TEMP is on another volume
        $stageRootDrive  = [System.IO.Path]::GetPathRoot($stageDir)
        $targetRootDrive = [System.IO.Path]::GetPathRoot($TargetDir)
        if ($stageRootDrive.Equals($targetRootDrive, [System.StringComparison]::OrdinalIgnoreCase)) {
            Move-Item -LiteralPath $stageDir -Destination $TargetDir
        } else {
            Copy-Item -LiteralPath $stageDir -Destination $TargetDir -Recurse -Force
        }

        if ($null -ne $backupDir -and (Test-Path -LiteralPath $backupDir)) {
            Write-Host "Previous voice directory kept at $backupDir"
        }
    } catch {
        if ($null -ne $backupDir -and (Test-Path -LiteralPath $backupDir) -and -not (Test-Path -LiteralPath $TargetDir)) {
            Move-Item -LiteralPath $backupDir -Destination $TargetDir
        }
        throw
    }

    Write-Host "Installed verified Vosk runtime ($VoskVersion) and Turkish model ($ModelName) to: $TargetDir"
} finally {
    if (Test-Path -LiteralPath $workRoot) {
        Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
