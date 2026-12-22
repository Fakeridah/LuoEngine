[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$StageRoot,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string]$CaptureNative
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$stage=(Resolve-Path -LiteralPath $StageRoot).Path
$output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $output) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a new directory directly under repository Out.'
}
$native=Join-Path $stage 'Out\native\Release\LuoNative.dll'
$capture=if($CaptureNative){(Resolve-Path -LiteralPath $CaptureNative).Path} else {Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'}
if (!(Test-Path -LiteralPath $native) -or !(Test-Path -LiteralPath $capture)) {
    throw 'Build the stage and the LuoCaptureNative target first.'
}
$project=Join-Path $PSScriptRoot 'Luo.Rendering.ProductionMenuProbe.csproj'
function Get-ProbeInputs {
    $files=@($project,(Join-Path $PSScriptRoot 'Program.cs'),(Join-Path $PSScriptRoot 'RunProductionMenuProbe.ps1'),$native,$capture)
    foreach($area in @('Engine\Managed','Engine\Shaders','Apps\Player','Games\LUO')) {
        $base=Join-Path $stage $area
        $files+=@(Get-ChildItem -LiteralPath $base -File -Recurse | Where-Object {
            $_.FullName -notmatch '\\(bin|obj|__pycache__)\\' -and
            ($area -ne 'Engine\Managed' -or $_.Extension -in @('.cs','.csproj'))
        } | ForEach-Object FullName)
    }
    $hashes=[ordered]@{}
    foreach($file in ($files | Sort-Object -Unique)) {
        $hashes[$file]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $hashes
}
$before=Get-ProbeInputs
New-Item -ItemType Directory -Path $output | Out-Null
$bin=Join-Path $output 'bin'
$buildLog=Join-Path $output 'build.log'
& dotnet build $project -c Release "-p:LuoRoot=$stage" --artifacts-path (Join-Path $output 'artifacts') -o $bin *> $buildLog
if ($LASTEXITCODE -ne 0) { throw "Probe build failed. See $buildLog" }
Copy-Item -LiteralPath $native -Destination $bin
$previous=$env:LUO_SHADER_PATH
try {
    $env:LUO_SHADER_PATH=Join-Path $stage 'Engine\Shaders\Lit.hlsl'
    $runLog=Join-Path $output 'run.log'
    & dotnet (Join-Path $bin 'Luo.Rendering.ProductionMenuProbe.dll') (Join-Path $stage 'Games\LUO\LUO.luoproject') $capture (Join-Path $output 'images') *> $runLog
    $code=$LASTEXITCODE
} finally { $env:LUO_SHADER_PATH=$previous }
$after=Get-ProbeInputs
if(($before | ConvertTo-Json -Depth 5 -Compress) -ne ($after | ConvertTo-Json -Depth 5 -Compress)) {
    throw 'Production sources changed during the probe. Retry after the current edit.'
}
@{
    exitCode=$code
    stage=$stage
    inputs=$before
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'inputs.json') -Encoding utf8
Write-Host "Production menu probe exit code $code. See $output"
exit $code
