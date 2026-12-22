[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$PackageDirectory,
    [Parameter(Mandatory=$true)][string]$ManifestSha256,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$EngineRoot = (Join-Path $PSScriptRoot '..\..')
)
$ErrorActionPreference = 'Stop'
$engine = (Resolve-Path -LiteralPath $EngineRoot).Path
$package = (Resolve-Path -LiteralPath $PackageDirectory).Path
$root = [IO.Path]::GetFullPath($OutputDirectory)
$copy = Join-Path $root '中文 空格\LuoEngine'
$validator = Join-Path $root 'validator'
if ($ManifestSha256 -notmatch '^[a-fA-F0-9]{64}$' -or (Test-Path -LiteralPath $root)) { throw 'Invalid relocation inputs.' }
$manifest = Join-Path $package 'package-manifest.json'
if ((Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash -ne $ManifestSha256) { throw 'Package manifest mismatch.' }
New-Item -ItemType Directory -Path (Split-Path -Parent $copy) -Force | Out-Null
New-Item -ItemType Directory -Path $validator | Out-Null
Copy-Item -LiteralPath $package -Destination $copy -Recurse
Copy-Item -LiteralPath (Join-Path $engine 'Publish.ps1') -Destination (Join-Path $validator 'Publish.ps1')
& (Join-Path $validator 'Publish.ps1') -VerifyFilesOnly -OutputDirectory $copy *> (Join-Path $root 'file-verify.log')
& python -B (Join-Path $engine 'Tools\AuditNativeDependencies.py') --package $copy --output (Join-Path $root 'native-audit.json')
if ($LASTEXITCODE -ne 0) { throw 'Relocated native dependency audit failed.' }
& (Join-Path $engine 'Tests\HostPortableContract\Run.ps1') -HostDirectory $copy -OutputDirectory (Join-Path $root 'host-contract') *> (Join-Path $root 'host-contract.log')
$contract = Get-Content -LiteralPath (Join-Path $root 'host-contract\result.json') -Raw | ConvertFrom-Json
if ($contract.status -ne 'passed' -or (Get-FileHash -LiteralPath (Join-Path $copy 'package-manifest.json') -Algorithm SHA256).Hash -ne $ManifestSha256) {
    throw 'Relocated host contract or manifest failed.'
}
[ordered]@{status='relocated-static-and-host-pass'; time=(Get-Date).ToString('o'); packageManifestSha256=$ManifestSha256;
    relocatedPath=$copy; hostContract=$contract; limits='Only file integrity, static dependencies and a synthetic module were tested. LUO game was not launched.'} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8
Write-Host "Relocated host contract passed: $root"

