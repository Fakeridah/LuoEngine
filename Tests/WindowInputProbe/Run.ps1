[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$Native = '',
    [string]$CaptureNative = ''
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Native) { $Native = Join-Path $root 'Out\native\Release\LuoNative.dll' }
if (-not $CaptureNative) { $CaptureNative = Join-Path $root 'Out\RenderingTests\Release\LuoCaptureNative.dll' }
$Native = (Resolve-Path -LiteralPath $Native).Path
$CaptureNative = (Resolve-Path -LiteralPath $CaptureNative).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
New-Item -ItemType Directory -Path $out | Out-Null

$inputs = @(
    'Apps\Player\PlayerForm.cs', 'Apps\Player\RendererBridge.cs',
    'Tests\WindowInputProbe\Luo.WindowInputProbe.csproj',
    'Tests\WindowInputProbe\Program.cs', 'Tests\WindowInputProbe\FocusContract.cs', 'Tests\WindowInputProbe\Child.cs', 'Tests\WindowInputProbe\MenuScenario.cs', 'Tests\WindowInputProbe\FirstLevelScenario.cs',
    'Tests\WindowInputProbe\PlayerLog.cs', 'Tests\WindowInputProbe\Run.ps1',
    'Games\LUO\PortalLab.luoproject', 'Games\LUO\Levels\PortalLab.json',
    'Games\LUO\LuoGameModule.cs', 'Games\LUO\Gameplay\PortalNetwork.cs',
    'Games\LUO\Gameplay\PortalViews.cs', 'Games\LUO\Movement\SourcePlayer.cs',
    'Engine\Shaders\Lit.hlsl'
) | ForEach-Object { Join-Path $root $_ }
$sourceRoots = @('Games\LUO', 'Engine\Managed', 'Apps\Player') | ForEach-Object { Join-Path $root $_ }
$inputs += Get-ChildItem -LiteralPath $sourceRoots -Recurse -File |
    Where-Object { $_.Extension -in @('.cs', '.csproj', '.json', '.luoproject') -and
        $_.FullName -notmatch '[\\/](obj|bin|__pycache__)[\\/]' } |
    Select-Object -ExpandProperty FullName
$inputs = @($inputs + @($Native, $CaptureNative) | Sort-Object -Unique)
function Get-ProbeHashes {
    $hashes = [ordered]@{}
    foreach ($file in $inputs) { $hashes[$file] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash }
    return $hashes
}
$before = Get-ProbeHashes
$bin = Join-Path $out 'bin'
$buildArgs = @('build', (Join-Path $PSScriptRoot 'Luo.WindowInputProbe.csproj'), '-c', 'Release', '--nologo', '--artifacts-path', (Join-Path $out 'artifacts'), '-o', $bin)
& dotnet @buildArgs *> (Join-Path $out 'build.log')
if ($LASTEXITCODE -ne 0) { throw 'Window input probe build failed.' }
Copy-Item -LiteralPath $Native -Destination (Join-Path $bin 'LuoNative.dll')
& (Join-Path $bin 'Luo.WindowInputProbe.exe') '--focus-contract' (Join-Path $root 'Games\LUO\PortalLab.luoproject') *> (Join-Path $out 'focus-contract.log')
$focusCode = $LASTEXITCODE
if ($focusCode -ne 0) { throw "Focus contract failed. Exit $focusCode." }
$probeArgs = @((Join-Path $root 'Games\LUO\PortalLab.luoproject'), (Join-Path $root 'Engine\Shaders\Lit.hlsl'), $CaptureNative, (Join-Path $out 'captures'), 'private-desktop')
& (Join-Path $bin 'Luo.WindowInputProbe.exe') @probeArgs *> (Join-Path $out 'run.log')
$code = $LASTEXITCODE
$after = Get-ProbeHashes
$unchanged = (ConvertTo-Json $before -Compress) -eq (ConvertTo-Json $after -Compress)
@{ exitCode = $code; focusContractExitCode = $focusCode; inputsUnchanged = $unchanged; inputs = $before;
   probeSha256 = (Get-FileHash -LiteralPath (Join-Path $bin 'Luo.WindowInputProbe.dll')).Hash } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Get-Content -LiteralPath (Join-Path $out 'run.log')
if ($code -ne 0 -or -not $unchanged) { throw "Window input probe failed or its inputs changed. Exit $code." }

