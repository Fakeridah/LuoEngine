param(
    [Parameter(Mandatory=$true)][string]$Output,
    [string]$Unity='D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under repository Out.'
}
if (!(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw 'Unity executable not found.' }
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=if(Test-Path -LiteralPath $vswhere){ & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
$cmakeCommand=Get-Command cmake.exe -ErrorAction SilentlyContinue
$cmake=if($cmakeCommand){$cmakeCommand.Source} elseif($vs){Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'} else {throw 'CMake and Visual Studio C++ tools are required.'}
function Invoke-ParityStep {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path (Split-Path -Parent $out) ((Split-Path -Leaf $out)+'.'+$Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
    Write-Host "$Label passed."
}
function Get-ParityHashes {
    $files=@(Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File | Where-Object { $_.FullName -notlike '*__pycache__*' })
    $files+=Get-Item -LiteralPath (Join-Path $root 'Tests\Rendering\SamplerProbe\SamplerProbe.shader')
    $hashes=[ordered]@{}
    foreach($file in $files | Sort-Object FullName){
        $hashes[$file.FullName.Substring($root.Length+1).Replace('\','/')] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $hashes
}
$before=Get-ParityHashes
Invoke-ParityStep 'python' @('-B',(Join-Path $root 'Tests\Rendering\TextureFilterScene\Prepare.py'),'prepare',$out) 'prepare'
Invoke-ParityStep 'python' @('-B',(Join-Path $PSScriptRoot 'PrepareUnity.py'),(Join-Path $out 'unity')) 'unity-prepare'
$unityLog=Join-Path $out 'unity-editor.log'
$arguments=@('-batchmode','-quit','-force-d3d11','-projectPath',('"' + (Join-Path $out 'unity') + '"'),
    '-executeMethod','FilterParityCapture.Run','-logFile',('"' + $unityLog + '"'))
$process=Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $out 'unity\unity.json'))) {
    throw "Unity capture failed. See $unityLog"
}
Write-Host 'Unity capture passed.'
$stage=Join-Path $out 'source'
$cmakeStage=$stage.Replace('\','/')
$build=Join-Path $out 'native-build'
Invoke-ParityStep $cmake @('-S',$PSScriptRoot,'-B',$build,'-G','Visual Studio 17 2022','-A','x64',"-DLUO_ROOT=$cmakeStage") 'configure'
Invoke-ParityStep $cmake @('--build',$build,'--config','Release') 'build'
Invoke-ParityStep (Join-Path $build 'Release\LuoFilterParity.exe') @((Join-Path $stage 'Engine\Shaders\Lit.hlsl'),(Join-Path $out 'native.json')) 'native'
Invoke-ParityStep 'python' @('-B',(Join-Path $PSScriptRoot 'Analyze.py'),$out) 'analysis'
Invoke-ParityStep 'python' @('-B',(Join-Path $root 'Tests\Rendering\TextureFilterScene\Prepare.py'),'verify',$out) 'source-verify'
$after=Get-ParityHashes
if (($before | ConvertTo-Json -Compress) -ne ($after | ConvertTo-Json -Compress)) { throw 'Parity inputs changed during execution.' }
@{ inputs=$before; unityExitCode=$process.ExitCode; analysisSha256=(Get-FileHash -LiteralPath (Join-Path $out 'analysis.json') -Algorithm SHA256).Hash.ToLowerInvariant() } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'parity-manifest.json') -Encoding utf8
Write-Output (Join-Path $out 'analysis.json')
