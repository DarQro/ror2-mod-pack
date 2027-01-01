# DpsMeter

Shows every player's DPS in a panel under your objectives, using the game's own HUD font, panel and survivor portraits.

- Press **F7** to cycle what it shows (your choice is remembered):
  1. **DPS**
  2. **Current fight:** damage since the fight began, with its length. Stays up as "Last fight" until the next one.
  3. **Stage damage**
  4. **Total damage** for the run
  5. **Total player damage:** only what players dealt themselves
  6. **Total minion damage:** only turrets, drones and other minions
- Press **F6** to hide or show the meter.
- Hold the scoreboard key (Tab) to see total damage this stage and each player's share.
- Outside those last two views, minion damage counts for its owner.
- Rows are sorted highest first. Dead players are dimmed.
- **Client-side.** Nobody else in the lobby needs it, and it works whether you host or join.

## How the numbers work

- DPS is averaged over the last 5 seconds of fighting.
- Damage is what the game's damage numbers show, so overkill on the last hit counts.
- A fight is shared by the team and ends after 8 seconds with nobody dealing damage.
- If you join partway through a run, totals start from when you joined.

## Settings

Run the game once, then open **Config editor** in r2modman and pick `com.shmos.dpsmeter`.

| Setting | Default |
| --- | --- |
| ToggleKey | F6 |
| CycleKey | F7 |
| View | Dps |
| WindowSeconds | 5 |
| FightGapSeconds | 8 |
| MaxRows | 8 |
| ShowInSingleplayer | true |
