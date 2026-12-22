param(
    [Parameter(Mandatory=$true)][string]$Project,
    [string]$Unity = 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Unity -PathType Leaf)) { throw 'Unity executable not found.' }
$prepare = Join-Path $PSScriptRoot 'PrepareCapture.py'
& python -B $prepare $Project
if ($LASTEXITCODE -ne 0) { throw 'Project preparation failed.' }
$projectPath = (Resolve-Path -LiteralPath $Project).Path
$log = Join-Path $projectPath 'editor.log'
$arguments = @('-batchmode', '-nographics', '-quit', '-projectPath', ('"' + $projectPath + '"'),
    '-executeMethod', 'TangentCapture.Run', '-logFile', ('"' + $log + '"'))
$process = Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $projectPath 'tangent-capture.json'))) {
    throw "Unity capture failed. Inspect $log"
}
Write-Output (Join-Path $projectPath 'tangent-capture.json')
