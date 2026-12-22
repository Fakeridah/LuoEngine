[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under repository Out.'
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=if(Test-Path -LiteralPath $vswhere){ & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
$cmakeCommand=Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake=if($cmakeCommand){$cmakeCommand.Source} elseif($vs){Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'} else {throw 'CMake or Visual Studio was not found.'}
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path $out ($Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
    Write-Host "$Label passed."
}
$inputs=@(
    (Join-Path $root 'Tests\Rendering\CMakeLists.txt'),
    (Join-Path $root 'Tests\Rendering\CaptureNative.cpp'),
    (Join-Path $root 'Tests\Rendering\RenderingTests.cpp'),
    (Join-Path $root 'Engine\Native\src\renderer.cpp'),
    (Join-Path $root 'Engine\Native\src\renderer_particles.h'),
    (Join-Path $root 'Engine\Native\include\luo_particles.h'),
    (Join-Path $root 'Engine\Native\include\luo_api.h'),
    (Join-Path $PSScriptRoot 'Program.cs'),
    (Join-Path $PSScriptRoot 'Luo.Rendering.AnisotropyHost.csproj'),
    (Join-Path $PSScriptRoot 'RunAnisotropy.ps1')
)
$inputs+=@(Get-ChildItem -LiteralPath (Join-Path $root 'Engine\Native\src') -File -Filter '*.h' | ForEach-Object FullName)
$inputs+=@(Get-ChildItem -LiteralPath (Join-Path $root 'Engine\Native\src') -File -Filter '*.inc' | ForEach-Object FullName)
$inputs+=@(Get-ChildItem -LiteralPath (Join-Path $root 'Engine\Managed\Luo.Engine') -File -Filter '*.cs' | ForEach-Object FullName)
$inputs+=@(Get-ChildItem -LiteralPath (Join-Path $root 'Engine\Shaders') -File | ForEach-Object FullName)
$inputs+=@(Get-ChildItem -LiteralPath (Join-Path $root 'Engine\Managed\Luo.Rendering') -File -Filter '*.cs' | ForEach-Object FullName)
$inputs=@($inputs | Sort-Object -Unique)
function Get-InputHashes {
    $hashes=[ordered]@{}
    foreach($file in $inputs) {
        $relative=$file.Substring($root.Length+1).Replace('\','/')
        $hashes[$relative]=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $hashes
}
$before=Get-InputHashes
$native=Join-Path $out 'native'
$config=@('-S',(Join-Path $root 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64')
if($vs){$config+="-DCMAKE_GENERATOR_INSTANCE=$vs"}
Invoke-Checked $cmake $config 'configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoCaptureNative','LuoRenderingTests','--parallel','8') 'native-build'
Invoke-Checked (Join-Path $native 'Release\LuoRenderingTests.exe') @((Join-Path $root 'Engine\Shaders')) 'rendering-tests'
$bin=Join-Path $out 'bin'
Invoke-Checked 'dotnet' @('build',(Join-Path $PSScriptRoot 'Luo.Rendering.AnisotropyHost.csproj'),'-c','Release',
    '--artifacts-path',(Join-Path $out 'artifacts'),'-o',$bin) 'host-build'
$capture=Join-Path $native 'Release\LuoCaptureNative.dll'
Invoke-Checked 'dotnet' @((Join-Path $bin 'Luo.Rendering.AnisotropyHost.dll'),(Join-Path $root 'Engine\Shaders'),$capture,(Join-Path $out 'images')) 'anisotropy-tests'
$after=Get-InputHashes
if(($before | ConvertTo-Json -Depth 4 -Compress) -ne ($after | ConvertTo-Json -Depth 4 -Compress)) {
    throw 'Renderer inputs changed during the run.'
}
$artifacts=[ordered]@{}
foreach($file in (Get-ChildItem -LiteralPath (Join-Path $out 'images') -File)) {
    $artifacts['images/'+$file.Name]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
@{utc=[DateTime]::UtcNow.ToString('o');inputs=$before;artifacts=$artifacts;
  captureSha256=(Get-FileHash -LiteralPath $capture -Algorithm SHA256).Hash.ToLowerInvariant()} |
  ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host "Material anisotropy checks passed. See $out"
