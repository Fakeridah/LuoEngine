[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [string]$PublishScript = (Join-Path $PSScriptRoot '..\..\Publish.ps1')
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $PublishScript).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must be new.' }
New-Item -ItemType Directory -Path $out | Out-Null
$fixtureRoot = Join-Path $out 'fixture-root'
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null
$script = Join-Path $fixtureRoot 'Publish.ps1'
Copy-Item -LiteralPath $source -Destination $script
$required = @('LuoPlayer.exe','coreclr.dll','hostfxr.dll','System.Private.CoreLib.dll',
    'LuoNative.dll','LUO.Game.dll','Shaders/Lit.hlsl','Games/LUO/LUO.luoproject')
$results = @()
foreach ($case in @('valid','tamper','extra','missing','traversal','duplicate','version','exclusive')) {
    $package = Join-Path $out ('package-' + $case)
    New-Item -ItemType Directory -Path $package | Out-Null
    $entries = @()
    foreach ($relative in $required) {
        $path = Join-Path $package $relative
        New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($path)) -Force | Out-Null
        [IO.File]::WriteAllText($path, 'Synthetic fixture. Never execute.')
        $entries += [ordered]@{ path = $relative; bytes = (Get-Item -LiteralPath $path).Length;
            sha256 = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash }
    }
    $manifest = [ordered]@{ formatVersion = 1; runtime = 'win-x64-self-contained'; files = $entries }
    switch ($case) {
        'tamper' { [IO.File]::WriteAllText((Join-Path $package 'LuoNative.dll'), 'Changed') }
        'extra' { [IO.File]::WriteAllText((Join-Path $package 'unexpected.txt'), 'Extra') }
        'missing' { $manifest.files += [ordered]@{ path='missing.txt'; bytes=0; sha256=('0' * 64) } }
        'traversal' { $manifest.files += [ordered]@{ path='../outside.txt'; bytes=0; sha256=('0' * 64) } }
        'duplicate' { $manifest.files += $entries[0] }
        'version' { $manifest.formatVersion = 999 }
    }
    $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $package 'package-manifest.json') -Encoding utf8
    $log = Join-Path $out ($case + '.log')
    $passed = $false
    try {
        if ($case -eq 'exclusive') { & $script -VerifyFilesOnly -VerifyOnly -OutputDirectory $package *> $log }
        else { & $script -VerifyFilesOnly -OutputDirectory $package *> $log }
        $passed = $true
    } catch {
        Add-Content -LiteralPath $log -Value $_.Exception.Message
    }
    $expected = $case -eq 'valid'
    $results += [ordered]@{ case=$case; accepted=$passed; expected=$expected; matched=($passed -eq $expected) }
    if ($passed -ne $expected) { throw "Unexpected verification result for $case. See $log" }
}
[ordered]@{ status='passed'; cases=$results; sourceSha256=(Get-FileHash -Algorithm SHA256 -LiteralPath $source).Hash;
    scope='Synthetic package file integrity only. No package executable was launched.' } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "File integrity contract passed $($results.Count) cases. Evidence: $out"

