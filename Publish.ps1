[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [switch]$VerifyOnly,
    [switch]$VerifyFilesOnly
)

$ErrorActionPreference = 'Stop'
if ($VerifyOnly -and $VerifyFilesOnly) { throw 'Choose one verification mode.' }
$root = [IO.Path]::GetFullPath($PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { $OutputDirectory = Join-Path $root 'Out\release\LuoEngine' }
$destination = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
$parent = [IO.Path]::GetDirectoryName($destination)
if ([string]::IsNullOrWhiteSpace($parent)) { throw 'Choose a directory below a drive root.' }
$token = [Guid]::NewGuid().ToString('N')
$evidence = Join-Path $root ("Out\PublishEvidence-" + $token)
New-Item -ItemType Directory -Path $evidence -Force | Out-Null

function Get-LuoFileSha256([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    try {
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try {
            return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '')
        } finally { $algorithm.Dispose() }
    } finally { $stream.Dispose() }
}

function Get-PackageRelativePath([string]$Base, [string]$Path) {
    $prefix = [IO.Path]::GetFullPath($Base).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    $full = [IO.Path]::GetFullPath($Path)
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path leaves package: $Path"
    }
    return $full.Substring($prefix.Length).Replace('\', '/')
}

function Test-PackageHashes([string]$Package) {
    $manifestPath = Join-Path $Package 'package-manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.formatVersion -ne 1 -or $manifest.runtime -ne 'win-x64-self-contained') {
        throw 'Unsupported package manifest.'
    }
    $expected = @{}
    foreach ($entry in $manifest.files) {
        if ([IO.Path]::IsPathRooted($entry.path) -or $entry.path -match '(^|[\\/])\.\.([\\/]|$)') {
            throw "Invalid manifest path: $($entry.path)"
        }
        if ($expected.ContainsKey($entry.path)) { throw "Duplicate manifest path: $($entry.path)" }
        $expected[$entry.path] = $entry
    }
    foreach ($file in Get-ChildItem -LiteralPath $Package -Recurse -File) {
        if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Package contains a link: $($file.FullName)"
        }
        $relative = Get-PackageRelativePath $Package $file.FullName
        if ($relative -eq 'package-manifest.json') { continue }
        if (-not $expected.ContainsKey($relative)) { throw "Unexpected package file: $relative" }
        $entry = $expected[$relative]
        if ($file.Length -ne $entry.bytes -or (Get-LuoFileSha256 $file.FullName) -ne $entry.sha256) {
            throw "Package hash mismatch: $relative"
        }
        $expected.Remove($relative)
    }
    if ($expected.Count -ne 0) { throw "Missing package files: $($expected.Keys -join ', ')" }
    foreach ($required in @('LuoPlayer.exe', 'coreclr.dll', 'hostfxr.dll', 'System.Private.CoreLib.dll',
            'LuoNative.dll', 'LUO.Game.dll', 'Shaders\Lit.hlsl', 'Games\LUO\LUO.luoproject')) {
        if (-not (Test-Path -LiteralPath (Join-Path $Package $required) -PathType Leaf)) {
            throw "Missing required package file: $required"
        }
    }
}

function Invoke-PackagePlayer([string]$Package, [string]$Label, [string[]]$Arguments) {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = Join-Path $Package 'LuoPlayer.exe'
    $start.WorkingDirectory = $Package
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.Arguments = ($Arguments | ForEach-Object {
        if ($_ -match '"') { throw 'A player argument contains a quote.' }
        '"' + $_ + '"'
    }) -join ' '
    foreach ($name in @($start.EnvironmentVariables.Keys)) {
        if ($name -like 'LUO_*' -or $name -like 'DOTNET_ROOT*' -or
            $name -in @('DOTNET_ADDITIONAL_DEPS', 'DOTNET_SHARED_STORE', 'DOTNET_STARTUP_HOOKS')) {
            $start.EnvironmentVariables.Remove($name)
        }
    }
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(120000)) {
            $process.Kill()
            throw "Player check timed out: $Label"
        }
        [IO.File]::WriteAllText((Join-Path $evidence ($Label + '.stdout.log')), $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText((Join-Path $evidence ($Label + '.stderr.log')), $stderr.GetAwaiter().GetResult())
        if ($process.ExitCode -ne 0) { throw "Player check failed: $Label, exit $($process.ExitCode). Logs: $evidence" }
    } finally { $process.Dispose() }
}

