[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$StageRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$stage = (Resolve-Path -LiteralPath $StageRoot).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $output) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a new directory directly under the repository Out directory.'
}
$native = Join-Path $stage 'Out\native\Release\LuoNative.dll'
if (-not (Test-Path -LiteralPath $native)) { throw 'Run the stage root build first.' }
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = if (Test-Path -LiteralPath $vswhere) {
    & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
}
$cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake = if ($cmakeCommand) { $cmakeCommand.Source } elseif ($vs) {
    Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
} else { throw 'CMake or Visual Studio was not found.' }
New-Item -ItemType Directory -Path $output | Out-Null
function Invoke-Checked {
    param([string]$Executable, [string[]]$Arguments, [string]$Label)
    $log = Join-Path $output ($Label + '.log')
    & $Executable @Arguments *> $log
    if ($LASTEXITCODE -ne 0) { throw "$Label failed with exit code $LASTEXITCODE. See $log" }
    Write-Host "$Label passed."
}
function Build-Tool {
    param([string]$Label, [string]$Project)
    $bin = Join-Path $output ($Label + '-bin')
    $artifacts = Join-Path $output ($Label + '-artifacts')
    Invoke-Checked 'dotnet' @('build', (Join-Path $stage $Project), '-c', 'Release', '--artifacts-path', $artifacts, '-o', $bin) ($Label + '-build')
    Copy-Item -LiteralPath $native -Destination $bin
    Copy-Item -LiteralPath (Join-Path $stage 'Out\player\LUO.Game.dll') -Destination $bin
    return $bin
}
Invoke-Checked $cmake @('--build', (Join-Path $stage 'Out\RenderingTests'), '--config', 'Release', '--target', 'LuoCaptureNative', 'LuoVideoFixture', '--parallel', '8') 'capture-native-build'
$capture = Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'
if (-not (Test-Path -LiteralPath $capture)) { throw 'Capture library missing.' }
$hostBin = Build-Tool 'host' 'Tests\Rendering\HostCapture\Luo.Rendering.HostCapture.csproj'
$portalBin = Build-Tool 'portal' 'Tests\Rendering\PortalHost\Luo.Rendering.PortalHost.csproj'
$probeBin = Build-Tool 'probe' 'Tests\Gameplay\BridgeParity\Test1Probe.csproj'
$testBin = Build-Tool 'test1' 'Tests\Gameplay\BridgeParity\Test1Capture.csproj'
$videoBin = Build-Tool 'video' 'Tests\Rendering\VideoBridgeParity\Luo.Rendering.VideoBridgeParity.csproj'
$game = Join-Path $stage 'Games\LUO'
$shaders = Join-Path $stage 'Engine\Shaders'
$reference = Join-Path $root 'Tests\Rendering\Captures\UnityFormalFxaa-2026-12-20\Reference\reference.json'
$hostImages = Join-Path $output 'host-images'
$portalImages = Join-Path $output 'portal-images'
Invoke-Checked 'dotnet' @((Join-Path $probeBin 'Test1Probe.dll'), (Join-Path $game 'Diagnostics\Test1\level.json')) 'probe'
Invoke-Checked 'dotnet' @((Join-Path $hostBin 'Luo.Rendering.HostCapture.dll'), (Join-Path $game 'LUO.luoproject'), $reference, $capture, $shaders, $hostImages, '--strict') 'host'
Invoke-Checked 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\VerifyHostCapture.py'), '--capture', $hostImages, '--root', $stage, '--reference', $reference, '--export-report', (Join-Path $game 'Content\export-report.json'), '--capture-native', $capture, '--physics-native', $native, '--game-assembly', (Join-Path $hostBin 'LUO.Game.dll'), '--strict') 'host-verify'
Invoke-Checked 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\VerifyHostParity.py'), '--capture', $hostImages, '--report', (Join-Path $output 'host-parity.json')) 'host-parity'
Invoke-Checked 'python' @('-B', (Join-Path $root 'Tests\Rendering\Capture\CompareCaptures.py'), '--candidate', $hostImages, '--reference', (Split-Path -Parent $reference), '--export-report', (Join-Path $game 'Content\export-report.json'), '--levels', (Join-Path $game 'Levels'), '--variant', 'default', '--fail-mae', '0.006', '--fail-fraction-over', '0.0075', '--out', (Join-Path $output 'unity-comparison')) 'unity-comparison'
Invoke-Checked 'dotnet' @((Join-Path $portalBin 'Luo.Rendering.PortalHost.dll'), (Join-Path $game 'PortalLab.luoproject'), $capture, $shaders, $portalImages, '--strict') 'portal'
Invoke-Checked 'python' @('-B', (Join-Path $root 'Tests\Rendering\PortalHost\VerifyPortalHost.py'), '--capture', $portalImages, '--source-root', $stage, '--strict') 'portal-verify'
$fixture = Join-Path (Join-Path $stage 'Out') ((Split-Path -Leaf $output) + '-fixture.mp4')
$fixtureTool = Join-Path $stage 'Out\RenderingTests\Release\LuoVideoFixture.exe'
Invoke-Checked $fixtureTool @($fixture) 'video-fixture'
Copy-Item -LiteralPath $fixture -Destination (Join-Path $output 'fixture.mp4')
Invoke-Checked 'dotnet' @((Join-Path $videoBin 'Luo.Rendering.VideoBridgeParity.dll'), $shaders, $capture, $fixture) 'video-bridge'
$previousShader = $env:LUO_SHADER_PATH
try {
    $env:LUO_SHADER_PATH = Join-Path $shaders 'Lit.hlsl'
    foreach ($mode in @('static','video')) {
        Invoke-Checked 'dotnet' @((Join-Path $testBin 'Test1Capture.dll'), $capture, $game, (Join-Path $output ($mode + '.png')), $mode) ('test1-' + $mode)
    }
} finally { $env:LUO_SHADER_PATH = $previousShader }
Invoke-Checked 'python' @('-B', (Join-Path $root 'Tests\Rendering\HostCapture\CompareProductionTest1.py'), '--capture', (Join-Path $output 'static.png'), '--scene', (Join-Path $game 'Diagnostics\Test1\scene.json'), '--level', (Join-Path $game 'Diagnostics\Test1\level.json'), '--reference', (Join-Path $root 'Tests\Rendering\Captures\Unity-Test1-2026-12-20'), '--output', (Join-Path $output 'test1-unity-comparison')) 'test1-unity-comparison' 
@{ captureNativeBuild=0; probe=0; host=0; hostVerify=0; hostParity=0; unityComparison=0; portal=0; portalVerify=0; videoBridge=0; test1=0; test1UnityComparison=0 } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'checks.json') -Encoding utf8
