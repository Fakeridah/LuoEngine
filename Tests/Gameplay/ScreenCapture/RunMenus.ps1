[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Stage,
    [Parameter(Mandatory=$true)][string]$PhysicsNativeDirectory,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$stagePath = (Resolve-Path -LiteralPath $Stage).Path
$physics = (Resolve-Path -LiteralPath $PhysicsNativeDirectory).Path
$physicsDll = Join-Path $physics 'LuoNative.dll'
if (!(Test-Path -LiteralPath $physicsDll -PathType Leaf)) { throw 'Missing physics library.' }
$out = [IO.Path]::GetFullPath($OutputRoot)
$outRoot = (Resolve-Path -LiteralPath (Join-Path $root 'Out')).Path + [IO.Path]::DirectorySeparatorChar
if (!$out.StartsWith($outRoot, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new path under Out.'
}
New-Item -ItemType Directory -Path $out | Out-Null
function Get-MenuHash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
function Invoke-MenuCommand([string]$exe,[string[]]$arguments,[string]$name) {
    & $exe @arguments *> (Join-Path $out ($name + '.log'))
    if ($LASTEXITCODE -ne 0) { throw "$name failed. See its log." }
}
$probePath = Join-Path $PSScriptRoot 'Program.cs'
$probeHash = Get-MenuHash $probePath
$scriptHash = Get-MenuHash $PSCommandPath
$verify = Join-Path $root 'Tools/VerifyPublishSources.py'
Invoke-MenuCommand 'python' @('-B',$verify,$stagePath) 'source-before'
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'Visual Studio C++ tools are required.' }
$cmake = Join-Path $vs 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
$native = Join-Path $out 'native'
Invoke-MenuCommand $cmake @('-S',(Join-Path $stagePath 'Tests/Rendering'),'-B',$native,
    '-G','Visual Studio 17 2022','-A','x64',"-DCMAKE_GENERATOR_INSTANCE=$vs") 'configure'
Invoke-MenuCommand $cmake @('--build',$native,'--config','Release','--target','LuoCaptureNative','--parallel','8') 'native-build'
Copy-Item -LiteralPath $probePath -Destination (Join-Path $out 'Program.cs')
$project = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks><PlatformTarget>x64</PlatformTarget></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Games\LUO\LUO.Game.csproj"/><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Runtime\Luo.Runtime.csproj"/><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj"/><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs"/></ItemGroup></Project>'
[IO.File]::WriteAllText((Join-Path $out 'Probe.csproj'), $project)
Invoke-MenuCommand 'dotnet' @('build',(Join-Path $out 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stagePath",
    '--artifacts-path',(Join-Path $out 'artifacts'),'-o',(Join-Path $out 'bin')) 'managed-build'
$capture = Join-Path $native 'Release/LuoCaptureNative.dll'
$previousPhysics = $env:LUO_NATIVE_DIR
try {
    $env:LUO_NATIVE_DIR = $physics
    Invoke-MenuCommand 'dotnet' @((Join-Path $out 'bin/Probe.dll'),(Join-Path $stagePath 'Games/LUO/LUO.luoproject'),
        $capture,(Join-Path $out 'images'),'--menus-only') 'capture'
} finally { $env:LUO_NATIVE_DIR = $previousPhysics }
if ($probeHash -ne (Get-MenuHash $probePath) -or $scriptHash -ne (Get-MenuHash $PSCommandPath)) {
    throw 'Capture tools changed during execution.'
}
Invoke-MenuCommand 'python' @('-B',$verify,$stagePath) 'source-after'
$images = @{}
foreach ($name in @('home','about','confirmation','load-error','chapters','settings')) {
    $images[$name] = Get-MenuHash (Join-Path $out "images/$name.png")
}
@{scope='Hidden menu-only GPU capture'; stage=$stagePath; probeSha256=$probeHash; scriptSha256=$scriptHash;
    captureNativeSha256=Get-MenuHash $capture; physicsNativeSha256=Get-MenuHash $physicsDll; images=$images} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8
Write-Host "Menu capture completed: $out"
