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
$contractPath=Join-Path $stage 'Engine\Managed\Luo.Engine\RenderContracts.cs'
$bridgePath=Join-Path $stage 'Apps\Player\RendererBridge.cs'
$contract=Get-Content -LiteralPath $contractPath -Raw
$bridge=Get-Content -LiteralPath $bridgePath -Raw
$hasContract=$contract -match 'Taa\s*=\s*3'
$hasBridge=$bridge.Contains('sourceLevel')
if($hasContract -ne $hasBridge){throw 'Shared TAA integration is incomplete.'}
$applied=-not $hasContract
if($applied) {
    $patch=Join-Path $root 'Tests\Rendering\CombinedParity\ProposedTaaContract.patch'
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change','--check',$patch) 'patch-check'
    Invoke-Checked 'git' @('-c','core.autocrlf=false','-C',$stage,'apply','--ignore-space-change',$patch) 'patch'
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(-not $vs){throw 'Visual Studio C++ tools are required.'}
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $out 'native'
Invoke-Checked $cmake @('-S',(Join-Path $stage 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64') 'native-configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoRenderingTests','LuoCaptureNative','--parallel','8') 'native-build'
Invoke-Checked (Join-Path $native 'Release\LuoRenderingTests.exe') @((Join-Path $stage 'Engine\Shaders')) 'native-test'
$capture=Join-Path $native 'Release\LuoCaptureNative.dll'
Copy-Item -LiteralPath (Join-Path $root 'Tests\Rendering\TemporalHost\BridgeProbe.cs.template') -Destination (Join-Path $out 'Program.cs')
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting><PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj" /><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs" /><Compile Include="$(LuoRoot)\Tests\Gameplay\BoxTestWorld.cs" Link="BoxTestWorld.cs" /></ItemGroup></Project>'
Set-Content -LiteralPath (Join-Path $out 'Probe.csproj') -Value $project -Encoding utf8
Invoke-Checked 'dotnet' @('build',(Join-Path $out 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stage",'--artifacts-path',(Join-Path $out 'obj'),'-o',(Join-Path $out 'bin')) 'bridge-build'
Invoke-Checked 'dotnet' @((Join-Path $out 'bin\Probe.dll'),$capture,(Join-Path $stage 'Engine\Shaders'),$out) 'bridge-probe'
function Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$inputs=@{}
foreach($name in @('Engine\Native\src\renderer.cpp','Engine\Native\src\renderer_extensions.h',
    'Engine\Managed\Luo.Rendering\Renderer.cs','Engine\Managed\Luo.Rendering\Native.cs',
    'Tests\Rendering\RenderingTests.cpp','Tests\Rendering\CaptureNative.cpp',
    'Engine\Managed\Luo.Engine\RenderContracts.cs','Apps\Player\RendererBridge.cs')) {
    $inputs[$name.Replace('\','/')]=Hash (Join-Path $stage $name)
}
Get-ChildItem -LiteralPath (Join-Path $stage 'Engine\Shaders') -File | ForEach-Object {
    $inputs['Engine/Shaders/'+$_.Name]=Hash $_.FullName
}
@{patchApplied=$applied; sourceManifestSha256=Hash ($stage+'.sources.json'); captureSha256=Hash $capture
  probeSha256=Hash (Join-Path $out 'Program.cs'); inputs=$inputs
  result=(Get-Content -LiteralPath (Join-Path $out 'bridge-probe.log') -Raw | ConvertFrom-Json)
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host "Temporal bridge checks passed. See $out"
