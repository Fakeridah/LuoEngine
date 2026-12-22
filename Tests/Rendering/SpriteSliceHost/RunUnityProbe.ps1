[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$UnityExe,
    [Parameter(Mandatory=$true)][string]$OutputRoot
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
if ((Split-Path -Parent $out) -ne (Join-Path $root 'Out') -or (Test-Path -LiteralPath $out)) {
    throw 'Output must be a new directory directly under Out.'
}
$exe=(Resolve-Path -LiteralPath $UnityExe).Path
$project=Join-Path $out 'project'
$editor=Join-Path $project 'Assets\Editor'
New-Item -ItemType Directory -Path $editor,(Join-Path $project 'ProjectSettings'),(Join-Path $project 'Packages') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UnityBackgroundProbe.cs.template') -Destination (Join-Path $editor 'UnityBackgroundProbe.cs')
[IO.File]::WriteAllText((Join-Path $project 'ProjectSettings\ProjectVersion.txt'),
    "m_EditorVersion: 6000.6.8f1`n")
[IO.File]::WriteAllText((Join-Path $project 'Packages\manifest.json'),'{"dependencies":{}}')
$env:LUO_SPRITE_PROBE_OUTPUT=Join-Path $out 'result'
$arguments=@('-batchmode','-nographics','-quit','-projectPath',('"'+$project+'"'),
    '-executeMethod','UnityBackgroundProbe.Export','-logFile',('"'+(Join-Path $out 'editor.log')+'"'))
$p=Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Unity exited with code $($p.ExitCode)." }
$image=Join-Path $out 'result\original-sprite.png'
$expected=(Get-Content (Join-Path $PSScriptRoot 'UnityBackground.json') -Raw | ConvertFrom-Json).imageSha256
if (-not (Test-Path -LiteralPath $image) -or (Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash -ne $expected) {
    throw 'The exported image does not match the recorded Unity version.'
}
Write-Host "Unity background verified in $out"
