[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string]$PhysicsNativeDirectory
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$output=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$stage=$output+'-stage'
if ((Split-Path -Parent $output) -ne (Join-Path $root 'Out') -or
    (Test-Path $output) -or (Test-Path $stage) -or (Test-Path ($stage+'.sources.json'))) {
    throw 'Output and stage must be new paths directly under Out.'
}
if (!$PhysicsNativeDirectory) { $PhysicsNativeDirectory=Join-Path $root 'Out\native\Release' }
$physics=(Resolve-Path -LiteralPath $PhysicsNativeDirectory).Path
$physicsDll=Join-Path $physics 'LuoNative.dll'
if (!(Test-Path -LiteralPath $physicsDll)) { throw 'Build LuoNative before running the capture.' }
function Get-CaptureHash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$probeHash=Get-CaptureHash (Join-Path $PSScriptRoot 'Program.cs')
$scriptHash=Get-CaptureHash $PSCommandPath
New-Item -ItemType Directory -Path $output | Out-Null
function Invoke-CaptureCommand([string]$exe,[string[]]$arguments,[string]$name) {
    & $exe @arguments *> (Join-Path $output ($name+'.log'))
    if ($LASTEXITCODE -ne 0) { throw "$name failed. See the output log." }
}
$prepare=Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
Invoke-CaptureCommand 'python' @('-B',$prepare,'snapshot',$stage) 'snapshot'
Invoke-CaptureCommand 'python' @('-B',$prepare,'verify',$stage,'--check-current') 'snapshot-verify'
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio C++ tools are required.' }
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$native=Join-Path $output 'native'
Invoke-CaptureCommand $cmake @('-S',(Join-Path $stage 'Tests\Rendering'),'-B',$native,
    '-G','Visual Studio 17 2022','-A','x64',"-DCMAKE_GENERATOR_INSTANCE=$vs") 'configure'
Invoke-CaptureCommand $cmake @('--build',$native,'--config','Release','--target','LuoCaptureNative','--parallel','8') 'native-build'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Program.cs') -Destination (Join-Path $output 'Program.cs')
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks><PlatformTarget>x64</PlatformTarget></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Games\LUO\LUO.Game.csproj"/><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Runtime\Luo.Runtime.csproj"/><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj"/><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs"/></ItemGroup></Project>'
[IO.File]::WriteAllText((Join-Path $output 'Probe.csproj'),$project)
Invoke-CaptureCommand 'dotnet' @('build',(Join-Path $output 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stage",
    '--artifacts-path',(Join-Path $output 'artifacts'),'-o',(Join-Path $output 'bin')) 'managed-build'
$capture=Join-Path $native 'Release\LuoCaptureNative.dll'
$previousPhysics=$env:LUO_NATIVE_DIR
try {
    $env:LUO_NATIVE_DIR=$physics
    Invoke-CaptureCommand 'dotnet' @((Join-Path $output 'bin\Probe.dll'),
        (Join-Path $stage 'Games\LUO\LUO.luoproject'),$capture,(Join-Path $output 'images')) 'capture'
} finally { $env:LUO_NATIVE_DIR=$previousPhysics }
if ($probeHash -ne (Get-CaptureHash (Join-Path $PSScriptRoot 'Program.cs')) -or
    $scriptHash -ne (Get-CaptureHash $PSCommandPath)) { throw 'Capture probe changed during execution.' }
Invoke-CaptureCommand 'python' @('-B',$prepare,'verify',$stage,'--check-current') 'final-source-verify'
$images=@{}
foreach($name in @('taa-preview-initial.png','taa-preview-moved.png','portal-demo-character-moving.png',
    'portal-demo-character-hidden.png','portal-demo-character-restored.png','first-level-lit-imported.png',
    'first-level-lit-fallback.png','first-level-lit-restored.png')) {
    $images[$name]=Get-CaptureHash (Join-Path $output "images\$name")
}
@{ scope='Hidden production game and menu GPU capture; original dynamic visual parity remains unverified';
    sourceManifestSha256=Get-CaptureHash ($stage+'.sources.json');
    probeSha256=$probeHash; scriptSha256=$scriptHash; captureNativeSha256=Get-CaptureHash $capture;
    physicsNativeSha256=Get-CaptureHash $physicsDll; images=$images } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'manifest.json') -Encoding utf8
Write-Host "TAA preview capture passed. See $output"
