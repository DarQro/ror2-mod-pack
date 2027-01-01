# Shmos mod setup for Risk of Rain 2 / r2modman
# Installs the Shmos mods in this folder (mods\) into one of your r2modman profiles.
#
# Run it: right-click setup.ps1 > Run with PowerShell
# Or:     powershell -ExecutionPolicy Bypass -File setup.ps1
#
# Before running: install r2modman, select Risk of Rain 2, and import the profile code
# from PROFILE_CODE.txt (see SHARING-GUIDE.md). Those Thunderstore mods are the dependencies.

$ErrorActionPreference = 'Stop'
$Host.UI.RawUI.WindowTitle = 'Shmos mod setup'

# ---------- helpers ----------
function Write-Banner {
    Clear-Host
    Write-Host ''
    Write-Host '   ╔══════════════════════════════════════════════╗' -ForegroundColor DarkMagenta
    Write-Host '   ║            SHMOS MODS  ·  setup              ║' -ForegroundColor Magenta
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

function Get-ModVersion($modDir) {
    $manifest = Join-Path $modDir 'manifest.json'
    if (Test-Path $manifest) { return (Get-Content $manifest -Raw | ConvertFrom-Json).version_number }
    return '?'
}

# ---------- setup ----------
$root = $PSScriptRoot
$modsDir = Join-Path $root 'mods'
$profilesDir = Join-Path $env:APPDATA 'r2modmanPlus-local\RiskOfRain2\profiles'
$requiredDeps = @(
    @{ Name = 'BepInExPack';     Pattern = '*BepInExPack*' },
    @{ Name = 'R2API';           Pattern = '*R2API_Core*' },
    @{ Name = 'Risk of Options'; Pattern = '*Risk_Of_Options*' }
)

Write-Banner

$mods = @()
if (Test-Path $modsDir) {
    $mods = @(Get-ChildItem $modsDir -Directory | Sort-Object Name | ForEach-Object {
        [pscustomobject]@{ Name = $_.Name; Path = $_.FullName; Version = (Get-ModVersion $_.FullName) }
    })
}
if ($mods.Count -eq 0) {
    Write-Fail "No mods found in $modsDir."
    Write-Step 'Make sure you downloaded the whole folder, not just this script.'
    Pause-Exit 1
}

Write-Step 'These mods will be installed:'
foreach ($m in $mods) { Write-Host ('    • {0}  v{1}' -f $m.Name, $m.Version) -ForegroundColor White }
Write-Host ''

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
    Write-Step 'Import the profile code from PROFILE_CODE.txt first (see SHARING-GUIDE.md), then run this again.'
    Pause-Exit 1
}

# ---------- pick a profile ----------
Write-Step 'Which profile should the mods go into?'
Write-Host ''
for ($i = 0; $i -lt $profileNames.Count; $i++) {
    $pDir = Join-Path $profilesDir $profileNames[$i]
    $plugins = Get-PluginFolders $pDir
    $installed = @($mods | Where-Object { $plugins.Name -contains "$($_.Name)" }).Count
    Write-Host ('    [{0}] {1}' -f ($i + 1), $profileNames[$i]) -NoNewline -ForegroundColor White
    Write-Host ('   {0} mod folders, {1} of {2} Shmos mods already in' -f $plugins.Count, $installed, $mods.Count) -ForegroundColor DarkGray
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
$pluginsDir = Join-Path $profileDir 'BepInEx\plugins'

if (-not (Test-Path (Join-Path $profileDir 'BepInEx'))) {
    Write-Fail "Profile '$choice' has no BepInEx folder, so it doesn't look like a modded profile."
    Write-Step 'Start it once in r2modman, or pick a different profile.'
    Pause-Exit 1
}

# ---------- check dependencies ----------
Write-Host ''
Write-Step "Checking dependencies in '$choice'..."
$missing = @()
$plugins = Get-PluginFolders $profileDir
foreach ($dep in $requiredDeps) {
    if ($plugins | Where-Object { $_.Name -like $dep.Pattern }) { Write-Ok $dep.Name }
    else { Write-Warn "$($dep.Name) is missing"; $missing += $dep.Name }
}
if ($missing.Count -gt 0) {
    Write-Host ''
    Write-Warn 'The Shmos mods need these. Import the profile code from PROFILE_CODE.txt into this profile, or install them from r2modman first.'
    $go = (Read-Host '  Install the mods anyway? (y/N)').Trim()
    if ($go -notmatch '^(y|yes)$') { Write-Step 'Cancelled. Nothing was changed.'; Pause-Exit 0 }
}

# ---------- install ----------
$replacing = @($mods | Where-Object { Test-Path (Join-Path $pluginsDir $_.Name) })
Write-Host ''
if ($replacing.Count -gt 0) {
    Write-Warn "$($replacing.Count) of these are already in '$choice' and will be replaced with the versions here."
    $replace = (Read-Host '  Replace them? (Y/n)').Trim()
    if ($replace -match '^(n|no)$') { Write-Step 'Cancelled. Nothing was changed.'; Pause-Exit 0 }
}

foreach ($m in $mods) {
    $target = Join-Path $pluginsDir $m.Name
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    Copy-Item (Join-Path $m.Path '*') $target -Recurse -Force
    Write-Ok ('{0}  v{1}' -f $m.Name, $m.Version)
}

Write-Host ''
Write-Host '  ────────────────────────────────────────────' -ForegroundColor DarkMagenta
Write-Ok "Installed $($mods.Count) mods into '$choice'"
Write-Host ''
Write-Step 'Next: open r2modman, select this profile, and press "Start modded".'
Write-Step 'Everyone in your lobby needs the same mod versions.'
Pause-Exit 0
