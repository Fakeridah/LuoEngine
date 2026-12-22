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
$capture = Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'
if (!(Test-Path -LiteralPath $native) -or !(Test-Path -LiteralPath $capture)) {
    throw 'Run the stage root build and RunVisual first.'
}
New-Item -ItemType Directory -Path $output | Out-Null
$bin = Join-Path $output 'bin'
$project = Join-Path $stage 'Tests\Rendering\MediaClockHost\Luo.Rendering.MediaClockHost.csproj'
& dotnet build $project -c Release --artifacts-path (Join-Path $output 'artifacts') -o $bin *> (Join-Path $output 'build.log')
if ($LASTEXITCODE -ne 0) { throw 'Media clock host build failed. See build.log.' }
Copy-Item -LiteralPath $native -Destination $bin
$previousShader = $env:LUO_SHADER_PATH
try {
    $env:LUO_SHADER_PATH = Join-Path $stage 'Engine\Shaders\Lit.hlsl'
    & dotnet (Join-Path $bin 'Luo.Rendering.MediaClockHost.dll') $capture (Join-Path $stage 'Games\LUO') *> (Join-Path $output 'host.log')
    $result = $LASTEXITCODE
} finally { $env:LUO_SHADER_PATH = $previousShader }
if ($result -ne 0) { throw 'Media clock host failed. See host.log.' }
Write-Host 'Hidden media clock host passed.'
