[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Candidate, [Parameter(Mandatory=$true)][string]$ArchiveName)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$release = (Resolve-Path -LiteralPath (Join-Path $root 'Out\release')).Path
$candidatePath = (Resolve-Path -LiteralPath $Candidate).Path
if ($ArchiveName -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$' -or $ArchiveName -in @('.', '..', 'LuoEngine')) {
    throw 'ArchiveName must be a new directory name.'
}
$current = Join-Path $release 'LuoEngine'
$archive = Join-Path $release $ArchiveName
foreach ($path in @($candidatePath, $current, $archive)) {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $release) { throw "Path leaves release directory: $path" }
}
if ($candidatePath -eq $current -or $candidatePath -eq $archive -or (Test-Path -LiteralPath $archive)) { throw 'Release paths are occupied or identical.' }
foreach ($path in @($candidatePath, $current)) {
    $item = Get-Item -LiteralPath $path
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        -not (Test-Path -LiteralPath (Join-Path $path 'package-manifest.json') -PathType Leaf)) { throw "Invalid package: $path" }
}
$evidence = Join-Path $root ('Out\PromotionEvidence-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $evidence | Out-Null
$publish = Join-Path $root 'Publish.ps1'
function Verify-Release([string]$Path, [string]$Label) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $publish -VerifyOnly -OutputDirectory $Path *> (Join-Path $evidence ($Label + '.log'))
    if ($LASTEXITCODE -ne 0) { throw "Package verification failed: $Label" }
}
function Manifest-Hash([string]$Path) { (Get-FileHash -LiteralPath (Join-Path $Path 'package-manifest.json')).Hash }

$candidateHash = Manifest-Hash $candidatePath
$currentHash = Manifest-Hash $current
Verify-Release $candidatePath 'candidate'
Verify-Release $current 'current'
if ((Manifest-Hash $candidatePath) -ne $candidateHash -or (Manifest-Hash $current) -ne $currentHash -or
    (Test-Path -LiteralPath $archive)) { throw 'Release changed during verification.' }
Move-Item -LiteralPath $current -Destination $archive
try {
    Move-Item -LiteralPath $candidatePath -Destination $current
    Verify-Release $current 'promoted'
} catch {
    $failure = $_
    if ((Test-Path -LiteralPath $current) -and -not (Test-Path -LiteralPath $candidatePath) -and
        (Manifest-Hash $current) -eq $candidateHash) { Move-Item -LiteralPath $current -Destination $candidatePath }
    if (-not (Test-Path -LiteralPath $current) -and (Test-Path -LiteralPath $archive) -and
        (Manifest-Hash $archive) -eq $currentHash) { Move-Item -LiteralPath $archive -Destination $current }
    throw $failure
}
@{ current = $current; archive = $archive; currentManifestSha256 = $candidateHash;
   archivedManifestSha256 = $currentHash } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $evidence 'promotion.json') -Encoding utf8
Write-Host "Release promoted. Evidence: $evidence"
