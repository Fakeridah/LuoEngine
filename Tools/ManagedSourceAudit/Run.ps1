[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Assembly,
    [Parameter(Mandatory=$true)][string]$Pdb,
    [Parameter(Mandatory=$true)][string]$SourceRoot,
    [Parameter(Mandatory=$true)][string]$SnapshotRoot,
    [Parameter(Mandatory=$true)][string]$Subtree,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$ProjectFile
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
New-Item -ItemType Directory -Path $out | Out-Null
$feed = Join-Path $out 'empty-feed'
New-Item -ItemType Directory -Path $feed | Out-Null
$bin = Join-Path $out 'bin'
& dotnet build (Join-Path $PSScriptRoot 'ManagedSourceAudit.csproj') -c Release "-p:RestoreSources=$feed" --artifacts-path (Join-Path $out 'artifacts') -o $bin *> (Join-Path $out 'build.log')
if ($LASTEXITCODE -ne 0) { throw 'Audit tool build failed.' }
$tool = Join-Path $bin 'ManagedSourceAudit.dll'
& dotnet $tool $Assembly $Pdb $SourceRoot $SnapshotRoot $Subtree (Join-Path $out 'source-report.json') *> (Join-Path $out 'source.log')
if ($LASTEXITCODE -ne 0) { throw 'Source document audit failed.' }
if ($ProjectFile) {
    & dotnet $tool resources $Assembly $ProjectFile (Join-Path $out 'resource-report.json') *> (Join-Path $out 'resources.log')
    if ($LASTEXITCODE -ne 0) { throw 'Embedded resource audit failed.' }
}
Write-Host "Static managed audit passed: $out"

