# Risk of Rain 2 mod set: how to get it (for friends)

Everyone in the lobby needs the same mod versions. You'll need **r2modman** installed and Risk of Rain 2 selected in it.

## What you're getting

- `r2modman-exports\Shmos.r2z`: the full mod profile (mods, settings). Loads as a new r2modman profile.
- `Ashmane-1.2.0\Ashmane-1.2.0.zip`: the Ashmane survivor mod. It isn't on Thunderstore, so it doesn't come through the profile code and has to be installed separately.

## Step 1: Import the profile

1. Open r2modman and select **Risk of Rain 2**.
2. Open the **Profiles** menu and choose **Import** (in some versions: **Import profile** or **Import from file**).
3. Pick `Shmos.r2z`. r2modman creates a new profile with the whole mod list and config.

## Step 2: Install Ashmane 1.2.0

1. In the imported profile, choose **Install local mod** (or **Import local mod**) and pick `Ashmane-1.2.0.zip`.
2. If your r2modman version doesn't have that option, install it by hand: unzip `Ashmane-1.2.0.zip`, then copy `Ashmane.dll` into:
   `%AppData%\r2modmanPlus-local\RiskOfRain2\profiles\<your profile name>\BepInEx\plugins\Shmos-Ashmane\`
   (create the `Shmos-Ashmane` folder if it doesn't exist).

## Step 3: Check and play

- Ashmane should show as version **1.2.0** in the profile's mod list. Every player must be on 1.2.0.
- Start the game from r2modman with that profile selected (the **Start modded** button), not from Steam directly.

## When Ashmane updates

The owner sends a new zip. Replace `Ashmane.dll` in the `Shmos-Ashmane` folder, or reinstall the new zip as a local mod. Everyone needs the same version.

## Quick option: run setup.ps1

If you have the whole folder, you can skip steps 2 and 3. Import the profile (Step 1), then right-click `setup.ps1` and choose **Run with PowerShell**. It lists your r2modman profiles, asks which one to add Ashmane to, checks the required mods, and installs it.

## Easiest option: ask Claude

Open the folder in Claude Code (or Claude Desktop with this folder selected), then type: **"set up Ashmane for me."** Claude reads the instructions in `CLAUDE.md`, asks which profile to use, and installs the mod. You still need to import `Shmos.r2z` in r2modman first.
