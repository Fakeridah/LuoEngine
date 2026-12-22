[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$UnityExe,
      [Parameter(Mandatory=$true)][string]$OutputRoot)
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
Copy-Item (Join-Path $PSScriptRoot 'UnityLitProbe.cs.template') (Join-Path $editor 'UnityLitProbe.cs')
Copy-Item (Join-Path $PSScriptRoot 'ReadBaseColor.shader') (Join-Path $project 'Assets\ReadBaseColor.shader')
[IO.File]::WriteAllText((Join-Path $project 'ProjectSettings\ProjectVersion.txt'),"m_EditorVersion: 6000.6.8f1`n")
[IO.File]::WriteAllText((Join-Path $project 'Packages\manifest.json'),
    '{"dependencies":{"com.unity.render-pipelines.universal":"17.6.0"}}')
$env:LUO_LIT_PROBE_OUTPUT=Join-Path $out 'result.json'
function Invoke-UnityProbe([string]$method,[string]$log,[bool]$graphics) {
    $args=@('-batchmode','-quit','-projectPath',('"'+$project+'"'),'-executeMethod',$method,
        '-logFile',('"'+(Join-Path $out $log)+'"'))
    if ($graphics) { $args+=@('-force-d3d11') } else { $args+=@('-nographics') }
    $p=Start-Process -FilePath $exe -ArgumentList $args -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Unity exited with code $($p.ExitCode). See $log." }
}
Invoke-UnityProbe 'UnityLitProbe.Configure' 'configure.log' $false
Invoke-UnityProbe 'UnityLitProbe.Export' 'export.log' $true
if (-not (Test-Path -LiteralPath $env:LUO_LIT_PROBE_OUTPUT)) { throw 'Missing probe result.' }
Get-Content -LiteralPath $env:LUO_LIT_PROBE_OUTPUT