function Test-Package([string]$Package) {
    Test-PackageHashes $Package
    $projectRoot = Join-Path $Package 'Games\LUO'
    foreach ($project in Get-ChildItem -LiteralPath $projectRoot -Filter '*.luoproject' -File) {
        Invoke-PackagePlayer $Package ('verify-' + $project.BaseName) @('--verify', '--project', $project.FullName)
    }
    $mainProject = Join-Path $projectRoot 'LUO.luoproject'
    $projectData = Get-Content -LiteralPath $mainProject -Raw | ConvertFrom-Json
    foreach ($level in $projectData.levels.PSObject.Properties.Name) {
        Invoke-PackagePlayer $Package ('render-' + $level) @('--render-check', '--project', $mainProject, '--level', $level)
    }
}

if ($VerifyFilesOnly) {
    if (-not (Test-Path -LiteralPath $destination -PathType Container)) { throw 'Package directory does not exist.' }
    $manifestPath = Join-Path $destination 'package-manifest.json'
    $manifestHash = Get-LuoFileSha256 $manifestPath
    Test-PackageHashes $destination
    if ((Get-LuoFileSha256 $manifestPath) -ne $manifestHash) { throw 'Package manifest changed during verification.' }
    [ordered]@{
        status = 'passed'
        scope = 'File integrity only. No package executable was launched.'
        package = $destination
        manifestSha256 = $manifestHash
        verifiedUtc = [DateTimeOffset]::UtcNow.ToString('O')
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'file-integrity.json') -Encoding utf8
    Write-Host "Package files verified without launching the game. Logs: $evidence"
    return
}

if ($VerifyOnly) {
    if (-not (Test-Path -LiteralPath $destination -PathType Container)) { throw 'Package directory does not exist.' }
    Test-Package $destination
    Write-Host "Package verified. Logs: $evidence"
    return
}
if (Test-Path -LiteralPath $destination) { throw "Output already exists: $destination" }
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$stagePackage = Join-Path $parent ('.' + [IO.Path]::GetFileName($destination) + '.stage-' + $token)
$sourceStage = Join-Path $root ("Out\PublishSource-" + $token + "-stage")
$prepare = Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
$verifyPublish = Join-Path $root 'Tools\VerifyPublishSources.py'
$publishScriptHash = (Get-LuoFileSha256 $PSCommandPath)
$verifyScriptHash = (Get-LuoFileSha256 $verifyPublish)
$assetAudit = Join-Path $root 'Tools\AuditProjectAssets.py'
$assetAuditHash = (Get-LuoFileSha256 $assetAudit)

function Invoke-ProjectAssetAudit([string]$ProjectDirectory, [string]$Label) {
    $projects = @(Get-ChildItem -LiteralPath $ProjectDirectory -Filter '*.luoproject' -File)
    if ($projects.Count -eq 0) { throw "No projects to audit: $ProjectDirectory" }
    foreach ($project in $projects) {
        $report = Join-Path $evidence ("asset-" + $Label + "-" + $project.BaseName + ".json")
        $log = Join-Path $evidence ("asset-" + $Label + "-" + $project.BaseName + ".log")
        & python -B $assetAudit $project.FullName --report $report *> $log
        if ($LASTEXITCODE -ne 0) { throw "Project asset audit failed: $($project.Name). Logs: $evidence" }
    }
}

