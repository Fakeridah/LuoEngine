# T-F6: Pack browser build to Out/web/LuoEngine (do not run automatically).
param(
  [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
  [string]$OutDir = (Join-Path $RepoRoot 'Out\web\LuoEngine')
)

$ErrorActionPreference = 'Stop'
$WebHost = Join-Path $RepoRoot 'Engine\Managed\Luo.WebHost\Luo.WebHost.csproj'
$Web = Join-Path $RepoRoot 'Web'
$Games = Join-Path $RepoRoot 'Games\LUO'

Write-Host "Publishing WASM host..."
dotnet publish $WebHost -c Release -o (Join-Path $OutDir '_wasm') | Out-Null

Write-Host "Copying Web shell..."
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Copy-Item -Recurse -Force (Join-Path $Web 'index.html'), (Join-Path $Web 'src'), (Join-Path $Web 'vendor'), (Join-Path $Web 'fixtures') $OutDir
Copy-Item -Recurse -Force (Join-Path $OutDir '_wasm\wwwroot\_framework') (Join-Path $OutDir 'wasm')

Write-Host "Copying LUO content..."
$destGame = Join-Path $OutDir 'Games\LUO'
New-Item -ItemType Directory -Force -Path $destGame | Out-Null
Copy-Item -Force (Join-Path $Games '*.luoproject') $destGame
Copy-Item -Recurse -Force (Join-Path $Games 'Levels') (Join-Path $destGame 'Levels')
if (Test-Path (Join-Path $Games 'Content')) {
  Copy-Item -Recurse -Force (Join-Path $Games 'Content') (Join-Path $destGame 'Content')
}
Copy-Item -Force (Join-Path $Web 'vendor\three.core.js') (Join-Path $OutDir 'vendor\three.core.js')

Write-Host "Done: $OutDir"
Write-Host "Preview: cd Web; npx --yes serve -l 3000 (or serve $OutDir)"