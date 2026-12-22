param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under repository Out.'
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=if(Test-Path -LiteralPath $vswhere){ & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
$cmakeCommand=Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake=if($cmakeCommand){$cmakeCommand.Source} elseif($vs){Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'} else {throw 'CMake and Visual Studio C++ tools are required.'}
function Invoke-BridgeStep {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path (Split-Path -Parent $out) ((Split-Path -Leaf $out)+'.'+$Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
    Write-Host "$Label passed."
}
Invoke-BridgeStep 'python' @('-B',(Join-Path $PSScriptRoot 'Prepare.py'),'prepare',$out) 'prepare'
$stage=Join-Path $out 'source'
$cmakeStage=$stage.Replace('\','/')
$build=Join-Path $out 'native'
$core=Join-Path $root 'Tests\Rendering\TextureFiltering'
$project=Join-Path $PSScriptRoot 'Luo.Rendering.FilterBridgeHost.csproj'
Invoke-BridgeStep $cmake @('-S',$core,'-B',$build,'-G','Visual Studio 17 2022','-A','x64',"-DLUO_ROOT=$cmakeStage") 'configure'
Invoke-BridgeStep $cmake @('--build',$build,'--config','Release') 'native-build'
Invoke-BridgeStep 'dotnet' @('build',$project,'-c','Release',"-p:LuoRoot=$stage",'--artifacts-path',(Join-Path $out 'obj'),'-o',(Join-Path $out 'bin')) 'managed-build'
Invoke-BridgeStep 'dotnet' @((Join-Path $out 'bin\Luo.Rendering.FilterBridgeHost.dll'),(Join-Path $stage 'Engine\Shaders'),
    (Join-Path $build 'Release\LuoFilterCapture.dll'),(Join-Path $out 'capture')) 'gpu'
Invoke-BridgeStep 'python' @('-B',(Join-Path $PSScriptRoot 'Prepare.py'),'verify',$out) 'source-verify'
Write-Output (Join-Path $out 'capture\results.json')
