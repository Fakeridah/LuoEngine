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
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'),'snapshot',$stage) 'snapshot'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'),'verify',$stage,'--check-current') 'snapshot-verify'
$contract=Join-Path $stage 'Engine\Managed\Luo.Engine\RenderContracts.cs'
$patch=Join-Path $root 'Tests\Rendering\CombinedParity\ProposedTemporalUpscaleContract.patch'
$applied=!(Get-Content -LiteralPath $contract -Raw).Contains('Temporal = 2')
if($applied) {
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change','--check',$patch) 'patch-check'
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change',$patch) 'patch'
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'Visual Studio C++ tools are required.'}
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $out 'native'
Invoke-Checked $cmake @('-S',(Join-Path $stage 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64') 'configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoRenderingTests','LuoCaptureNative','LuoTemporalUpscaleParity','--parallel','8') 'build'
$shaders=Join-Path $stage 'Engine\Shaders'
Invoke-Checked (Join-Path $native 'Release\LuoRenderingTests.exe') @($shaders) 'native-test'
$images=Join-Path $out 'images'
$hostDir=Join-Path $out 'host'
New-Item -ItemType Directory -Path $images,$hostDir | Out-Null
Invoke-Checked (Join-Path $native 'Release\LuoTemporalUpscaleParity.exe') @($shaders,$images) 'captures'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\TemporalUpscaleHost\VerifyTemporalUpscale.py'),'--capture-dir',$images) 'metrics'
Copy-Item -LiteralPath (Join-Path $stage 'Tests\Rendering\TemporalUpscaleHost\BridgeProbe.cs.template') -Destination (Join-Path $hostDir 'Program.cs')
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting><PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj" /><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs" /><Compile Include="$(LuoRoot)\Tests\Gameplay\BoxTestWorld.cs" Link="BoxTestWorld.cs" /></ItemGroup></Project>'
Set-Content -LiteralPath (Join-Path $hostDir 'Probe.csproj') -Value $project -Encoding utf8
Invoke-Checked 'dotnet' @('build',(Join-Path $hostDir 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stage",'--artifacts-path',(Join-Path $hostDir 'obj'),'-o',(Join-Path $hostDir 'bin')) 'host-build'
Invoke-Checked 'dotnet' @((Join-Path $hostDir 'bin\Probe.dll'),(Join-Path $native 'Release\LuoCaptureNative.dll'),$shaders,$hostDir) 'host-probe'
@{patchApplied=$applied
  sourceManifestSha256=(Get-FileHash -LiteralPath ($stage+'.sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
  contractSha256=(Get-FileHash -LiteralPath $contract -Algorithm SHA256).Hash.ToLowerInvariant()
  captureNativeSha256=(Get-FileHash -LiteralPath (Join-Path $native 'Release\LuoCaptureNative.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
  result=(Get-Content -LiteralPath (Join-Path $out 'host-probe.log') -Raw | ConvertFrom-Json)
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host "Temporal upscale checks passed. See $out"
