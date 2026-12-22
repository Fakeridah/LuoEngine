[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$StageRoot, [Parameter(Mandatory=$true)][string]$OutputDirectory,
      [switch]$SnapshotOnly)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$outRoot = Join-Path $root 'Out'
$stage = (Resolve-Path -LiteralPath $StageRoot).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ((Split-Path -Parent $stage) -ne $outRoot -or (Split-Path -Parent $output) -ne $outRoot -or
    (Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath ($output + '-menu')) -or
    (Test-Path -LiteralPath ($output + '-media'))) { throw 'Use a source snapshot and a new output directory directly under Out.' }
New-Item -ItemType Directory -Path $output | Out-Null
$checks = [ordered]@{}
$sourceObservations = [ordered]@{}
$shell = (Get-Process -Id $PID).Path
$prepare = Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
$rebind = Join-Path $root 'Tools\RebindVisualReference.py'
$rebindHash = (Get-FileHash -LiteralPath $rebind).Hash
$auditHash = (Get-FileHash -LiteralPath $PSCommandPath).Hash
$publishVerifier = Join-Path $root 'Tools\VerifyPublishSources.py'
$publishVerifierHash = (Get-FileHash -LiteralPath $publishVerifier).Hash

function Invoke-AuditCheck([string]$Label, [string]$Command, [string[]]$Arguments) {
    $log = Join-Path $output ($Label + '.log')
    $ErrorActionPreference = 'Continue'
    & $Command @Arguments *> $log
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 1 }
    $checks[$Label] = $code
    Write-Host "$Label exit $code"
    return ($code -eq 0)
}
function Build-AuditTool([string]$Label, [string]$Project) {
    $bin = Join-Path $output ($Label + '-bin')
    if (-not (Invoke-AuditCheck ($Label + '-build') 'dotnet' @('build', (Join-Path $stage $Project), '-c', 'Release',
        '--artifacts-path', (Join-Path $output ($Label + '-artifacts')), '-o', $bin))) { throw "$Label build failed." }
    Copy-Item -LiteralPath $native -Destination $bin
    Copy-Item -LiteralPath (Join-Path $stage 'Out\player\LUO.Game.dll') -Destination $bin
    return $bin
}
function Check-ToolHashes([string]$Label) {
    $manifest = Get-Content -LiteralPath ($stage + '.sources.json') -Raw | ConvertFrom-Json
    $changed = @()
    foreach ($entry in $manifest.tools.PSObject.Properties) {
        $path = Join-Path $root $entry.Name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.Value) {
            $changed += $entry.Name
        }
    }
    if ((Get-FileHash -LiteralPath $rebind).Hash -ne $rebindHash -or
        (Get-FileHash -LiteralPath $PSCommandPath).Hash -ne $auditHash -or
        (Get-FileHash -LiteralPath $publishVerifier).Hash -ne $publishVerifierHash) { throw 'Audit tools changed.' }
    $changed | Set-Content -LiteralPath (Join-Path $output ($Label + '.log')) -Encoding utf8
    $checks[$Label] = if ($changed.Count) { 1 } else { 0 }
    if ($changed.Count) { Write-Host "$Label has changed inputs. Audit will continue without signoff." }
}

