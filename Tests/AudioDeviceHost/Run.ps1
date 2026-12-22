[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Package, [Parameter(Mandatory=$true)][string]$OutputDirectory, [string]$Clip)
$ErrorActionPreference = 'Stop'
$packagePath = (Resolve-Path -LiteralPath $Package).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
New-Item -ItemType Directory -Path $out | Out-Null
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio x64 tools were not found.' }
$cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake = if ($cmakeCommand) { $cmakeCommand.Source } else { Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' }
$native = Join-Path $out 'native'
& $cmake -S (Join-Path $PSScriptRoot 'Native') -B $native -G 'Visual Studio 17 2022' -A x64 "-DCMAKE_GENERATOR_INSTANCE=$vs" *> (Join-Path $out 'configure.log')
if ($LASTEXITCODE -ne 0) { throw 'Audio probe configure failed.' }
& $cmake --build $native --config Release *> (Join-Path $out 'native-build.log')
if ($LASTEXITCODE -ne 0) { throw 'Audio probe native build failed.' }
$bin = Join-Path $out 'bin'
& dotnet build (Join-Path $PSScriptRoot 'Luo.AudioDeviceHost.csproj') -c Release "-p:LuoPackage=$packagePath" --artifacts-path (Join-Path $out 'artifacts') -o $bin *> (Join-Path $out 'managed-build.log')
if ($LASTEXITCODE -ne 0) { throw 'Audio probe managed build failed.' }
Copy-Item -LiteralPath (Join-Path $native 'Release\LuoAudioLoopbackProbe.dll') -Destination $bin
Copy-Item -LiteralPath (Join-Path $packagePath 'LuoNative.dll') -Destination $bin
$hostArgs = @((Join-Path $bin 'Luo.AudioDeviceHost.dll'), (Join-Path $out 'fixture'))
if ($Clip) {
    $clipPath = (Resolve-Path -LiteralPath $Clip).Path
    if (-not (Test-Path -LiteralPath $clipPath -PathType Leaf)) { throw 'Clip must be a file.' }
    $hostArgs += @('--clip', $clipPath)
}
& dotnet @hostArgs *> (Join-Path $out 'run.log')
$code = $LASTEXITCODE
Get-Content -LiteralPath (Join-Path $out 'run.log')
if ($code -ne 0) { throw "Audio process loopback check failed with exit $code." }
