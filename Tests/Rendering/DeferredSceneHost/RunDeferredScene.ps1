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
$hostShell=(Get-Process -Id $PID).Path
Invoke-Checked $hostShell @('-NoProfile','-File',(Join-Path $stage 'Build.ps1'),'-RunGpuTests','-RequireGame','-RequireRenderer') 'root-build'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'
Invoke-Checked $cmake @('--build',(Join-Path $stage 'Out\RenderingTests'),'--config','Release','--target','LuoCaptureNative','--parallel','8') 'capture-build'
$bin=Join-Path $out 'bin'
Invoke-Checked 'dotnet' @('build',(Join-Path $stage 'Tests\Rendering\HostCapture\Luo.Rendering.HostCapture.csproj'),'-c','Release',
    '--artifacts-path',(Join-Path $out 'obj'),'-o',$bin) 'host-build'
Copy-Item -LiteralPath (Join-Path $stage 'Out\native\Release\LuoNative.dll') -Destination $bin
Copy-Item -LiteralPath (Join-Path $stage 'Out\player\LUO.Game.dll') -Destination $bin
$reference=Join-Path $out 'reference'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tools\RebindVisualReference.py'),
    '--reference',(Join-Path $root 'Tests\Rendering\Captures\UnityFormalFxaa-2026-12-20\Reference'),
    '--new-levels',(Join-Path $stage 'Games\LUO\Levels'),'--output',$reference) 'rebind'
$images=Join-Path $out 'images'
Invoke-Checked 'dotnet' @((Join-Path $bin 'Luo.Rendering.HostCapture.dll'),(Join-Path $stage 'Games\LUO\LUO.luoproject'),
    (Join-Path $reference 'reference.json'),$native,(Join-Path $stage 'Engine\Shaders'),$images,'--strict') 'capture'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\HostCapture\VerifyHostCapture.py'),
    '--capture',$images,'--root',$stage,'--reference',(Join-Path $reference 'reference.json'),
    '--export-report',(Join-Path $stage 'Games\LUO\Content\export-report.json'),
    '--capture-native',$native,'--physics-native',(Join-Path $bin 'LuoNative.dll'),
    '--game-assembly',(Join-Path $bin 'LUO.Game.dll'),'--strict') 'capture-verify'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\DeferredSceneHost\VerifyDeferredScene.py'),
    '--candidate-dir',$images) 'comparison'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage,'--check-current') 'final-source-verify'
@{sourceManifestSha256=(Get-FileHash -LiteralPath ($stage+'.sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
  captureNativeSha256=(Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash.ToLowerInvariant()
  referenceSha256=(Get-FileHash -LiteralPath (Join-Path $reference 'reference.json') -Algorithm SHA256).Hash.ToLowerInvariant()
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'run.json') -Encoding utf8
Write-Host "Deferred scene checks passed. See $out"
