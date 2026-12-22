[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$HostDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$hostDir = (Resolve-Path -LiteralPath $HostDirectory).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
foreach ($name in @('LuoPlayer.exe','Luo.Engine.dll','LuoNative.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $hostDir $name) -PathType Leaf)) { throw "Missing host file: $name" }
}
New-Item -ItemType Directory -Path $out | Out-Null
$feed = Join-Path $out 'empty-feed'
New-Item -ItemType Directory -Path $feed | Out-Null
$bin = Join-Path $out 'bin'
& dotnet build (Join-Path $PSScriptRoot 'Fixture.HostProbe.csproj') -c Release "-p:HostDirectory=$hostDir" "-p:RestoreSources=$feed" --artifacts-path (Join-Path $out 'artifacts') -o $bin *> (Join-Path $out 'build.log')
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed.' }
$project = Join-Path $out 'project'
New-Item -ItemType Directory -Path $project | Out-Null
foreach ($name in @('Fixture.HostProbe.dll','Fixture.HostProbe.deps.json')) {
    Copy-Item -LiteralPath (Join-Path $bin $name) -Destination $project
}
@{
    formatVersion=1; projectId='host-probe'; name='Host Probe'
    moduleType='Fixture.HostProbe, Fixture.HostProbe'; entryLevel='one'
    levels=@{one='one.json'}; tickRate=128
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $project 'probe.luoproject') -Encoding utf8
@{id='one'; objects=@()} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $project 'one.json') -Encoding utf8
$start = New-Object Diagnostics.ProcessStartInfo
$start.FileName = Join-Path $hostDir 'LuoPlayer.exe'
$start.WorkingDirectory = $project
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.Arguments = '--verify --project "' + (Join-Path $project 'probe.luoproject') + '"'
foreach ($name in @($start.EnvironmentVariables.Keys)) {
    if ($name -like 'LUO_*' -or $name -like 'DOTNET_ROOT*' -or
        $name -in @('DOTNET_ADDITIONAL_DEPS','DOTNET_SHARED_STORE','DOTNET_STARTUP_HOOKS')) {
        $start.EnvironmentVariables.Remove($name)
    }
}
$process = [Diagnostics.Process]::Start($start)
try {
    $stdout = $process.StandardOutput.ReadToEndAsync()
    $stderr = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(30000)) { $process.Kill(); throw 'Host probe timed out.' }
    $text = $stdout.GetAwaiter().GetResult()
    $errors = $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $out 'stdout.log'), $text)
    [IO.File]::WriteAllText((Join-Path $out 'stderr.log'), $errors)
    if ($process.ExitCode -ne 0) { throw "Host exited $($process.ExitCode)." }
    foreach ($marker in @('HOST_PROBE_INITIALIZED','HOST_PROBE_FOUR_FIXED_STEPS','HOST_PROBE_FOUR_UPDATES','HOST_PROBE_SHUTDOWN','Verified one')) {
        if (-not $text.Contains($marker)) { throw "Missing host marker: $marker" }
    }
} finally { $process.Dispose() }
[ordered]@{ status='passed'; time=(Get-Date).ToString('o'); host=$hostDir;
    hostSha256=(Get-FileHash -LiteralPath (Join-Path $hostDir 'LuoPlayer.exe') -Algorithm SHA256).Hash;
    nativeSha256=(Get-FileHash -LiteralPath (Join-Path $hostDir 'LuoNative.dll') -Algorithm SHA256).Hash;
    moduleSha256=(Get-FileHash -LiteralPath (Join-Path $project 'Fixture.HostProbe.dll') -Algorithm SHA256).Hash;
    stdoutSha256=(Get-FileHash -LiteralPath (Join-Path $out 'stdout.log') -Algorithm SHA256).Hash;
    scope='Synthetic module only. No LUO game module is loaded.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "Portable host contract passed: $out"

