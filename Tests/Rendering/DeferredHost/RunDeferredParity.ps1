[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$stage=$out+'-stage'
if((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path $out) -or
   (Test-Path $stage) -or (Test-Path ($stage+'.sources.json'))) {
    throw 'Output and stage must be new paths directly under Out.'
}
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path $out ($Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
}
$prepare=Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
Invoke-Checked 'python' @('-B',$prepare,'snapshot',$stage) 'snapshot'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage,'--check-current') 'snapshot-verify'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'Visual Studio C++ tools are required.'}
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $out 'native'
Invoke-Checked $cmake @('-S',(Join-Path $stage 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64') 'configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoDeferredParity','LuoRenderingTests','--parallel','8') 'build'
$shaders=Join-Path $stage 'Engine\Shaders'
Invoke-Checked (Join-Path $native 'Release\LuoRenderingTests.exe') @($shaders) 'native-test'
$images=Join-Path $out 'images'
New-Item -ItemType Directory -Path $images | Out-Null
Invoke-Checked (Join-Path $native 'Release\LuoDeferredParity.exe') @($shaders,$images) 'captures'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\DeferredHost\VerifyDeferredParity.py'),'--candidate-dir',$images) 'comparison'
Write-Host "Deferred parity checks passed. See $out"
