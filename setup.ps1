# Ashmane setup for Risk of Rain 2 / r2modman
# Adds the Ashmane mod to one of your r2modman profiles.
#
# Run it: right-click setup.ps1 > Run with PowerShell
# Or:     powershell -ExecutionPolicy Bypass -File setup.ps1
#
# Before running: install r2modman, select Risk of Rain 2, and import
# r2modman-exports\Shmos.r2z as a profile (Profiles > Import) so the dependencies are there.

$ErrorActionPreference = 'Stop'
$Host.UI.RawUI.WindowTitle = 'Ashmane setup'

# ---------- helpers ----------
function Write-Banner {
    Clear-Host
    Write-Host ''
    Write-Host '   ╔══════════════════════════════════════════════╗' -ForegroundColor DarkMagenta
    Write-Host '   ║           ASHMANE  ·  1.2.0  setup           ║' -ForegroundColor Magenta
    Write-Host '   ╚══════════════════════════════════════════════╝' -ForegroundColor DarkMagenta
    Write-Host ''
}
function Write-Step($text) { Write-Host "  $text" -ForegroundColor Cyan }
function Write-Ok($text)   { Write-Host "  ✔ $text" -ForegroundColor Green }
function Write-Warn($text) { Write-Host "  ! $text" -ForegroundColor Yellow }
function Write-Fail($text) { Write-Host "  ✖ $text" -ForegroundColor Red }
function Pause-Exit($code) {
    Write-Host ''
    Read-Host '  Press Enter to close' | Out-Null
    exit $code
}

function Get-PluginFolders($profileDir) {
    $plugins = Join-Path $profileDir 'BepInEx\plugins'
    if (Test-Path $plugins) { Get-ChildItem $plugins -Directory } else { @() }
}

function Get-InstalledAshmane($profileDir) {
    $dir = Get-PluginFolders $profileDir | Where-Object { $_.Name -like '*Ashmane*' } | Select-Object -First 1
    if ($dir) { return $dir.FullName }
    return $null
}

# ---------- setup ----------
$root = $PSScriptRoot
$ashmaneDir = Join-Path $root 'Ashmane-1.2.0'
$ashmaneDll = Join-Path $ashmaneDir 'Ashmane.dll'
$profilesDir = Join-Path $env:APPDATA 'r2modmanPlus-local\RiskOfRain2\profiles'
$requiredDeps = @(
    @{ Name = 'BepInExPack';      Pattern = '*BepInExPack*' },
    @{ Name = 'R2API';            Pattern = '*R2API_Core*' },
    @{ Name = 'Risk of Options';  Pattern = '*Risk_Of_Options*' }
)

Write-Banner

if (-not (Test-Path $ashmaneDll)) {
    Write-Fail "Can't find Ashmane.dll in $ashmaneDir."
    Write-Step 'Make sure you downloaded the whole folder, not just this script.'
    Pause-Exit 1
}

if (-not (Test-Path $profilesDir)) {
    Write-Fail 'r2modman does not appear to be set up on this computer yet.'
    Write-Step '1. Install r2modman from r2modman.com'
    Write-Step '2. Open it, select Risk of Rain 2, and run the game once through it'
    Write-Step '3. Run this script again'
    Pause-Exit 1
}

$profileNames = @(Get-ChildItem $profilesDir -Directory | Select-Object -ExpandProperty Name | Sort-Object)
if ($profileNames.Count -eq 0) {
    Write-Fail 'You have no r2modman profiles yet.'
    Write-Step 'In r2modman: Profiles > Import, then pick r2modman-exports\Shmos.r2z.'
    Pause-Exit 1
}

# ---------- pick a profile ----------
Write-Step 'Which profile should Ashmane go into?'
Write-Host ''
for ($i = 0; $i -lt $profileNames.Count; $i++) {
    $pDir = Join-Path $profilesDir $profileNames[$i]
    $mods = (Get-PluginFolders $pDir).Count
    $existing = Get-InstalledAshmane $pDir
    $status = if ($existing) { 'Ashmane already installed' } else { 'no Ashmane yet' }
    Write-Host ('    [{0}] {1}' -f ($i + 1), $profileNames[$i]) -NoNewline -ForegroundColor White
    Write-Host ('   {0} mod folders, {1}' -f $mods, $status) -ForegroundColor DarkGray
}
Write-Host ''

$choice = $null
while ($null -eq $choice) {
    $answer = (Read-Host "  Enter a number (1-$($profileNames.Count)) or the profile name").Trim()
    if ($answer -match '^\d+$' -and [int]$answer -ge 1 -and [int]$answer -le $profileNames.Count) {
        $choice = $profileNames[[int]$answer - 1]
    } elseif ($answer -ne '' -and ($profileNames -contains $answer)) {
        $choice = $answer
    } else {
        Write-Warn "'$answer' isn't one of the profiles above. Try again."
    }
}

$profileDir = Join-Path $profilesDir $choice
$target = Join-Path $profileDir 'BepInEx\plugins\Shmos-Ashmane'

if (-not (Test-Path (Join-Path $profileDir 'BepInEx'))) {
    Write-Fail "Profile '$choice' has no BepInEx folder, so it doesn't look like a modded profile."
    Write-Step 'Start it once in r2modman, or pick a different profile.'
    Pause-Exit 1
}

# ---------- check dependencies ----------
Write-Host ''
Write-Step "Checking dependencies in '$choice'..."
$missing = @()
foreach ($dep in $requiredDeps) {
    $found = Get-PluginFolders $profileDir | Where-Object { $_.Name -like $dep.Pattern } | Select-Object -First 1
    if ($found) { Write-Ok $dep.Name } else { Write-Warn "$($dep.Name) is missing"; $missing += $dep.Name }
}
if ($missing.Count -gt 0) {
    Write-Host ''
    Write-Warn 'Ashmane needs these to run. Import Shmos.r2z into this profile, or install them from r2modman first.'
    $go = (Read-Host '  Install Ashmane anyway? (y/N)').Trim()
    if ($go -notmatch '^(y|yes)$') { Write-Step 'Cancelled. Nothing was changed.'; Pause-Exit 0 }
}

# ---------- install ----------
$existing = Get-InstalledAshmane $profileDir
Write-Host ''
if ($existing) {
    Write-Warn "Ashmane is already in '$choice'. It will be replaced with version 1.2.0."
    $replace = (Read-Host '  Replace it? (Y/n)').Trim()
    if ($replace -match '^(n|no)$') { Write-Step 'Cancelled. Nothing was changed.'; Pause-Exit 0 }
}

New-Item -ItemType Directory -Path $target -Force | Out-Null
Copy-Item $ashmaneDll $target -Force

Write-Host ''
Write-Host '  ────────────────────────────────────────────' -ForegroundColor DarkMagenta
Write-Ok "Ashmane 1.2.0 installed into '$choice'"
Write-Host ''
Write-Step 'Next: open r2modman, select this profile, and press "Start modded".'
Write-Step 'Everyone in your lobby needs Ashmane 1.2.0.'
Pause-Exit 0
