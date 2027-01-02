# Shmos mods for Risk of Rain 2: instructions for agents

The owner keeps this repo up to date with the Shmos mods they have installed in their own r2modman profile. This applies to every session that works on the repo's mods.

## Keep the GitHub repo up to date

Whenever a Shmos mod is built, changed, or installed for the owner:

1. Copy the mod's package files into `mods\<mod folder>\`: `Summoner.dll` (or the mod's DLL), `README.md`, `CHANGELOG.md`, `icon.png`, `manifest.json`.
2. Bump `version_number` in `manifest.json` and add a `CHANGELOG.md` entry for the new version. Never reuse a version that has already been pushed. Friends need the exact version to match.
3. Run `git status` and add only the `mods\` files for that mod.
4. Commit with a message that names the mod and version, and end it with the attribution line from the session.
5. Push to `origin master`, then confirm with `git ls-remote origin master` that the hash matches the local commit.

Don't commit saves, configs, logs, test output, or the contents of the owner's profile other than the mod's own files.

If the push fails, say so and leave the files in place. Don't force-push.
