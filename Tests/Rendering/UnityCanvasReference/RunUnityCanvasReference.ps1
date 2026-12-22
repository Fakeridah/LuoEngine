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
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'UnityCanvasReference.cs.template') -Destination (Join-Path $editor 'UnityCanvasReference.cs')
[IO.File]::WriteAllText((Join-Path $project 'ProjectSettings\ProjectVersion.txt'),"m_EditorVersion: 6000.6.8f1`n")
[IO.File]::WriteAllText((Join-Path $project 'Packages\manifest.json'),'{"dependencies":{"com.unity.ugui":"1.0.0","com.unity.modules.ui":"1.0.0","com.unity.modules.imageconversion":"1.0.0"}}')
$env:LUO_CANVAS_REFERENCE_OUTPUT=Join-Path $out 'result'
function Invoke-UnityReference([string]$method,[string]$log,[bool]$graphics) {
    $arguments=@('-batchmode','-quit','-projectPath',('"'+$project+'"'),
        '-executeMethod',$method,'-logFile',('"'+(Join-Path $out $log)+'"'))
    if ($graphics) { $arguments+=@('-force-d3d11') } else { $arguments+=@('-nographics') }
    $p=Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Unity exited with code $($p.ExitCode). See $log." }
}
Invoke-UnityReference 'UnityCanvasReference.Configure' 'configure.log' $false
Invoke-UnityReference 'UnityCanvasReference.Export' 'export.log' $true
foreach ($size in @('800x600','960x540','900x900')) {
    foreach ($layout in @('sample','dialogue')) {
        foreach ($ext in @('png','json')) {
            if (-not (Test-Path (Join-Path $out "result\$layout-$size.$ext"))) { throw "Missing $layout $size $ext." }
        }
    }
}
Write-Host "Unity canvas reference exported to $out"
