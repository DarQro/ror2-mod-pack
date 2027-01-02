using R2API;

namespace Ashmane
{
    internal static class Text
    {
        static void T(string token, string text) => LanguageAPI.Add("ASHMANE_" + token, text);
        static void Skill(string id, string name, string desc) { T("SKILL_" + id + "_NAME", name); T("SKILL_" + id + "_DESC", desc); }
        static void Item(string id, string name, string pickup, string desc, string lore, string kind = "ITEM_")
        {
            T(kind + id + "_NAME", name); T(kind + id + "_PICKUP", pickup); T(kind + id + "_DESC", desc); T(kind + id + "_LORE", lore);
        }
        static string D(string s) => "<style=cIsDamage>" + s + "</style>";
        static string U(string s) => "<style=cIsUtility>" + s + "</style>";
        static string H(string s) => "<style=cIsHealing>" + s + "</style>";
        static string S(string s) => "<style=cStack>(+" + s + " per stack)</style>";
        static string X(string s) => "<style=cIsHealth>" + s + "</style>";
        static string Key(string name, string text) => "<style=cKeywordName>" + name + "</style><style=cSub>" + text + "</style>";

        public static void Init()
        {
            T("NAME", "Ashmane");
            T("SUBTITLE", "Last Hunter of the Kindled Court");
            T("DESCRIPTION", "The Ashmane is a fast melee hunter with two bodies: a knight with a coiled glaive and the great cat bound beneath the armor.<color=#CCD3E0>\n\n"
                + "< ! > Cinder Rot can kill. Stack it as the knight, then shift and Devour the stacks for a burst of damage and healing.\n\n"
                + "< ! > Alternate attacks between forms, consume Rot or catch perfectly to fill Fury. Shift at full Fury for 10s of Primal Awakening and echo attacks.\n\n"
                + "< ! > Hold Soulpiercer to aim, then press primary to throw. Catch with either button in the bright zone, even after releasing aim. Three perfect catches heat up the glaive for 20% bonus throw damage. Two perfect catches split the next throw, three add a vortex and five call down blade rain.\n\n"
                + "< ! > The beast is faster, jumps one extra time and never stops sprinting to bite. Landing Pounce on a crowd brings it back sooner.\n\n"
                + "< ! > The knight is sturdier, and Ashen Roll passes through almost anything if you time it.\n</color>");
            T("OUTRO", "..and so they left, and somewhere behind them the last fire went on burning.");
            T("OUTRO_FAILURE", "..and so they vanished, one more ember gone cold.");
            T("LORE", "They tell it wrong, in the lower halls. They say the court bound a beast to a knight.\n\nThere was only ever the one of us.\n\nWhen the fire was failing, the lords asked for a hunter who could follow it down to the root. I said yes. They laid the mask on me and lit the coals, and I learned how much of a person is kindling.\n\nWhat stood up afterwards had my voice, on the days it wanted one.\n\nI have been down to the root. It is not a fire. It is a mouth. I took its rot into my blade and its hunger into my chest, and I walked back up through all those empty halls, on two legs, and then on four.\n\nThere is another sky now, and a moon with a crack in it. I can smell something burning there.\n\nGood.");
            T("SLOT_PASSIVE", "Affliction"); T("SLOT_BEAST_PRIMARY", "Beast Primary"); T("SLOT_BEAST_SECONDARY", "Beast Secondary"); T("SLOT_BEAST_UTILITY", "Beast Utility"); T("SLOT_BEAST_SPECIAL", "Beast Special");
            T("SKIN_CINDER", "Cinder"); T("SKIN_BOREAL", "Boreal");
            T("KEYWORD_ROT", Key("Rot", "A stack of your chosen affliction.\n" + D("Cinder Rot") + ": " + D("120% damage") + " over 4s. Stacks without limit and " + X("can kill") + ".\n" + U("Frostbite") + ": slows by " + U("8%") + ". At 6 stacks it shatters."));
            T("KEYWORD_FROST", Key("Frostbite", "Each stack slows by " + U("8%") + " for 6s. At " + U("6 stacks") + " it shatters for " + D("360% damage") + " in 6m and " + U("freezes") + " the target."));
            T("KEYWORD_CATCH", Key("Catch", "Press either attack button in the " + D("bright window") + " as the glaive returns to reset Soulpiercer. Each of the first two perfect catches adds 120% base damage to the next throw and narrows the zone. The third heats the glaive for " + D("20% more throw damage") + " and the zone stays the same size. Keep catching perfectly and throwing within 5s to stay heated. Shift back to knight on the return to catch. Two catches split the throw, three add a vortex and five add blade rain. A " + U("near miss") + " refunds half the cooldown."));

            Skill("CINDERROT", "Cinder Rot", "Your heavy blows inflict " + D("Cinder Rot") + ", burning for " + D("120% damage") + " over 4s. It stacks without limit and " + X("can kill") + ".");
            Skill("FROSTROT", "Boreal Rot", "Your heavy blows inflict " + U("Frostbite") + " instead, slowing by " + U("8%") + " per stack. At " + U("6 stacks") + " it shatters for " + D("360% damage") + " and " + U("freezes") + ".");
            Skill("COILEDGLAIVE", "Coiled Glaive", "Sweep twice for " + D("200% damage") + ", then cleave for " + D("360% damage") + " and inflict " + D("2 Rot") + ".");
            Skill("SOULPIERCER", "Soulpiercer", U("Hold") + " to aim, then press " + U("primary") + " to hurl your glaive through enemies for " + D("600% damage") + " and inflict " + D("3 Rot") + ". " + U("Catch") + " with either attack button to throw again.");
            Skill("GRAVEBLOOM", "Gravebloom", "Drive your glaive into the ground for " + D("350% damage") + " in 10m and inflict " + D("4 Rot") + ".");
            Skill("ASHENROLL", "Ashen Roll", U("Dive") + " forward. You " + U("cannot be hit") + " while rolling. " + U("Jump") + " out of it to leap with its speed. Holds 2 charges.");
            Skill("WRAITHSTEP", "Wraith Step", U("Pass through") + " enemies for " + D("200% damage") + " and inflict " + D("2 Rot") + ". You " + U("cannot be hit") + " during the step.");
            Skill("BEASTSHIFT", "Loose the Beast", "Shift during a cut to spin for 240%. At full Fury, awaken for 10s. Freely become the " + U("beast") + ". If the shift burst is ready, deal " + D("300% damage") + " and inflict " + D("2 Rot") + ". Both forms share a 5s burst cooldown. The beast moves " + U("20% faster") + " and has " + U("an extra jump") + ".");
            Skill("KNIGHTSHIFT", "Don the Ash", "Shift during Pounce to dive, or on the return to catch. At full Fury, awaken for 10s. Freely become the " + U("knight") + ". If the shift burst is ready, deal " + D("250% damage") + ", inflict " + D("1 Rot") + " and gain " + H("8% barrier") + ". Both forms share a 5s burst cooldown. The knight has " + U("15 more armor") + ".");
            Skill("REND", "Rend", U("Agile") + ". Claw twice for " + D("135% damage") + ", then bite for " + D("230% damage") + " and inflict " + D("2 Rot") + ".");
            Skill("DEVOUR", "Devour", U("Agile") + ". Bite for " + D("350% damage") + " and swallow all " + D("Rot") + " on the target for " + D("+100% damage per stack") + ". A bite that lands heals " + H("8% of your maximum health") + ". Execute non-bosses at 15% health or lower. Kills spread 2 Rot within 8m and cut all cooldowns by " + U("2s") + ".");
            Skill("HOWL", "Howl", U("Agile") + ". Deal " + D("200% damage") + " and inflict " + D("2 Rot") + " on enemies within 20m. Gain " + D("30% attack speed") + " and " + U("15% movement speed") + " for 6s.");
            Skill("POUNCE", "Pounce", U("Stunning") + ". Leap and crash down for " + D("320% damage") + ", inflicting " + D("2 Rot") + ". " + U("Springs off") + " enemies it strikes in the air. Each enemy hit cuts the cooldown by " + U("1s") + ", up to 3s. Kills reset Pounce. Hold to chain. Shift midair to slam for 560%.");

            Item("CHARCOALRESIN", "Charcoal Resin", "Chance on hit to inflict a rot that can kill.",
                D("10%") + " " + S("10%") + " chance on hit to inflict " + D("2 Cinder Rot") + " for " + D("240%") + " base damage over 4s.",
                "Smeared on the blade before a hunt. The old hunters kept it in a jar and the jar in a well, and never drank from that well again.");
            Item("PROWLERSANKLET", "Prowler's Anklet", "Deal more damage in the air.",
                "While airborne and for a moment after landing, gain " + D("15%") + " " + S("15%") + " damage and " + U("10%") + " movement speed.",
                "The bell has no clapper. Whoever wore it last did not want you to know they had jumped.");
            Item("HEARTOFTHEPYRE", "Heart of the Pyre", "Enemies with a damage over time erupt on death.",
                "Killing an enemy afflicted by any " + D("damage over time") + " makes it erupt in " + D("12m") + " for " + D("400%") + " " + S("300%") + " base damage and inflict " + D("3") + " " + S("2") + " Cinder Rot.",
                "It still beats. Not often. The keepers count the years by it.");
            Item("CINDERLORDFANG", "Cinderlord Fang", "Your damage over time burns hotter.",
                "All " + D("damage over time") + " you inflict deals " + D("50%") + " " + S("50%") + " more damage.",
                "Broken off in the shield of someone who thought a dead lord was a safe one.");
            Item("HOLLOWSIGIL", "Hollow Sigil", "Deal more damage the closer you are to death... " + X("BUT you can no longer be healed fully."),
                "Deal up to " + D("+80%") + " " + S("80%") + " damage the lower your health is. " + X("Healing cannot raise you above 60%") + " <style=cStack>(-15% per stack)</style> " + X("of your maximum health") + ".",
                "It will not come off. After a while you stop wanting it to.");
            Item("ABYSSALTAR", "Abyssal Tar", "Chance on hit to rupture damage over time. " + "<style=cIsVoid>Corrupts all Charcoal Resins</style>.",
                D("10%") + " chance on hit to rupture the target, instantly dealing " + D("all the damage") + " its damage over time has left, up to " + D("300%") + " " + S("200%") + " base damage, and " + U("halving") + " the time left. <style=cIsVoid>Corrupts all Charcoal Resins</style>.",
                "It does not burn. It remembers burning.");
            Item("STALKERSSHACKLE", "Stalker's Shackle", "Deal more damage from behind. " + "<style=cIsVoid>Corrupts all Prowler's Anklets</style>.",
                "Hits from " + D("behind") + " deal " + D("25%") + " " + S("25%") + " more damage. <style=cIsVoid>Corrupts all Prowler's Anklets</style>.",
                "The chain runs on into the floor, and the floor is not where it ends.");
            Item("ABYSSHEART", "Abyss Heart", "Damage over time spreads to nearby enemies on death. " + "<style=cIsVoid>Corrupts all Hearts of the Pyre</style>.",
                "Killing an enemy afflicted by any " + D("damage over time") + " " + U("pulls in") + " enemies within 20m and passes the remaining effects to the nearest " + D("2") + " " + S("1") + ". <style=cIsVoid>Corrupts all Hearts of the Pyre</style>.",
                "There is a second pulse under the first. It is a little ahead.");
            Item("DEVOUREDFANG", "Devoured Fang", "Your damage over time heals you. " + "<style=cIsVoid>Corrupts all Cinderlord Fangs</style>.",
                "Your " + D("damage over time") + " deals " + D("20%") + " " + S("20%") + " more damage and heals you for " + H("0.3%") + " " + S("0.3%") + " of your maximum health each time it ticks, up to " + H("4%") + " " + S("3%") + " per second. <style=cIsVoid>Corrupts all Cinderlord Fangs</style>.",
                "Something bit the fang back.");
            Item("EMBERSTEW", "Ember Stew", "Attack faster, move faster, live longer.",
                "Gain " + D("10%") + " " + S("10%") + " attack speed, " + U("10%") + " " + S("10%") + " movement speed and " + H("10%") + " " + S("10%") + " maximum health.",
                "Serves one hunter or two cats. Do not let it stop bubbling. Do not ask why it bubbles.");
            Item("ASHENCOVENANT", "Ashen Covenant", "Using your Special empowers you for a moment.",
                "Using your " + U("Special") + " grants " + D("25%") + " " + S("20%") + " damage and " + U("20%") + " movement speed for " + U("5s") + ". Recharges every " + U("10s") + ".",
                "Sworn in ash, on the far side of a door that opens once. Everyone who signed it signed alone.");
            Item("KINDLINGURN", "Kindling Urn", "Heal, cleanse yourself and reset your skills.",
                H("Heal for 30%") + " of your maximum health, " + U("cleanse") + " all debuffs and " + U("reset all skill cooldowns") + ".",
                "Sit a while. The dark will still be there when you get up.", "EQUIP_");
            Item("DARKBRAND", "Dark Brand", "Burn half your health to set your attacks alight... " + X("BUT it burns you first."),
                X("Lose 50% of your current health and shield") + ". For " + U("8s") + ", your hits inflict " + D("1 Cinder Rot") + " for " + D("120%") + " base damage over 4s.",
                "Hold it to the skin until you stop smelling it.", "EQUIP_");
        }
    }
}
