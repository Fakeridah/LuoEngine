[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ManagedDirectory,
    [Parameter(Mandatory=$true)][string]$NativeLibrary,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$EngineRoot = (Join-Path $PSScriptRoot '..\..')
)
$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path -LiteralPath $EngineRoot).Path
$managed = (Resolve-Path -LiteralPath $ManagedDirectory).Path
$native = (Resolve-Path -LiteralPath $NativeLibrary).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
$inputs = [ordered]@{
    Player = (Join-Path $engine 'Games\LUO\Movement\SourcePlayer.cs')
    Routing = (Join-Path $engine 'Games\LUO\LuoGameModule.cs')
    Clip = (Join-Path $engine 'Games\LUO\Audio\landing.wav')
    World = (Join-Path $engine 'Tests\Gameplay\BoxTestWorld.cs')
    Probe = (Join-Path $engine 'Tests\AudioDeviceHost\Native\LoopbackProbe.cpp')
    Project = (Join-Path $PSScriptRoot 'Luo.LandingDeviceHost.csproj')
    Host = (Join-Path $PSScriptRoot 'Program.cs')
    GameAssembly = (Join-Path $managed 'LUO.Game.dll')
    EngineAssembly = (Join-Path $managed 'Luo.Engine.dll')
    AudioAssembly = (Join-Path $managed 'Luo.Audio.dll')
    NativeLibrary = $native
}
function Get-InputHashes {
    $hashes = [ordered]@{}
    foreach ($key in $inputs.Keys) {
        $hashes[$key] = (Get-FileHash -Algorithm SHA256 -LiteralPath $inputs[$key]).Hash
    }
    return $hashes
}
$before = Get-InputHashes
New-Item -ItemType Directory -Path $out | Out-Null
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio x64 tools were not found.' }
$cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake = if ($cmakeCommand) { $cmakeCommand.Source } else { Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' }
$probeBuild = Join-Path $out 'probe-build'
& $cmake -S (Join-Path $engine 'Tests\AudioDeviceHost\Native') -B $probeBuild -G 'Visual Studio 17 2022' -A x64 "-DCMAKE_GENERATOR_INSTANCE=$vs" *> (Join-Path $out 'configure.log')
if ($LASTEXITCODE -ne 0) { throw 'Probe configuration failed.' }
& $cmake --build $probeBuild --config Release *> (Join-Path $out 'native-build.log')
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed.' }
$bin = Join-Path $out 'bin'
& dotnet build (Join-Path $PSScriptRoot 'Luo.LandingDeviceHost.csproj') -c Release "-p:EngineRoot=$engine" "-p:ManagedDirectory=$managed" --artifacts-path (Join-Path $out 'artifacts') -o $bin *> (Join-Path $out 'managed-build.log')
if ($LASTEXITCODE -ne 0) { throw 'Managed host build failed.' }
Copy-Item -LiteralPath (Join-Path $probeBuild 'Release\LuoAudioLoopbackProbe.dll') -Destination $bin
Copy-Item -LiteralPath $native -Destination (Join-Path $bin 'LuoNative.dll')
& dotnet (Join-Path $bin 'Luo.LandingDeviceHost.dll') (Join-Path $engine 'Games\LUO') *> (Join-Path $out 'run.log')
$code = $LASTEXITCODE
Get-Content -LiteralPath (Join-Path $out 'run.log')
if ($code -ne 0) { throw "Landing device check failed with exit $code." }
$after = Get-InputHashes
foreach ($key in $before.Keys) {
    if ($before[$key] -ne $after[$key]) { throw "Input changed during test: $key" }
}
[ordered]@{
    status = 'passed'
    time = (Get-Date).ToString('o')
    inputSha256 = $before
    probeSha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $bin 'LuoAudioLoopbackProbe.dll')).Hash
    runLogSha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $out 'run.log')).Hash
    scope = 'Isolated player and equivalent one-line cue routing. The full game module is not invoked.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8

