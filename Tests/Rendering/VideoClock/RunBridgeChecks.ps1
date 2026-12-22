[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$StageRoot,
    [Parameter(Mandatory=$true)][string]$CaptureDll,
    [Parameter(Mandatory=$true)][string]$Fixture,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$stage = (Resolve-Path -LiteralPath $StageRoot).Path
$capture = (Resolve-Path -LiteralPath $CaptureDll).Path
$fixturePath = (Resolve-Path -LiteralPath $Fixture).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw 'OutputRoot must be new.' }
New-Item -ItemType Directory -Path $output | Out-Null
$previousShader = $env:LUO_SHADER_PATH
$env:LUO_SHADER_PATH = (Resolve-Path (Join-Path $root 'Engine\Shaders\Lit.hlsl')).Path
function Invoke-DotnetCheck {
    param([string]$Label, [string[]]$Arguments)
    $log = Join-Path $output ($Label + '.log')
    & dotnet @Arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "$Label failed with exit code $LASTEXITCODE." }
}
function Build-Check {
    param([string]$Label, [string]$Project, [string[]]$Extra = @())
    $bin = Join-Path $output ($Label + '-bin')
    $artifacts = Join-Path $output ($Label + '-build')
    Invoke-DotnetCheck ($Label + '-build') (@('build', $Project, '-c', 'Release', '--artifacts-path', $artifacts, '-o', $bin) + $Extra)
    return $bin
}
try {
    $bridge = Build-Check 'bridge' (Join-Path $root 'Tests\Rendering\VideoBridgeParity\Luo.Rendering.VideoBridgeParity.csproj') @("-p:LuoRoot=$stage")
    Invoke-DotnetCheck 'bridge-run' @((Join-Path $bridge 'Luo.Rendering.VideoBridgeParity.dll'), (Join-Path $root 'Engine\Shaders'), $capture, $fixturePath)
    $probe = Build-Check 'probe' (Join-Path $stage 'Tests\Gameplay\BridgeParity\Test1Probe.csproj')
    $game = Join-Path $stage 'Games\LUO'
    Invoke-DotnetCheck 'probe-run' @((Join-Path $probe 'Test1Probe.dll'), (Join-Path $game 'Diagnostics\Test1\level.json'))
    $captures = Build-Check 'capture' (Join-Path $stage 'Tests\Gameplay\BridgeParity\Test1Capture.csproj')
    foreach ($mode in @('static', 'video')) {
        Invoke-DotnetCheck ('capture-' + $mode) @((Join-Path $captures 'Test1Capture.dll'), $capture, $game,
            (Join-Path $output ($mode + '.png')), $mode)
    }
    $player = Build-Check 'player' (Join-Path $stage 'Apps\Player\LuoPlayer.csproj')
    @{ bridge = 0; probe = 0; captures = 0; player = 0 } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'checks.json') -Encoding utf8
}
finally { $env:LUO_SHADER_PATH = $previousShader }
