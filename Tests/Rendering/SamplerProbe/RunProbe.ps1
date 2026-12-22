param(
    [Parameter(Mandatory=$true)][string]$Project,
    [string]$Unity = 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Unity -PathType Leaf)) { throw 'Unity executable not found.' }
& python (Join-Path $PSScriptRoot 'PrepareProbe.py') $Project
if ($LASTEXITCODE -ne 0) { throw 'Probe preparation failed.' }
$projectPath = (Resolve-Path -LiteralPath $Project).Path
$log = Join-Path $projectPath 'editor.log'
$arguments = @('-batchmode','-quit','-force-d3d11','-projectPath',('"' + $projectPath + '"'),
    '-executeMethod','SamplerProbe.Run','-logFile',('"' + $log + '"'))
$process = Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
$record = @{ exitCode=$process.ExitCode; graphics='D3D11'; isolated=$true } | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $projectPath 'run.json'), $record)
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $projectPath 'probe.json'))) {
    throw "Probe failed. Exit $($process.ExitCode). Inspect $log"
}
Write-Output (Join-Path $projectPath 'probe.json')
