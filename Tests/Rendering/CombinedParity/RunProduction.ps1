[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$out = Join-Path $root 'Out'
$stage = $output + '-stage'
$visual = $output + '-visual'
$media = $output + '-media'
$menu = $output + '-menu'
$manifest = $stage + '.sources.json'
if ((Split-Path -Parent $output) -ne $out) { throw 'Output must be directly under repository Out.' }
foreach ($path in @($output, $stage, $visual, $media, $menu, $manifest)) {
    if (Test-Path -LiteralPath $path) { throw "Output already exists: $path" }
}
New-Item -ItemType Directory -Path $output | Out-Null
$hostShell = (Get-Process -Id $PID).Path
function Invoke-Checked {
    param([string]$Executable, [string[]]$Arguments, [string]$Label)
    $log = Join-Path $output ($Label + '.log')
    & $Executable @Arguments *> $log
    if ($LASTEXITCODE -ne 0) { throw "$Label failed. See $log" }
    Write-Host "$Label passed."
}
$prepare = Join-Path $PSScriptRoot 'PrepareProduction.py'
Invoke-Checked 'python' @('-B', $prepare, 'snapshot', $stage) 'snapshot'
Invoke-Checked $hostShell @('-NoProfile', '-File', (Join-Path $stage 'Build.ps1'), '-RunGpuTests', '-RequireGame', '-RequireRenderer') 'root-build'
Invoke-Checked $hostShell @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'RunVisual.ps1'), '-StageRoot', $stage, '-OutputRoot', $visual) 'visual'
Invoke-Checked $hostShell @('-NoProfile', '-File', (Join-Path $root 'Tests\Rendering\ProductionMenuProbe\RunProductionMenuProbe.ps1'), '-StageRoot', $stage, '-OutputRoot', $menu) 'menu'
Invoke-Checked $hostShell @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'RunMediaClock.ps1'), '-StageRoot', $stage, '-OutputRoot', $media) 'media'
Invoke-Checked 'python' @('-B', $prepare, 'verify', $stage, '--check-current') 'snapshot-verify'
Invoke-Checked 'python' @('-B', (Join-Path $PSScriptRoot 'AuditProduction.py'), 'check', '--root', $stage,
    '--report', (Join-Path $output 'proposal-comparison.json')) 'proposal-comparison'
Write-Host "Production snapshot checks passed. Logs: $output"
