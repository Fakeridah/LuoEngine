[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$UnityResults,
    [Parameter(Mandatory=$true)][string]$CaptureDll,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under Out.'
}
$unity=(Resolve-Path -LiteralPath $UnityResults).Path
$capture=(Resolve-Path -LiteralPath $CaptureDll).Path
New-Item -ItemType Directory -Path $out | Out-Null
function Invoke-Checked([string]$exe,[string[]]$arguments,[string]$label) {
    & $exe @arguments *> (Join-Path $out ($label+'.log'))
    if ($LASTEXITCODE -ne 0) { throw "$label failed. See $out." }
}
Invoke-Checked 'python' @('-B',(Join-Path $PSScriptRoot 'SourceManifest.py'),'--write',(Join-Path $out 'sources.json')) 'source-snapshot'
Invoke-Checked 'dotnet' @('build',(Join-Path $PSScriptRoot 'Luo.Rendering.UnityCanvasNative.csproj'),'-c','Release',
    '--artifacts-path',(Join-Path $out 'obj'),'-o',(Join-Path $out 'bin')) 'build'
Invoke-Checked 'dotnet' @((Join-Path $out 'bin\Luo.Rendering.UnityCanvasNative.dll'),
    (Join-Path $root 'Engine\Shaders'),$capture,(Join-Path $root 'Games\LUO\Content\UI\UnityBackground.png'),
    (Join-Path $root 'Tests\Rendering\SpriteSliceHost\UnityBackground.json'),(Join-Path $out 'native')) 'native'
Invoke-Checked 'python' @('-B',(Join-Path $PSScriptRoot 'CompareUnityCanvas.py'),
    '--unity',$unity,'--native',(Join-Path $out 'native'),'--output',(Join-Path $out 'comparison')) 'compare'
Invoke-Checked 'python' @('-B',(Join-Path $PSScriptRoot 'SourceManifest.py'),'--check',(Join-Path $out 'sources.json')) 'source-verify'
@{ sourceManifestSha256=(Get-FileHash (Join-Path $out 'sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
   captureDllSha256=(Get-FileHash $capture -Algorithm SHA256).Hash.ToLowerInvariant()
   comparisonSha256=(Get-FileHash (Join-Path $out 'comparison\comparison.json') -Algorithm SHA256).Hash.ToLowerInvariant()
   result='passed' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'run.json') -Encoding utf8
Write-Host "Canvas comparison passed. See $out"
