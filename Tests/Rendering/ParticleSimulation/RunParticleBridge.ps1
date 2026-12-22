[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputRoot,
      [Parameter(Mandatory=$true)][string]$CaptureNative)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$stage=$out+'-stage'
if((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path $out) -or
   (Test-Path $stage) -or (Test-Path ($stage+'.sources.json'))) {
    throw 'Output and stage must be new paths directly under repository Out.'
}
$capture=(Resolve-Path -LiteralPath $CaptureNative).Path
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path $out ($Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
}
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'),'snapshot',$stage) 'snapshot'
$contractPath=Join-Path $stage 'Engine\Managed\Luo.Engine\RenderContracts.cs'
$bridgePath=Join-Path $stage 'Apps\Player\RendererBridge.cs'
$contract=Get-Content -LiteralPath $contractPath -Raw
$bridge=Get-Content -LiteralPath $bridgePath -Raw
$hasContract=$contract.Contains('List<SceneParticleBatch>')
$hasBridge=$bridge.Contains('features.ParticleBatches')
if($hasContract -ne $hasBridge){throw 'Shared particle integration is incomplete.'}
$applied=-not $hasContract
if($applied) {
    $patch=Join-Path $root 'Tests\Rendering\CombinedParity\ProposedProductionParticleContract.patch'
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change','--check',$patch) 'patch-check'
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change',$patch) 'patch'
}
Copy-Item -LiteralPath (Join-Path $stage 'Tests\Rendering\ParticleSimulation\BridgeProbe.cs.template') -Destination (Join-Path $out 'Program.cs')
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting><PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj" /><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs" /><Compile Include="$(LuoRoot)\Tests\Gameplay\BoxTestWorld.cs" Link="BoxTestWorld.cs" /></ItemGroup></Project>'
Set-Content -LiteralPath (Join-Path $out 'Probe.csproj') -Value $project -Encoding utf8
Invoke-Checked 'dotnet' @('build',(Join-Path $out 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stage",
    '--artifacts-path',(Join-Path $out 'obj'),'-o',(Join-Path $out 'bin')) 'build'
Invoke-Checked 'dotnet' @((Join-Path $out 'bin\Probe.dll'),$capture,(Join-Path $stage 'Engine\Shaders'),$out) 'probe'
@{patchApplied=$applied
  sourceManifestSha256=(Get-FileHash -LiteralPath ($stage+'.sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
  captureNativeSha256=(Get-FileHash -LiteralPath $capture -Algorithm SHA256).Hash.ToLowerInvariant()
  contractSha256=(Get-FileHash -LiteralPath $contractPath -Algorithm SHA256).Hash.ToLowerInvariant()
  bridgeSha256=(Get-FileHash -LiteralPath $bridgePath -Algorithm SHA256).Hash.ToLowerInvariant()
  probeSha256=(Get-FileHash -LiteralPath (Join-Path $out 'Program.cs') -Algorithm SHA256).Hash.ToLowerInvariant()
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host "Particle bridge checks passed. See $out"
