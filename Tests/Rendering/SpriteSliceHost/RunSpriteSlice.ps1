[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputRoot)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under Out.'
}
New-Item -ItemType Directory -Path $out | Out-Null
function Get-SourceHashes {
    $files=@()
    foreach ($dir in @('Engine\Native','Engine\Shaders','Engine\Managed','Apps\Player','Tests\Rendering\SpriteSliceHost','ThirdParty\JoltPhysics-5.7.0\Jolt','ThirdParty\JoltPhysics-5.7.0\Build')) {
        $files+=Get-ChildItem -LiteralPath (Join-Path $root $dir) -Recurse -File |
            Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -and $_.FullName -notmatch '\\Evidence-[^\\]+\\' }
    }
    foreach ($name in @('CMakeLists.txt','Tests\Rendering\CMakeLists.txt','Tests\Rendering\CaptureNative.cpp',
                         'Games\LUO\Content\UI\UnityBackground.png')) {
        $files+=Get-Item -LiteralPath (Join-Path $root $name)
    }
    $hashes=[ordered]@{}
    foreach ($file in $files | Sort-Object FullName -Unique) {
        $relative=$file.FullName.Substring($root.Length+1).Replace('\','/')
        $hashes[$relative]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $hashes
}
$before=Get-SourceHashes
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'sources.json') -Encoding utf8
function Invoke-Checked([string]$exe,[string[]]$arguments,[string]$label) {
    & $exe @arguments *> (Join-Path $out ($label+'.log'))
    if ($LASTEXITCODE -ne 0) { throw "$label failed. See $out." }
}
$vswhere=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Visual Studio C++ tools were not found.' }
$cmake=Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$production=Join-Path $out 'production-native'
Invoke-Checked $cmake @('-S',$root,'-B',$production,'-G','Visual Studio 17 2022','-A','x64',"-DCMAKE_GENERATOR_INSTANCE=$vs") 'production-configure'
Invoke-Checked $cmake @('--build',$production,'--config','Release','--target','LuoNative','--parallel','8') 'production-build'
$productionDll=Join-Path $production 'Release\LuoNative.dll'
$module=[System.Runtime.InteropServices.NativeLibrary]::Load($productionDll)
try { [System.Runtime.InteropServices.NativeLibrary]::GetExport($module,'LuoRendererDrawScreenSpriteMipmapped') | Out-Null }
finally { [System.Runtime.InteropServices.NativeLibrary]::Free($module) }
$native=Join-Path $out 'native'
Invoke-Checked $cmake @('-S',(Join-Path $root 'Tests\Rendering'),'-B',$native,'-G','Visual Studio 17 2022','-A','x64',"-DCMAKE_GENERATOR_INSTANCE=$vs") 'configure'
Invoke-Checked $cmake @('--build',$native,'--config','Release','--target','LuoCaptureNative','--parallel','8') 'native-build'
Invoke-Checked 'dotnet' @('build',(Join-Path $root 'Apps\Player\LuoPlayer.csproj'),'-c','Release','--artifacts-path',(Join-Path $out 'player-obj'),'-o',(Join-Path $out 'player-bin')) 'player-build'
Invoke-Checked 'dotnet' @('build',(Join-Path $PSScriptRoot 'Luo.Rendering.SpriteSliceHost.csproj'),'-c','Release','--artifacts-path',(Join-Path $out 'test-obj'),'-o',(Join-Path $out 'test-bin')) 'test-build'
$dll=Join-Path $native 'Release\LuoCaptureNative.dll'
Invoke-Checked 'dotnet' @((Join-Path $out 'test-bin\Luo.Rendering.SpriteSliceHost.dll'),
    (Join-Path $root 'Engine\Shaders'),$dll,(Join-Path $out 'images'),
    (Join-Path $root 'Games\LUO\Content\UI\UnityBackground.png'),(Join-Path $PSScriptRoot 'UnityBackground.json')) 'gpu'
$after=Get-SourceHashes
if (($before | ConvertTo-Json -Depth 5 -Compress) -cne ($after | ConvertTo-Json -Depth 5 -Compress)) {
    throw 'Source inputs changed during the test.'
}
@{ sourceManifestSha256=(Get-FileHash (Join-Path $out 'sources.json') -Algorithm SHA256).Hash.ToLowerInvariant()
   captureNativeSha256=(Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
   productionNativeSha256=(Get-FileHash $productionDll -Algorithm SHA256).Hash.ToLowerInvariant()
   testAssemblySha256=(Get-FileHash (Join-Path $out 'test-bin\Luo.Rendering.SpriteSliceHost.dll') -Algorithm SHA256).Hash.ToLowerInvariant()
   result='passed' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'run.json') -Encoding utf8
Write-Host "Sprite slice checks passed. See $out"
