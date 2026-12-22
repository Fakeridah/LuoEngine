[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$StageRoot,
      [Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$stage=(Resolve-Path -LiteralPath $StageRoot).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path $out)) { throw 'Output must be a new directory directly under Out.' }
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    & $Executable @Arguments *> (Join-Path $out ($Label+'.log'))
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $out"}
}
$prepare=Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage) 'stage-verify'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'Visual Studio C++ tools are required.'}
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $out 'native'
Invoke-Checked $cmake @('-S',(Join-Path $stage 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64') 'configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoDeferredParity','--parallel','8') 'native-build'
$shaders=Join-Path $stage 'Engine\Shaders'; $synthetic=Join-Path $out 'synthetic'
New-Item -ItemType Directory -Path $synthetic | Out-Null
Invoke-Checked (Join-Path $native 'Release\LuoDeferredParity.exe') @($shaders,$synthetic) 'synthetic-capture'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\DeferredHost\VerifyDeferredParity.py'),'--candidate-dir',$synthetic) 'synthetic-compare'
$bin=Join-Path $out 'bin'
Invoke-Checked 'dotnet' @('build',(Join-Path $stage 'Tests\Rendering\HostCapture\Luo.Rendering.HostCapture.csproj'),'-c','Release',
    '--artifacts-path',(Join-Path $out 'obj'),'-o',$bin) 'host-build'
Copy-Item -LiteralPath (Join-Path $stage 'Out\native\Release\LuoNative.dll'),(Join-Path $stage 'Out\player\LUO.Game.dll') -Destination $bin
$reference=Join-Path $out 'reference'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tools\RebindVisualReference.py'),'--reference',
    (Join-Path $root 'Tests\Rendering\Captures\UnityFormalFxaa-2026-12-20\Reference'),'--new-levels',
    (Join-Path $stage 'Games\LUO\Levels'),'--output',$reference) 'rebind'
$images=Join-Path $out 'host'
Invoke-Checked 'dotnet' @((Join-Path $bin 'Luo.Rendering.HostCapture.dll'),(Join-Path $stage 'Games\LUO\LUO.luoproject'),
    (Join-Path $reference 'reference.json'),(Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'),$shaders,$images,'--strict') 'host-capture'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\DeferredSceneHost\VerifyDeferredScene.py'),'--candidate-dir',$images) 'host-compare'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage) 'stage-final-verify'
Write-Host "Deferred preview checks passed. See $out"
