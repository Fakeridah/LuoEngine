<#
.SYNOPSIS
  LuoEngine acceptance gates (MASTER_PLAN.md section 14):
  audit closure / minimal preview package whitelist / C-drive artifact check.
  Any failing check exits 1; all pass exits 0. Default: -All.
#>
param(
    [switch]$All,
    [switch]$Audit,
    [switch]$Package,
    [switch]$Temp,
    [string]$Root = "D:\Unity\LuoEngine",
    [string]$PreviewRoot = "D:\Unity\LuoEngine\LuoEngine-LUO-Preview-20261224-win-x64"
)

$ErrorActionPreference = "Stop"
if (-not ($All -or $Audit -or $Package -or $Temp)) { $All = $true }
if ($All) { $Audit = $true; $Package = $true; $Temp = $true }
$script:fail = $false

function Fail($msg) { $script:fail = $true; Write-Output ("[FAIL] " + $msg) }
function Pass($msg) { Write-Output ("[ OK ] " + $msg) }

# 1. Audit closure (section 1..7 rows must be [x] with evidence)
if ($Audit) {
    $auditPath = Join-Path $Root "Workstreams\PORTAL_PARITY_AUDIT.md"
    if (-not (Test-Path -LiteralPath $auditPath)) {
        Fail ("Missing audit file: " + $auditPath)
    } else {
        $lines = Get-Content -LiteralPath $auditPath -Encoding UTF8
        $section = ""
        $closed = 0
        $open = 0
        $openNames = @()
        foreach ($line in $lines) {
            if ($line -match '^##\s+(\d+)\.') { $section = $Matches[1]; continue }
            if ($section -eq "") { continue }
            if ([int]$section -lt 1 -or [int]$section -gt 7) { continue }
            if ($line -notmatch '^\|\s*(.+?)\s*\|') { continue }
            $first = $Matches[1]
            $headerCell = [string][char]0x9879 + [string][char]0x76EE
            if ($first -match '^-+$' -or $first -eq $headerCell) { continue }
            if ($first -match '^\[x\]') {
                $closed++
            } elseif ($first -match '^\[ \]') {
                $open++
                $openNames += ($first -replace '^\[ \]\s*', '')
            } else {
                $open++
                $openNames += ("[unmarked] " + $first)
            }
        }
        Write-Output ("[AUDIT] closed=$closed open=$open")
        if ($open -gt 0) {
            Fail ("Audit still has $open open rows: " + ($openNames -join '; '))
        } else {
            Pass "Audit sections 1-7 fully closed"
        }
    }
}

# 2. Minimal preview package whitelist (MASTER_PLAN.md 14.4)
if ($Package) {
    if (-not (Test-Path -LiteralPath $PreviewRoot)) {
        Fail ("Preview root not found: " + $PreviewRoot)
    } else {
        $files = @(Get-ChildItem -LiteralPath $PreviewRoot -Recurse -File)
        $allowedRoot = @('LuoPlayer.exe', 'LuoNative.dll', 'LUO.Game.dll', 'LUO.Game.deps.json', 'README.txt', 'package-manifest.json')
        $violations = @()
        $size = 0
        foreach ($f in $files) {
            $size += $f.Length
            $rel = $f.FullName.Substring($PreviewRoot.Length).TrimStart('\', '/')
            $parts = $rel -split '[\\/]'
            $top = $parts[0]
            if ($parts.Count -eq 1) {
                if ($allowedRoot -notcontains $top) { $violations += $rel }
                continue
            }
            if ($top -eq 'Shaders') {
                if ($f.Extension -ne '.hlsl') { $violations += $rel }
                continue
            }
            if ($top -eq 'ThirdPartyNotices') {
                if ($f.Extension -ne '.txt') { $violations += $rel }
                continue
            }
            if ($top -eq 'Games') {
                if ($rel -match '[\\/](bin|obj|Diagnostics)[\\/]' -or $rel -match 'Test1\.luoproject') { $violations += $rel }
                continue
            }
            $violations += $rel
        }
        $mb = [math]::Round($size / 1MB, 1)
        Write-Output ("[PACKAGE] files=$($files.Count) sizeMB=$mb")
        if ($violations.Count -gt 0) {
            Fail ("Minimal package violations ($($violations.Count)): " + (($violations | Select-Object -First 30) -join '; '))
        } else {
            Pass "Minimal package whitelist passed"
        }
    }
}

# 3. C-drive artifact guard (read-only report, never deletes)
if ($Temp) {
    Write-Output ("[TEMP] TEMP=" + $env:TEMP + " TMP=" + $env:TMP)
    if ($env:TEMP -notmatch '^[Dd]:\\' -or $env:TMP -notmatch '^[Dd]:\\') {
        Fail "TEMP/TMP not on D drive; set TEMP=TMP=D:\Unity\LuoEngine\Out\tmp before launching"
    } else {
        Pass "TEMP/TMP on D drive"
    }
    $cTemp = "C:\Users\Administrator\AppData\Local\Temp"
    $legacy = @(Get-ChildItem -LiteralPath $cTemp -Filter "luo_*" -File -ErrorAction SilentlyContinue)
    Write-Output ("[TEMP] legacy C-drive luo_* files=$($legacy.Count) (read-only, not deleted)")
    if ($legacy.Count -gt 0) {
        Fail "C drive still has $($legacy.Count) legacy luo_* artifacts; migrate/clean after user confirmation"
    }
}

if ($fail) { exit 1 }
Pass "All gates passed"
exit 0
