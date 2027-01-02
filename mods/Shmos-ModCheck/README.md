# ModCheck

Tells you why you were disconnected or could not join, and which mods to fix.

## When you can't join
- If your mods differ from the host's, a message lists what to install, what needs another version and what to turn off.
- **Copy list** copies all of it, so you can paste it to a friend.
- If the host's game never answers, or the connection drops, you get a message instead of landing back on the menu.

## When you host
- Chat says who could not join and what they need to change.

## Who needs it
Nobody has to have it, and players with and without it can play together.
- The joining player needs it to see these messages.
- The host needs it to see who was turned away.
- With it on both sides, the lists use the names and versions shown in r2modman. They also cover mods the game itself does not check when a connection drops.

## Good to know
- ModCheck shares your mod list with your Steam lobby. Turn off `ShareModList` in the config to stop that.
- It fixes a problem where the game's own disconnect message came up empty while certain other mods, such as RunKeeper, were installed.
