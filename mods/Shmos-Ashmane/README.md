# Ashmane

A fast melee survivor with two bodies: an ember knight with a coiled glaive, and the great cat bound beneath the armor. Dark fantasy look, inspired by feral druids, frost death knights, Acrid and Railgunner.

Everyone in a multiplayer lobby needs Ashmane 1.5.0 and R2API Networking 1.0.4.

## Primal Awakening

The ten diamonds beneath your crosshair track Fury. Perfect catches earn 25. Consuming Rot earns 20 per afflicted target. Go from a knight attack to a beast attack or back within three seconds for 25. At 100, shift to awaken. The diamonds count down the ten seconds of echo attacks. Fury builds again after Awakening ends.

Try throwing Soulpiercer, shifting to beast and pouncing after it. Shift back as the catch marker hits the bright zone to catch automatically and dive with the glaive. A near miss still refunds half the cooldown.

## How it plays

- **Rot can kill.** Your heavy blows stack Cinder Rot, 120% damage over 4 seconds each, without limit. Unlike poison it does not stop at 1 health.
- **Change shape often.** Shift freely between forms. The damaging burst and the knight's shift barrier share a 5-second cooldown.
- **Aim your glaive.** Hold the secondary button to draw the glaive back and zoom in, press primary to throw, or let go to lower it at no cost.
- **Catch your glaive.** On the return, press either attack button when the marker is in the bright zone. Every perfect catch resets Soulpiercer. The third zone stays the same size. Your third perfect catch adds 20% throw damage for as long as you keep the chain going.
- **Keep your speed.** Jump out of Ashen Roll to carry its speed. Pounce springs off the enemy it hits and gives your jumps back; aim down in the air to dive.
- **Devour the rot.** As the beast, bite a rotting enemy to swallow all its stacks as instant damage and heal.

## Loadout

| Slot | Knight | Beast |
| --- | --- | --- |
| Passive | **Cinder Rot** (burns and kills) or **Boreal Rot** (slows, then shatters and freezes at 6 stacks) | same |
| Primary | **Coiled Glaive** | **Rend** |
| Secondary | **Soulpiercer** (aim, throw, catch) or **Gravebloom** (ground slam) | **Devour** (eat the rot) or **Howl** (spread it) |
| Utility | **Ashen Roll** (dodge roll, 2 charges) or **Wraith Step** (dash through enemies) | **Pounce** |
| Special | **Loose the Beast** | **Don the Ash** |

Skins: **Cinder** and **Boreal**, for both bodies.

## Items

| Tier | Item |
| --- | --- |
| Common | Charcoal Resin |
| Uncommon | Prowler's Anklet |
| Legendary | Heart of the Pyre |
| Boss | Cinderlord Fang (10% chance from teleporter bosses) |
| Lunar | Hollow Sigil, Dark Brand (equipment) |
| Equipment | Kindling Urn |
| Void | Abyssal Tar, Stalker's Shackle, Abyss Heart, Devoured Fang |
| Food | Ember Stew (Charcoal Resin + Bison Steak, or Prowler's Anklet + Bustling Fungus) |
| Hallowed | Ashen Covenant |

Void items need Survivors of the Void, the Food item needs Alloyed Collective and the Hallowed item needs Hallowed Concepts, each switched on for the run.

## Settings

`BepInEx/config/com.shmos.ashmane.cfg` controls the catch window, Cinderlord Fang drop chance and Primal volume. Set Primal volume to 0 to mute the extra audio.

## Changes

**1.5.0**
- Primal Awakening lasts 10 seconds. A spectral cat mirrors the beast, three glaives orbit the knight, and attacks echo for 140% damage.
- Perfect catches empower the next throw. Two add side blades, three add a vortex, and five call down five falling blades.
- Shift during a melee cut for a 240% spinning claw attack. Shift during Pounce for a 560% diving slam. Soulpiercer stays in flight across form changes.
- Devour executes non-boss enemies at 15% health or lower. Devour kills spread two Rot stacks within 8 meters and draw the soul back through spectral jaws.
- Direct Pounce kills refill the skill. Hold utility to chain toward visible enemies near your aim.
- Leveling up adds glowing seals, horns, a fiery or icy mane, and light trails. Added local catch, growl, rumble, charge and roar effects.
- Requires R2API Networking 1.0.4 and matching Ashmane versions in multiplayer.

**1.4.0**
- Cinder and Boreal magic now follows both forms from idle through sprinting, jumps, long falls and landings.
- Coiled Glaive cuts leave luminous crescents. Rend tears three trails through the air, and bite attacks pull a seal inward.
- Soulpiercer draws a spinning seal while aiming, a crescent around the flying blade and a collapsing ring on perfect catches.
- Gravebloom, Howl, Pounce and form changes raise a crown of shards. Ashen Roll and Wraith Step pass through glowing gates.
- Damage, cooldowns and animation timings are unchanged.

**1.3.0**
- Soulpiercer accepts left-click catches after you release aim. Perfect catches can reset it indefinitely, with three timing zones and a 20% damage bonus after the third perfect catch.
- Form swaps are free. The damage and barrier effects share a 5-second cooldown, and shifts no longer lift you into the air.
- Howl, Pounce, Gravebloom and charged shifts have expanding shockwaves. Both forms have stronger attack poses and more visible weapon and claw trails.
- Coiled Glaive deals 200%, 200%, and 360% damage. Rend deals 135%, 135%, and 230% damage. Howl deals 200% immediate damage in addition to applying Rot.

**1.2.0**
- The glaive comes home on the catch bar's clock: it is in the open hand exactly when the bar says so, and a missed one sweeps past and comes round again.
- Three distinct two-handed cuts that stay readable at high attack speed, with trails that follow the real blade and claws.
- Pounce has its own ending for a landing, for a kick off an enemy and for a jump out of it.
- The cat gallops in longer bounds at high speed instead of flickering, sidesteps and backs up properly, and banks into turns.
- New poses for extra jumps and long falls in both forms. Jumps are no longer hidden by other moves.
- New shapeshift, Howl, Gravebloom and Wraith Step animations with smaller effects around the body.
- Prowler's Anklet, Stalker's Shackle and the two hearts stay visible on the cat.
- No damage, cooldown or timing changes.

**1.1.0**
- Soulpiercer is aimed: hold secondary, throw with primary, let go to lower it.
- Bite and claw effects no longer grow huge.
- Ashen Roll and Pounce rebuilt: more speed, steering, and a clean follow-up.
- Animation pass over both bodies.
## Included compatibility package

The original [Vharok 0.11.0 r2modman package](compatibility/Vharok-0.11.0.zip) is preserved here. The Shmos profile also includes it as a managed mod.
