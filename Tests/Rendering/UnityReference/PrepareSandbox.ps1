[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$UnitySource,
    [Parameter(Mandatory=$true)][string]$SandboxPath
)
$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($UnitySource).TrimEnd('\')
$target = [IO.Path]::GetFullPath($SandboxPath).TrimEnd('\')
if (!(Test-Path -LiteralPath (Join-Path $source 'ProjectSettings\ProjectVersion.txt'))) {
    throw 'UnitySource must be an existing Unity project.'
}
if ($target.Equals($source, [StringComparison]::OrdinalIgnoreCase) -or
    $target.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The sandbox must be outside the original project.'
}
if (Test-Path -LiteralPath $target) { throw 'The sandbox path must not already exist.' }
$tools = @('LuoReferenceCapture.cs', 'LuoEnvironmentCapture.cs', 'LuoTestSceneAudit.cs', 'LuoPrimitiveCapture.cs', 'LuoPlaneCapture.cs', 'LuoTest1TextCapture.cs', 'LuoTest1EnvironmentCapture.cs', 'LuoTest1LightingCapture.cs', 'LuoLightingCapture.cs', 'LuoTextCapture.cs', 'LuoSpriteCapture.cs', 'LuoArtworkCapture.cs', 'LuoBleedCapture.cs', 'LuoMarkCapture.cs', 'LuoMidlineCapture.cs', 'LuoHomeMenuCapture.cs', 'LuoMenuMeasureCapture.cs', 'LuoHudMeasureCapture.cs')
foreach ($name in $tools) { if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot ('Editor\' + $name)))) { throw "Capture script is missing: $name" } }
$folders = @('Assets', 'Packages', 'ProjectSettings', 'ExternalPackages', 'Library\PackageCache')
foreach ($folder in $folders) {
    if (!(Test-Path -LiteralPath (Join-Path $source $folder))) {
        throw "Required source directory is missing: $folder"
    }
}
New-Item -ItemType Directory -Path $target | Out-Null
foreach ($folder in $folders) {
    $from = Join-Path $source $folder
    $to = Join-Path $target $folder
    New-Item -ItemType Directory -Path $to -Force | Out-Null
    & robocopy.exe $from $to /E /XJ /R:1 /W:1 /COPY:DAT /DCOPY:DAT /NFL /NDL /NJH /NJS
    if ($LASTEXITCODE -ge 8) { throw "Copy failed for $folder, code $LASTEXITCODE." }
}
$toolFolder = Join-Path $target 'Assets\LuoReferenceTool\Editor'
if (Test-Path -LiteralPath (Split-Path -Parent $toolFolder)) {
    throw 'The capture tool directory already exists in the source copy.'
}
New-Item -ItemType Directory -Path $toolFolder | Out-Null
foreach ($name in $tools) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('Editor\' + $name)) -Destination (Join-Path $toolFolder $name) }
[IO.File]::WriteAllText((Join-Path $target '.luo-reference-sandbox'), 'LUO_REFERENCE_SANDBOX_V1')
Write-Output "Prepared isolated copy at $target"
exit 0