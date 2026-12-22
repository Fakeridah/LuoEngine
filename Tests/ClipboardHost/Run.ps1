[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$token = [Guid]::NewGuid().ToString('N')
$output = Join-Path $root ("Out\ClipboardBatch-" + $token)
$stage = $output + '-stage'
New-Item -ItemType Directory -Path $output | Out-Null
$prepare = Join-Path $root 'Tests\Rendering\CombinedParity\PrepareProduction.py'
$commands = [System.Collections.Generic.List[object]]::new()
$started = [DateTimeOffset]::Now
$status = 'failed'
$manifestHash = $null

function Invoke-ClipboardCheck([string]$Name, [string]$Command, [string[]]$Arguments) {
    $log = Join-Path $output ($Name + '.log')
    $begin = [DateTimeOffset]::Now
    $ErrorActionPreference = 'Continue'
    & $Command @Arguments *> $log
    $code = $LASTEXITCODE
    if ($null -eq $code) { $code = 1 }
    $commands.Add([ordered]@{ name = $Name; command = $Command; arguments = $Arguments; exitCode = $code;
        started = $begin.ToString('O'); finished = [DateTimeOffset]::Now.ToString('O'); log = $log })
    Write-Host "$Name exit $code"
    return $code
}

try {
    if ((Invoke-ClipboardCheck 'snapshot' 'python' @('-B', $prepare, 'snapshot', $stage)) -ne 0) { throw 'Snapshot failed.' }
    $manifestHash = (Get-FileHash -LiteralPath ($stage + '.sources.json') -Algorithm SHA256).Hash
    if ((Invoke-ClipboardCheck 'snapshot-verify' 'python' @('-B', $prepare, 'verify', $stage)) -ne 0) { throw 'Snapshot verification failed.' }
    $bin = Join-Path $output 'bin'
    $project = Join-Path $stage 'Tests\ClipboardHost\Luo.ClipboardHost.csproj'
    if ((Invoke-ClipboardCheck 'build' 'dotnet' @('build', $project, '-c', 'Release', '--nologo',
        '--artifacts-path', (Join-Path $output 'artifacts'), '-o', $bin)) -ne 0) { throw 'Build failed.' }
    if ((Invoke-ClipboardCheck 'test' (Join-Path $bin 'Luo.ClipboardHost.exe') @((Join-Path $stage 'Games\LUO\LUO.luoproject'))) -ne 0) {
        throw 'Clipboard test failed.'
    }
    if ((Invoke-ClipboardCheck 'snapshot-final' 'python' @('-B', $prepare, 'verify', $stage)) -ne 0) { throw 'Snapshot changed.' }
    $current = Invoke-ClipboardCheck 'current-sources' 'python' @('-B', $prepare, 'verify', $stage, '--check-current')
    $status = if ($current -eq 0) { 'snapshot-and-current' } else { 'snapshot-only' }
} finally {
    [ordered]@{
        task = 'I-CLIP-20261220-01'; started = $started.ToString('O'); finished = [DateTimeOffset]::Now.ToString('O');
        status = $status; stage = $stage; sourceManifestSha256 = $manifestHash;
        rollbackSnapshot = 'Out/PublishSource-9b6e5462803e4241a046a223c6cba06f-stage';
        changedFiles = @('Apps/Player/DesktopClipboard.cs', 'Apps/Player/PlayerForm.cs',
            'Tests/WindowHost/Luo.SceneTitleProbe.csproj', 'Tests/WindowInputProbe/Luo.WindowInputProbe.csproj',
            'Tests/ClipboardHost/', 'Tests/Rendering/CombinedParity/Prepare.py', 'Tools/RunReleaseAudit.ps1',
            'Workstreams/00-Integration.md', 'Workstreams/COORDINATION.md');
        commands = $commands; limitations = @('Synthetic key events and private window station',
            'Physical keyboard and mouse focus remains unverified', 'Named window station creation requires Windows permissions');
        nextOwner = 'Integration for frozen release audit; game and rendering owners for their pending changes'
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'batch.json') -Encoding utf8
    Write-Host "Evidence $output"
}
