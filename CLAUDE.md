# Shmos mods for Risk of Rain 2: instructions for Claude

This folder holds the Shmos mods (in `mods\`) and their setup script. A friend may have opened it with Claude Code and asked you to set them up. Help them do that.

The rest of the mod set comes from Thunderstore through a profile code in `PROFILE_CODE.txt`. This folder doesn't contain those mods.

## What to do when asked to set up or install

1. Check that r2modman exists: `%APPDATA%\r2modmanPlus-local\RiskOfRain2\profiles` should be a folder. If not, tell them to install r2modman, select Risk of Rain 2, run the game once through it, and come back.
2. Check that they've imported the profile code from `PROFILE_CODE.txt` (in r2modman: Profiles > Import profile from code). If not, tell them to do that first. You can't import it for them.
3. List the profiles in the profiles folder and ask which one to use. Don't guess, even if only one profile exists. Friends have their own profiles, so the name may not be "Shmos".
4. Run `setup.ps1` with PowerShell, or do the same steps yourself: copy each folder in `mods\` into `<profile>\BepInEx\plugins\`, creating folders as needed.
5. Check the profile has BepInExPack, R2API_Core, and Risk_Of_Options in `BepInEx\plugins`. If any are missing, say so before installing.
6. Confirm the result by checking that each `mods\` folder now exists in the chosen profile's `BepInEx\plugins`.
7. Tell them to open r2modman, select that profile, and press "Start modded". Everyone in the lobby needs the same mod versions.

## Rules

- Only change the profile they picked. Leave other profiles, their configs, and the files in this folder alone.
- Don't delete anything. If a Shmos mod is already installed, replace only its folder, and only after they agree.
- Don't edit `mods\`, `source\`, `PROFILE_CODE.txt`, or `setup.ps1`.
- Don't install or update other mods unless they ask.
- r2modman may be open. If a file is locked, ask them to close r2modman and try again.

## For the owner's sessions

If the owner asks for a mod change, build, or install, also follow `AGENTS.md`: update `mods\` with the new version, commit, and push to `origin master`. A friend's session doesn't do this; it only sets up the mods as described above.
