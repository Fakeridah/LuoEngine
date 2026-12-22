param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under repository Out.'
}
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = if (Test-Path -LiteralPath $vswhere) {
    & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
}
$cmakeCommand = Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake = if ($cmakeCommand) { $cmakeCommand.Source } elseif ($vs) {
    Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
} else { throw 'CMake and Visual Studio C++ tools are required.' }
$inputs = @(
    (Join-Path $root 'Engine\Native\src\renderer.cpp'),
    (Join-Path $PSScriptRoot 'Native\CMakeLists.txt'),
    (Join-Path $PSScriptRoot 'Native\SamplerProbe.cpp'),
    (Join-Path $PSScriptRoot 'RunNativeProbe.ps1')
)
function Get-ProbeHashes {
    $result = [ordered]@{}
    foreach ($inputFile in $inputs) {
        $result[$inputFile.Substring($root.Length + 1).Replace('\','/')] =
            (Get-FileHash -LiteralPath $inputFile -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $result
}
function Invoke-ProbeStep {
    param([string]$Executable, [string[]]$Arguments, [string]$Label)
    $log = Join-Path $out ($Label + '.log')
    & $Executable @Arguments *> $log
    if ($LASTEXITCODE -ne 0) { throw "$Label failed. See $log" }
}
$before = Get-ProbeHashes
New-Item -ItemType Directory -Path $out | Out-Null
$build = Join-Path $out 'build'
Invoke-ProbeStep $cmake @('-S',(Join-Path $PSScriptRoot 'Native'),'-B',$build,'-G','Visual Studio 17 2022','-A','x64') 'configure'
Invoke-ProbeStep $cmake @('--build',$build,'--config','Release') 'build'
Invoke-ProbeStep (Join-Path $build 'Release\LuoSamplerProbe.exe') @((Join-Path $out 'probe.json')) 'probe'
$after = Get-ProbeHashes
if (($before | ConvertTo-Json -Compress) -ne ($after | ConvertTo-Json -Compress)) { throw 'Probe inputs changed during execution.' }
$manifest = @{ inputs=$before; resultSha256=(Get-FileHash -LiteralPath (Join-Path $out 'probe.json') -Algorithm SHA256).Hash.ToLowerInvariant(); exitCode=0 }
[IO.File]::WriteAllText((Join-Path $out 'manifest.json'), ($manifest | ConvertTo-Json -Depth 5))
Write-Output (Join-Path $out 'probe.json')
