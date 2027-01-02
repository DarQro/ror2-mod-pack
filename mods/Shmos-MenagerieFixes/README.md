# MenagerieFixes

Client-side fixes for Menagerie 0.1.0. It turns itself off on any other Menagerie version.

- **Tumbrel:** Utility uncurls reliably instead of curling straight back up, quick presses count, and Special opens the form menu while curled.
- **Clubtail, Tumbrel:** punches, Scale Burst and Colossus play at full strength, and Colossus no longer leaves the arms wound up.
- **Geodon, Skitterjack:** primary attacks use the whole body when standing still.
- **Thornwick, Brine, Voltaine:** primary attacks play the full throw.
- **Thornwick:** Flashover plays its launch.
- **Voltaine:** the arms come down after Amplify.
- **Rook:** Sample plays the full throw.
- **All melee forms:** swing effects are visible.

Needs a Menagerie.dll whose R2API dependency is `com.bepis.r2api`, not `com.bepis.r2api.core`.

Build: `dotnet build -c Release`. Set `GameDir` and `BepInExDir` if your paths differ.
