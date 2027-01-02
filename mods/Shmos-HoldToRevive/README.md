# HoldToRevive

When a teammate dies, a red ring and beam mark their body. Stand inside the ring and hold **Interact** (E by default, or whatever you have it bound to, including on controller) for **6 seconds** to bring them back.

- **You have 45 seconds to start.** The marker counts down. A revive started in time can finish after the countdown ends. If it is broken off after that, or nobody starts, they stay dead until the next stage.
- **No XP or loot while down.** XP is shared by the team, so a revived player stays behind by whatever the team earned while they were out, for the rest of the run. The others are not affected. Dead players earn no money.
- Letting go, dying, or leaving the ring starts the timer over.
- Revived players come back at full health with 3 seconds of invulnerability.
- Dio's Best Friend and other self-revives go off first. The marker only appears once someone is really out.
- If everyone is dead, the run still ends.
- While you are reviving, Interact won't open chests or start the teleporter.

**Everyone in the lobby needs the mod, on the same version.**

## Install

1. In r2modman, open the Risk of Rain 2 profile you play on.
2. Go to **Settings > Profile > Import local mod**.
3. Pick `Shmos-HoldToRevive-1.1.0.zip` and import it.
4. Launch with **Start modded**.

It needs `BepInExPack` and `R2API_Core`, which most mod packs already include.

## Settings

Run the game once, then open **Config editor** in r2modman and pick `com.shmos.holdtorevive`. The host's values apply to everyone.

| Setting | Default |
| --- | --- |
| HoldSeconds | 6 |
| Radius | 4 metres |
| ReviveWindowSeconds | 45 |
