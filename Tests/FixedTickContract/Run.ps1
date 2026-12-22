param(
    [Parameter(Mandatory = $true)][string]$NativeLibraryPath,
    [switch]$NoRestore
)

$ErrorActionPreference = 'Stop'
$native = (Resolve-Path -LiteralPath $NativeLibraryPath).Path
if (-not (Test-Path -LiteralPath $native -PathType Leaf)) {
    throw 'Native library must be a file.'
}
$project = Join-Path $PSScriptRoot 'FixedTickContract.csproj'
$buildArgs = @('build', $project, '--configuration', 'Release', '-m:1', '-nodeReuse:false', '-p:UseSharedCompilation=false')
if ($NoRestore) { $buildArgs += '--no-restore' }
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$output = Join-Path $PSScriptRoot 'bin\Release\net8.0'
$destination = [System.IO.Path]::GetFullPath((Join-Path $output 'LuoNative.dll'))
if (-not [string]::Equals($native, $destination, [System.StringComparison]::OrdinalIgnoreCase)) {
    Copy-Item -LiteralPath $native -Destination $destination
}
& dotnet (Join-Path $output 'FixedTickContract.dll')
exit $LASTEXITCODE