$packageCreated = $false
try {
    & python -B $prepare snapshot $sourceStage *> (Join-Path $evidence 'snapshot.log')
    if ($LASTEXITCODE -ne 0) { throw "Source snapshot failed. Logs: $evidence" }
    Invoke-ProjectAssetAudit (Join-Path $sourceStage 'Games\LUO') 'source'
    & dotnet build (Join-Path $sourceStage 'Games\LUO\LUO.Game.csproj') -c Release -p:DebugType=None -p:DebugSymbols=false *> (Join-Path $evidence 'preflight-game.log')
    if ($LASTEXITCODE -ne 0) { throw "Game compilation failed before the native build. Logs: $evidence" }
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $sourceStage 'Build.ps1') -RequireGame -RequireRenderer *> (Join-Path $evidence 'build.log')
    if ($LASTEXITCODE -ne 0) { throw "Native build failed. Logs: $evidence" }
    New-Item -ItemType Directory -Path $stagePackage | Out-Null
    $packageCreated = $true
    & dotnet publish (Join-Path $sourceStage 'Apps\Player\LuoPlayer.csproj') -c Release -r win-x64 --self-contained true -o $stagePackage -p:DebugType=None -p:DebugSymbols=false *> (Join-Path $evidence 'publish-player.log')
    if ($LASTEXITCODE -ne 0) { throw "Self-contained player publish failed. Logs: $evidence" }
    & dotnet build (Join-Path $sourceStage 'Games\LUO\LUO.Game.csproj') -c Release -o $stagePackage -p:DebugType=None -p:DebugSymbols=false *> (Join-Path $evidence 'build-game.log')
    if ($LASTEXITCODE -ne 0) { throw "Game module build failed. Logs: $evidence" }
    Copy-Item -LiteralPath (Join-Path $sourceStage 'Out\native\Release\LuoNative.dll') -Destination $stagePackage
    Copy-Item -LiteralPath (Join-Path $sourceStage 'Engine\Shaders') -Destination (Join-Path $stagePackage 'Shaders') -Recurse

    $gameSource = Join-Path $sourceStage 'Games\LUO'
    $gameTarget = Join-Path $stagePackage 'Games\LUO'
    New-Item -ItemType Directory -Path $gameTarget -Force | Out-Null
    Get-ChildItem -LiteralPath $gameSource -Filter '*.luoproject' -File | Copy-Item -Destination $gameTarget
    foreach ($folder in @('Content', 'Audio', 'Levels', 'Diagnostics')) {
        $sourceFolder = Join-Path $gameSource $folder
        if (-not (Test-Path -LiteralPath $sourceFolder -PathType Container)) { continue }
        foreach ($file in Get-ChildItem -LiteralPath $sourceFolder -Recurse -File) {
            if ($file.Extension -in @('.cs', '.csproj', '.py', '.ps1', '.md', '.meta', '.pdb')) { continue }
            $relative = Get-PackageRelativePath $gameSource $file.FullName
            $target = Join-Path $gameTarget $relative
            New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($target)) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target
        }
    }

    $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vs) { throw 'Visual Studio x64 tools were not found.' }
    $redistRoot = Join-Path $vs 'VC\Redist\MSVC'
    $crt = Get-ChildItem -LiteralPath $redistRoot -Directory | Where-Object { $_.Name -match '^\d+\.\d+' } |
        Sort-Object { [version]$_.Name } -Descending | ForEach-Object {
            Get-ChildItem -LiteralPath (Join-Path $_.FullName 'x64') -Directory -Filter 'Microsoft.VC*.CRT' -ErrorAction SilentlyContinue
        } | Select-Object -First 1
    if (-not $crt -or -not (Test-Path -LiteralPath (Join-Path $crt.FullName 'vcruntime140.dll'))) {
        throw 'The Visual C++ x64 redistributable files were not found.'
    }
    Get-ChildItem -LiteralPath $crt.FullName -Filter '*.dll' -File | Copy-Item -Destination $stagePackage -Force
    $notices = Join-Path $stagePackage 'ThirdPartyNotices'
    New-Item -ItemType Directory -Path $notices | Out-Null
    Copy-Item -LiteralPath (Join-Path $sourceStage 'ThirdParty\JoltPhysics-5.7.0\LICENSE') -Destination (Join-Path $notices 'Jolt-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $sourceStage 'Engine\ThirdParty\SMAA\LICENSE.txt') -Destination (Join-Path $notices 'SMAA-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $sourceStage 'Engine\Native\src\third_party\TinyEXR\LICENSE') -Destination (Join-Path $notices 'TinyEXR-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $sourceStage 'Engine\Native\src\third_party\TinyEXR\NOTICE.txt') -Destination (Join-Path $notices 'TinyEXR-NOTICE.txt')
    $dotnetRoot = Split-Path -Parent (Get-Command dotnet).Source
    foreach ($notice in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
        if (Test-Path -LiteralPath (Join-Path $dotnetRoot $notice)) {
            Copy-Item -LiteralPath (Join-Path $dotnetRoot $notice) -Destination (Join-Path $notices ('DotNet-' + $notice))
        }
    }
    @'
LuoEngine Windows x64

Run LuoPlayer.exe to open the project launcher. LUO is selected automatically.
The package includes the .NET runtime, native engine, shaders, and LUO data.
Windows 10/11 x64 and Direct3D 11 are required. Windows Media Foundation is needed for audio and video file decoding.
Project saves and logs are stored in the user's local application data.
'@ | Set-Content -LiteralPath (Join-Path $stagePackage 'README.txt') -Encoding utf8

    $files = @(Get-ChildItem -LiteralPath $stagePackage -Recurse -File | Sort-Object FullName | ForEach-Object {
        [ordered]@{
            path = Get-PackageRelativePath $stagePackage $_.FullName
            bytes = $_.Length
            sha256 = (Get-LuoFileSha256 $_.FullName)
        }
    })
    $sourceManifest = $sourceStage + '.sources.json'
    [ordered]@{
        formatVersion = 1
        runtime = 'win-x64-self-contained'
        createdUtc = [DateTimeOffset]::UtcNow.ToString('O')
        sourceSnapshotManifestSha256 = (Get-LuoFileSha256 $sourceManifest)
        publishScriptSha256 = $publishScriptHash
        verifyScriptSha256 = $verifyScriptHash
        assetAuditSha256 = $assetAuditHash
        files = $files
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $stagePackage 'package-manifest.json') -Encoding utf8
    Invoke-ProjectAssetAudit (Join-Path $stagePackage 'Games\LUO') 'package'
    Test-Package $stagePackage
    & python -B $verifyPublish $sourceStage *> (Join-Path $evidence 'source-verify.log')
    if ($LASTEXITCODE -ne 0) { throw "Source changed during publishing. Logs: $evidence" }
    if ((Get-LuoFileSha256 $PSCommandPath) -ne $publishScriptHash -or
        (Get-LuoFileSha256 $verifyPublish) -ne $verifyScriptHash -or
        (Get-LuoFileSha256 $assetAudit) -ne $assetAuditHash) {
        throw "Publish scripts changed during publishing. Logs: $evidence"
    }

    # Both paths must remain siblings and the destination must still be absent.
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($stagePackage)) -ne $parent -or
        [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($destination)) -ne $parent -or
        (Test-Path -LiteralPath $destination)) { throw 'Unsafe or occupied output path.' }
    $manifestHash = (Get-LuoFileSha256 (Join-Path $stagePackage 'package-manifest.json'))
    Move-Item -LiteralPath $stagePackage -Destination $destination
    try { Test-Package $destination } catch {
        $failure = $_
        $manifestAtDestination = Join-Path $destination 'package-manifest.json'
        if (-not (Test-Path -LiteralPath $stagePackage) -and (Test-Path -LiteralPath $manifestAtDestination -PathType Leaf) -and
            (Get-LuoFileSha256 $manifestAtDestination) -eq $manifestHash) {
            Move-Item -LiteralPath $destination -Destination $stagePackage
        } else { Write-Warning "The failed destination was retained for inspection: $destination" }
        throw $failure
    }
    Write-Host "Published and verified $destination"
    Write-Host "Evidence: $evidence"
} catch {
    if ($packageCreated) { Write-Warning "Unpublished staging package, if present, is at $stagePackage" }
    Write-Warning "Evidence and source snapshot are retained at $evidence and $sourceStage"
    throw
}
