[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$NativeLibrary,
    [Parameter(Mandatory=$true)][string]$ProbeLibrary,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$native = (Resolve-Path -LiteralPath $NativeLibrary).Path
$probe = (Resolve-Path -LiteralPath $ProbeLibrary).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
New-Item -ItemType Directory -Path $out | Out-Null
$bin = Join-Path $out 'bin'
& dotnet build (Join-Path $PSScriptRoot 'Luo.GameplayLandingDevice.csproj') -c Release --artifacts-path (Join-Path $out 'artifacts') -o $bin *> (Join-Path $out 'build.log')
$buildExit = $LASTEXITCODE
if ($buildExit -ne 0) { throw "Build failed with exit $buildExit." }
Copy-Item -LiteralPath $native -Destination (Join-Path $bin 'LuoNative.dll')
Copy-Item -LiteralPath $probe -Destination (Join-Path $bin 'LuoAudioLoopbackProbe.dll')
& dotnet (Join-Path $bin 'Luo.GameplayLandingDevice.dll') (Join-Path $root 'Games/LUO') *> (Join-Path $out 'run.log')
$runExit = $LASTEXITCODE
$result = [ordered]@{
    time = (Get-Date).ToString('o')
    buildExit = $buildExit
    runExit = $runExit
    nativeSha256 = (Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash
    probeSha256 = (Get-FileHash -LiteralPath $probe -Algorithm SHA256).Hash
    limits = @('Box physics', 'Current process audio only', 'No physical listening')
}
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $out 'run.log')
if ($runExit -ne 0) { throw "Landing audio test failed with exit $runExit." }
