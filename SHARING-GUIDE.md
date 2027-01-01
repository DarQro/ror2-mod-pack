# Shmos mods for Risk of Rain 2: how to set up

Everyone in the lobby needs the same mod versions. You'll need **r2modman** installed, with Risk of Rain 2 selected.

This repo has only the Shmos mods. The other mods come from Thunderstore through a profile code.

## Step 1: Install r2modman

Download it from r2modman.com (or the Thunderstore site) and run it. Select **Risk of Rain 2**, then start the game once through r2modman.

## Step 2: Import the profile code

1. Open `PROFILE_CODE.txt` in this folder and copy the code.
2. In r2modman, open the **Profiles** menu and choose **Import profile from code** (the exact label varies by version).
3. Paste the code. r2modman downloads the Thunderstore mods and makes a new profile.

## Step 3: Install the Shmos mods

Right-click **setup.ps1** and choose **Run with PowerShell**. It will:

- list the Shmos mods it will install
- ask which r2modman profile to put them in (use the one from Step 2, or any other profile you have)
- check the required dependencies
- copy the mods in

Or ask Claude: open this folder in Claude Code and say **"set up the Shmos mods for me."**

## Step 4: Play

Open r2modman, select the profile, and press **Start modded**. Don't start the game from Steam directly.

## When mods update

When a Shmos mod gets a new version, the owner updates this repo. Pull the latest version and run `setup.ps1` again. Everyone needs the same versions.
