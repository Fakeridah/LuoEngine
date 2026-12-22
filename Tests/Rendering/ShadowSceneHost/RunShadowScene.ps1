[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$StageRoot,
      [Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$stage=(Resolve-Path -LiteralPath $StageRoot).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path $out)) {
    throw 'Output must be a new directory directly under Out.'
}
$native=Join-Path $stage 'Out\RenderingTests\Release\LuoCaptureNative.dll'
$physics=Join-Path $stage 'Out\native\Release\LuoNative.dll'
$game=Join-Path $stage 'Out\player\LUO.Game.dll'
foreach($path in @($native,$physics,$game,($stage+'.sources.json'))) {
    if(-not (Test-Path -LiteralPath $path)) { throw "Missing stage build input: $path" }
}
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked {
    param([string]$Executable,[string[]]$Arguments,[string]$Label)
    $log=Join-Path $out ($Label+'.log')
    & $Executable @Arguments *> $log
    if($LASTEXITCODE -ne 0){throw "$Label failed. See $log"}
}
$prepare=Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage) 'stage-verify'
$probe=Join-Path $PSScriptRoot 'Program.cs.template'
Copy-Item -LiteralPath $probe -Destination (Join-Path $out 'Program.cs')
$project='<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0-windows</TargetFramework><UseWindowsForms>true</UseWindowsForms><EnableWindowsTargeting>true</EnableWindowsTargeting><PlatformTarget>x64</PlatformTarget><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Runtime\Luo.Runtime.csproj" /><ProjectReference Include="$(LuoRoot)\Engine\Managed\Luo.Rendering\Luo.Rendering.csproj" /><Compile Include="$(LuoRoot)\Apps\Player\RendererBridge.cs" Link="RendererBridge.cs" /></ItemGroup></Project>'
Set-Content -LiteralPath (Join-Path $out 'Probe.csproj') -Value $project -Encoding utf8
Invoke-Checked 'dotnet' @('build',(Join-Path $out 'Probe.csproj'),'-c','Release',"-p:LuoRoot=$stage",
    '--artifacts-path',(Join-Path $out 'obj'),'-o',(Join-Path $out 'bin')) 'build'
Copy-Item -LiteralPath $physics,$game -Destination (Join-Path $out 'bin')
$reference=Join-Path $out 'reference'
Invoke-Checked 'python' @('-B',(Join-Path $root 'Tools\RebindVisualReference.py'),
    '--reference',(Join-Path $root 'Tests\Rendering\Captures\UnityFormalFxaa-2026-12-20\Reference'),
    '--new-levels',(Join-Path $stage 'Games\LUO\Levels'),'--output',$reference) 'rebind'
Invoke-Checked 'dotnet' @((Join-Path $out 'bin\Probe.dll'),(Join-Path $stage 'Games\LUO\LUO.luoproject'),
    (Join-Path $reference 'reference.json'),$native,(Join-Path $stage 'Engine\Shaders'),(Join-Path $out 'images')) 'probe'
Invoke-Checked 'python' @('-B',$prepare,'verify',$stage) 'stage-final-verify'
@{sourceManifestSha256=(Get-FileHash -LiteralPath ($stage+'.sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
  probeSha256=(Get-FileHash -LiteralPath $probe -Algorithm SHA256).Hash.ToLowerInvariant()
  captureNativeSha256=(Get-FileHash -LiteralPath $native -Algorithm SHA256).Hash.ToLowerInvariant()
  physicsNativeSha256=(Get-FileHash -LiteralPath $physics -Algorithm SHA256).Hash.ToLowerInvariant()
  gameAssemblySha256=(Get-FileHash -LiteralPath $game -Algorithm SHA256).Hash.ToLowerInvariant()
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'run.json') -Encoding utf8
Write-Host "Shadow scene checks passed. See $out"
