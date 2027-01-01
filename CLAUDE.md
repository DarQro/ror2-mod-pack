# Risk of Rain 2 mod set: instructions for Claude

This folder holds the shared Risk of Rain 2 mod set and the Ashmane 1.2.0 mod. A friend may have opened it with Claude Code and asked you to set up Ashmane. Help them do that.

## What to do when asked to set up or install

1. Check that r2modman exists: `%APPDATA%\r2modmanPlus-local\RiskOfRain2\profiles` should be a folder. If not, tell them to install r2modman, select Risk of Rain 2, run the game once through it, and come back.
2. List the profiles in that folder and ask which one to add Ashmane to. Don't guess, even if only one profile exists. Friends have their own profiles, so the name may not be "Shmos".
3. If they haven't imported the mod set yet, tell them: in r2modman, go to Profiles > Import and pick `r2modman-exports\Shmos.r2z`. You can't do this import for them.
4. Run `setup.ps1` with PowerShell, or do the same steps yourself:
   - Copy `Ashmane-1.2.0\Ashmane.dll` to `<profile>\BepInEx\plugins\Shmos-Ashmane\`, creating the folder if needed.
   - Check the profile has BepInExPack, R2API_Core, and Risk_Of_Options in `BepInEx\plugins`. If any are missing, say so before installing.
5. Confirm the result by checking that `Shmos-Ashmane\Ashmane.dll` exists in the chosen profile.
6. Tell them to open r2modman, select that profile, and press "Start modded". Everyone in the lobby needs Ashmane 1.2.0.

## Rules

- Only change the profile they picked. Leave other profiles, their configs, and the files in this folder alone.
- Don't delete anything. If Ashmane is already installed, replace only `Ashmane.dll`, and only after they agree.
- Don't edit the mod zips, `r2modman-exports`, or `profiles` in this folder.
- Don't install or update other mods unless they ask.
- r2modman may be open. If a file is locked, ask them to close r2modman and try again.