try {
    Check-ToolHashes 'tool-inputs-start'
    if (-not (Invoke-AuditCheck 'snapshot' 'python' @('-B', $prepare, 'verify', $stage))) { throw 'Snapshot verification failed.' }
    if (-not (Invoke-AuditCheck 'root-build' $shell @('-NoProfile', '-File', (Join-Path $stage 'Build.ps1'),
        '-RunGpuTests', '-RequireGame', '-RequireRenderer'))) { throw 'Root build failed.' }
    $native = Join-Path $stage 'Out\native\Release\LuoNative.dll'
    $capture = Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'
    $shaders = Join-Path $stage 'Engine\Shaders'
    $game = Join-Path $stage 'Games\LUO'
    $cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
    if ($cmakeCommand) { $cmake = $cmakeCommand.Source } else {
        $vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
        $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        $cmake = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
    }
    $captureTargets = @('LuoCaptureNative', 'LuoVideoFixture')
    $temporalTemplate = Join-Path $stage 'Tests\Rendering\TemporalUpscaleHost\BridgeProbe.cs.template'

    if (Test-Path -LiteralPath $temporalTemplate) { $captureTargets += 'LuoTemporalUpscaleParity' }
    if (-not (Invoke-AuditCheck 'capture-tools-build' $cmake (@('--build', (Join-Path $stage 'Out\RenderingTests'),
        '--config', 'Release', '--target') + $captureTargets + @('--parallel', '8')))) { throw 'Capture tools build failed.' }
    [void](Invoke-AuditCheck 'first-level-verifier-tests' 'python' @('-B',
        (Join-Path $stage 'Tests\FirstLevelAudit\TestVerify.py')))
    [void](Invoke-AuditCheck 'first-level-source' 'python' @('-B',
        (Join-Path $stage 'Tests\FirstLevelAudit\Verify.py'), '--project', (Join-Path $game 'LUO.luoproject')))
    $firstBin = Join-Path $output 'first-level-host-bin'
    if (Invoke-AuditCheck 'first-level-host-build' 'dotnet' @('build',
        (Join-Path $stage 'Tests\FirstLevelHost\Luo.FirstLevelHost.csproj'), '-c', 'Release', '--nologo',
        '--artifacts-path', (Join-Path $output 'first-level-host-artifacts'), '-o', $firstBin)) {
        Copy-Item -LiteralPath $native -Destination $firstBin
        [void](Invoke-AuditCheck 'first-level-collision' (Join-Path $firstBin 'Luo.FirstLevelHost.exe') @((Join-Path $game 'LUO.luoproject')))
    }
    $clipboardBin = Join-Path $output 'clipboard-host-bin'
    if (Invoke-AuditCheck 'clipboard-host-build' 'dotnet' @('build',
        (Join-Path $stage 'Tests\ClipboardHost\Luo.ClipboardHost.csproj'), '-c', 'Release', '--nologo',
        '--artifacts-path', (Join-Path $output 'clipboard-host-artifacts'), '-o', $clipboardBin)) {
        [void](Invoke-AuditCheck 'clipboard-host' (Join-Path $clipboardBin 'Luo.ClipboardHost.exe') @((Join-Path $game 'LUO.luoproject')))
    }
    $audioFailureBin = Join-Path $output 'audio-failure-host-bin'
    if (Invoke-AuditCheck 'audio-failure-host-build' 'dotnet' @('build',
        (Join-Path $stage 'Tests\AudioFailureHost\Luo.AudioFailureHost.csproj'), '-c', 'Release', '--nologo',
        '--artifacts-path', (Join-Path $output 'audio-failure-host-artifacts'), '-o', $audioFailureBin)) {
        Copy-Item -LiteralPath $native -Destination $audioFailureBin
        [void](Invoke-AuditCheck 'audio-failure-host' (Join-Path $audioFailureBin 'Luo.AudioFailureHost.exe') @(
            (Join-Path $game 'LUO.luoproject'), (Join-Path $output 'audio-failure-saves')))
    }
    [void](Invoke-AuditCheck 'window-input' $shell @('-NoProfile', '-File', (Join-Path $stage 'Tests\WindowInputProbe\Run.ps1'),
        '-OutputDirectory', (Join-Path $output 'window-input'), '-Native', $native, '-CaptureNative', $capture))
    if (Test-Path -LiteralPath $temporalTemplate) {
        $temporalImages = Join-Path $output 'temporal-images'
        New-Item -ItemType Directory -Path $temporalImages | Out-Null
        if (Invoke-AuditCheck 'temporal-captures' (Join-Path $stage 'Out\RenderingTests\Release\LuoTemporalUpscaleParity.exe') @($shaders, $temporalImages)) {
            [void](Invoke-AuditCheck 'temporal-metrics' 'python' @('-B', (Join-Path $root 'Tests\Rendering\TemporalUpscaleHost\VerifyTemporalUpscale.py'),
                '--capture-dir', $temporalImages))
        }
        $temporalHost = Join-Path $output 'temporal-host'
        New-Item -ItemType Directory -Path $temporalHost | Out-Null
        Copy-Item -LiteralPath $temporalTemplate -Destination (Join-Path $temporalHost 'Program.cs')
        $temporalProject = @'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting><PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj" /><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs" /><Compile Include="$(LuoRoot)\Tests\Gameplay\BoxTestWorld.cs" Link="BoxTestWorld.cs" /></ItemGroup></Project>
'@
        Set-Content -LiteralPath (Join-Path $temporalHost 'Probe.csproj') -Value $temporalProject -Encoding utf8
        $temporalBin = Join-Path $temporalHost 'bin'
        if (Invoke-AuditCheck 'temporal-host-build' 'dotnet' @('build', (Join-Path $temporalHost 'Probe.csproj'), '-c', 'Release',
            "-p:LuoRoot=$stage", '--artifacts-path', (Join-Path $temporalHost 'artifacts'), '-o', $temporalBin)) {
            [void](Invoke-AuditCheck 'temporal-host' 'dotnet' @((Join-Path $temporalBin 'Probe.dll'), $capture, $shaders, $temporalHost))
        }
    }
    $hostBin = Build-AuditTool 'host' 'Tests\Rendering\HostCapture\Luo.Rendering.HostCapture.csproj'
    $portalBin = Build-AuditTool 'portal' 'Tests\Rendering\PortalHost\Luo.Rendering.PortalHost.csproj'
    $probeBin = Build-AuditTool 'probe' 'Tests\Gameplay\BridgeParity\Test1Probe.csproj'
    $testBin = Build-AuditTool 'test1' 'Tests\Gameplay\BridgeParity\Test1Capture.csproj'
    $videoBin = Build-AuditTool 'video' 'Tests\Rendering\VideoBridgeParity\Luo.Rendering.VideoBridgeParity.csproj'
    $reference = Join-Path $output 'reference'
    if (-not (Invoke-AuditCheck 'rebind' 'python' @('-B', $rebind, '--reference',
        (Join-Path $root 'Tests\Rendering\Captures\UnityFormalFxaa-2026-12-20\Reference'),
        '--new-levels', (Join-Path $game 'Levels'), '--output', $reference))) { throw 'Reference migration could not be verified.' }
    $hostImages = Join-Path $output 'host-images'
    $report = Join-Path $game 'Content\export-report.json'
    [void](Invoke-AuditCheck 'probe' 'dotnet' @((Join-Path $probeBin 'Test1Probe.dll'), (Join-Path $game 'Diagnostics\Test1\level.json')))
    if (Invoke-AuditCheck 'host' 'dotnet' @((Join-Path $hostBin 'Luo.Rendering.HostCapture.dll'), (Join-Path $game 'LUO.luoproject'),
        (Join-Path $reference 'reference.json'), $capture, $shaders, $hostImages, '--strict')) {
        [void](Invoke-AuditCheck 'host-verify' 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\VerifyHostCapture.py'),
            '--capture', $hostImages, '--root', $stage, '--reference', (Join-Path $reference 'reference.json'), '--export-report', $report,
            '--capture-native', $capture, '--physics-native', $native, '--game-assembly', (Join-Path $hostBin 'LUO.Game.dll'), '--strict'))
        [void](Invoke-AuditCheck 'host-parity' 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\VerifyHostParity.py'),
            '--capture', $hostImages, '--report', (Join-Path $output 'host-parity.json')))
        [void](Invoke-AuditCheck 'unity-comparison' 'python' @('-B', (Join-Path $root 'Tests\Rendering\Capture\CompareCaptures.py'),
            '--candidate', $hostImages, '--reference', $reference, '--export-report', $report, '--levels', (Join-Path $game 'Levels'),
            '--variant', 'default', '--fail-mae', '0.006', '--fail-fraction-over', '0.0075', '--out', (Join-Path $output 'unity-comparison')))
    }
    $portalImages = Join-Path $output 'portal-images'
    if (Invoke-AuditCheck 'portal' 'dotnet' @((Join-Path $portalBin 'Luo.Rendering.PortalHost.dll'),
        (Join-Path $game 'PortalLab.luoproject'), $capture, $shaders, $portalImages, '--strict')) {
        [void](Invoke-AuditCheck 'portal-verify' 'python' @('-B', (Join-Path $root 'Tests\Rendering\PortalHost\VerifyPortalHost.py'),
            '--capture', $portalImages, '--source-root', $stage, '--strict'))
    }
    $fixture = Join-Path (Join-Path $stage 'Out') ('audit-' + [Guid]::NewGuid().ToString('N') + '.mp4')
    if (Invoke-AuditCheck 'video-fixture' (Join-Path $stage 'Out\RenderingTests\Release\LuoVideoFixture.exe') @($fixture)) {
        [void](Invoke-AuditCheck 'video-bridge' 'dotnet' @((Join-Path $videoBin 'Luo.Rendering.VideoBridgeParity.dll'), $shaders, $capture, $fixture))
    }
    $previousShader = $env:LUO_SHADER_PATH
    try {
        $env:LUO_SHADER_PATH = Join-Path $shaders 'Lit.hlsl'
        foreach ($mode in @('static', 'video')) {
            [void](Invoke-AuditCheck ('test1-' + $mode) 'dotnet' @((Join-Path $testBin 'Test1Capture.dll'), $capture, $game,
                (Join-Path $output ($mode + '.png')), $mode))
        }
    } finally { $env:LUO_SHADER_PATH = $previousShader }
    [void](Invoke-AuditCheck 'test1-unity' 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\CompareProductionTest1.py'),
        '--capture', (Join-Path $output 'static.png'), '--scene', (Join-Path $game 'Diagnostics\Test1\scene.json'),
        '--level', (Join-Path $game 'Diagnostics\Test1\level.json'), '--reference',
        (Join-Path $root 'Tests\Rendering\Captures\Unity-Test1-2026-12-20'), '--output', (Join-Path $output 'test1-unity')))
    [void](Invoke-AuditCheck 'menu' $shell @('-NoProfile', '-File', (Join-Path $root 'Tests\Rendering\ProductionMenuProbe\RunProductionMenuProbe.ps1'),
        '-StageRoot', $stage, '-OutputRoot', ($output + '-menu')))
    [void](Invoke-AuditCheck 'media' $shell @('-NoProfile', '-File', (Join-Path $root 'Tests\Rendering\CombinedParity\RunMediaClock.ps1'),
        '-StageRoot', $stage, '-OutputRoot', ($output + '-media')))
    [void](Invoke-AuditCheck 'snapshot-final' 'python' @('-B', $prepare, 'verify', $stage))
    [void](Invoke-AuditCheck 'current-publish-inputs' 'python' @('-B', $publishVerifier, $stage))
    [void](Invoke-AuditCheck 'current-all-sources' 'python' @('-B', $prepare, 'verify', $stage, '--check-current'))
    if ($SnapshotOnly) {
        foreach ($label in @('current-publish-inputs','current-all-sources')) {
            $sourceObservations[$label]=$checks[$label]
            $checks.Remove($label)
        }
    }
    Check-ToolHashes 'tool-inputs-end'
} catch {
    $checks['audit-error'] = 1
    $_.ToString() | Set-Content -LiteralPath (Join-Path $output 'audit-error.log') -Encoding utf8
    throw
} finally {
    @{ stage = $stage; sourceManifestSha256 = (Get-FileHash -LiteralPath ($stage + '.sources.json')).Hash;
       auditScriptSha256 = $auditHash; rebindToolSha256 = $rebindHash;
       publishVerifierSha256 = $publishVerifierHash; scope = if ($SnapshotOnly) { 'snapshot' } else { 'current-source' };
       sourceObservations = $sourceObservations; checks = $checks } | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $output 'checks.json') -Encoding utf8
}
if (@($checks.Values | Where-Object { $_ -ne 0 }).Count) { throw "Release audit has failing checks. See $output" }
if ($SnapshotOnly) { Write-Host "Snapshot checks passed. Current-source observations are recorded separately. See $output" }
else { Write-Host "Release audit passed. See $output" }


