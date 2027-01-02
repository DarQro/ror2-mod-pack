using EntityStates;
using R2API;
using RoR2;
using RoR2.CharacterAI;
using RoR2.Skills;
using UnityEngine;

namespace Ashmane
{
    /// <summary>The playable Ashmane: body, lobby display, AI master and skills.</summary>
    internal static class Survivor
    {
        public static GameObject body, display, master;
        public static SkillDef cinderRot, frostRot;
        public static SurvivorDef def;
        const string RotKey = "ASHMANE_KEYWORD_ROT", FrostKey = "ASHMANE_KEYWORD_FROST", CatchKey = "ASHMANE_KEYWORD_CATCH", Agile = "KEYWORD_AGILE", Stun = "KEYWORD_STUNNING";

        public static void Init()
        {
            var g = body = Assets.Load<GameObject>("RoR2/Base/Merc/MercBody.prefab").InstantiateClone("AshmaneBody", true);
            var b = g.GetComponent<CharacterBody>();
            b.baseNameToken = "ASHMANE_NAME"; b.subtitleNameToken = "ASHMANE_SUBTITLE";
            b.portraitIcon = Assets.Texture("portrait_ashmane.png", false);
            b.bodyColor = new Color(1f, .5f, .2f);
            b.baseMaxHealth = 130f; b.levelMaxHealth = 39f; b.baseRegen = 1.5f; b.levelRegen = .3f; b.baseDamage = 12f; b.levelDamage = 2.4f; b.baseArmor = 10f; b.levelArmor = 0f;
            b.baseMoveSpeed = 7f; b.baseCrit = 1f; b.baseAttackSpeed = 1f; b.baseJumpCount = 1; b.baseJumpPower = 15f;
            Build.Machine(g, "Body", typeof(GenericCharacterMain));

            var model = g.GetComponentInChildren<CharacterModel>();
            model.baseLightInfos = new CharacterModel.LightInfo[0];
            if (model.itemDisplayRuleSet) { model.itemDisplayRuleSet = Object.Instantiate(model.itemDisplayRuleSet); model.itemDisplayRuleSet.name = "idrsAshmane"; }
            var look = Dress(model, null);
            var skins = Build.SkinPair(model, (look.knight, "knight_{0}"), (look.glaive, "glaive_{0}"), (look.beast.skin, "beast_{0}"));
            Boxes(model);
            Skills(g);
            ContentAddition.AddBody(g);

            display = Assets.Load<GameObject>("RoR2/Base/Merc/MercDisplay.prefab").InstantiateClone("AshmaneDisplay", false);
            foreach (var c in display.GetComponentsInChildren<CharacterSelectSurvivorPreviewDisplayController>(true)) Object.DestroyImmediate(c);
            var dm = display.GetComponentInChildren<CharacterModel>();
            dm.baseLightInfos = new CharacterModel.LightInfo[0];
            var dl = Dress(dm, ((SkinnedMeshRenderer)look.knight).bones);
            dl.companion = true;
            dl.beast.transform.localPosition = new Vector3(-1.5f, 0f, -.6f); dl.beast.transform.localRotation = Quaternion.Euler(0f, 12f, 0f);
            Build.Wear(dm.GetComponent<ModelSkinController>() ?? dm.gameObject.AddComponent<ModelSkinController>(), skins);

            master = Assets.Load<GameObject>("RoR2/Base/Merc/MercMonsterMaster.prefab").InstantiateClone("AshmaneMonsterMaster", true);
            master.GetComponent<CharacterMaster>().bodyPrefab = g;
            foreach (var d in master.GetComponents<AISkillDriver>()) { d.requiredSkill = null; d.forbiddenSkill = null; d.additionalForbiddenSkills = null; }
            ContentAddition.AddMaster(master);

            def = ScriptableObject.CreateInstance<SurvivorDef>();
            def.cachedName = "Ashmane";
            def.bodyPrefab = g; def.displayPrefab = display;
            def.displayNameToken = "ASHMANE_NAME"; def.descriptionToken = "ASHMANE_DESCRIPTION";
            def.outroFlavorToken = "ASHMANE_OUTRO"; def.mainEndingEscapeFailureFlavorToken = "ASHMANE_OUTRO_FAILURE";
            def.primaryColor = b.bodyColor; def.desiredSortPosition = 16.6f; def.hidden = false;
            ContentAddition.AddSurvivorDef(def);
        }

        /// <summary>Puts the knight, the glaive and the beast onto a Mercenary model.</summary>
        static AshmaneLook Dress(CharacterModel model, Transform[] order)
        {
            var knight = Build.Rebind(model, "MercMesh", "knight.lmsh", order);
            // A faint edge keeps the dark back of the armour apart from a dark stage.
            foreach (var n in new[] { "knight_cinder", "knight_boreal" }) Assets.Rim(Assets.Material(n), Vfx.tint[n.EndsWith("boreal") ? 1 : 0]);
            var glaive = Build.Prop(model, "SwordBase", "AshmaneGlaiveMesh", "glaive.lmsh", Quaternion.identity);
            var beast = BeastAnimator.Create(model.transform);
            model.baseRendererInfos = new[] { Build.Info(knight, Assets.Material("knight_cinder")), Build.Info(glaive, Assets.Material("glaive_cinder")), Build.Info(beast.skin, Assets.Material("beast_cinder")) };
            var look = model.gameObject.AddComponent<AshmaneLook>();
            look.knight = knight; look.glaive = glaive; look.beast = beast;
            return look;
        }

        static void Boxes(CharacterModel model)
        {
            void Box(string name, Vector3 at, Vector3 size)
            {
                var g = new GameObject("Hitbox, " + name); g.transform.SetParent(model.transform, false);
                g.transform.localPosition = at; g.transform.localScale = size;
                var group = model.gameObject.AddComponent<HitBoxGroup>();
                group.groupName = name; group.hitBoxes = new[] { g.AddComponent<HitBox>() };
            }
            Box("AshGlaive", new Vector3(0f, 1.2f, 2.3f), new Vector3(6.4f, 3.6f, 5.6f));
            Box("AshGlaiveHeavy", new Vector3(0f, 1.4f, 3f), new Vector3(6.4f, 4.6f, 7f));
            Box("AshRend", new Vector3(0f, 1.1f, 2.1f), new Vector3(4.8f, 3.6f, 5.2f));
            Box("AshBite", new Vector3(0f, 1.2f, 2.5f), new Vector3(4.2f, 3.8f, 5.8f));
            Box("AshDash", new Vector3(0f, 1.2f, .5f), new Vector3(4.5f, 4f, 5f));
        }

        static void Skills(GameObject g)
        {
            Build.ClearSkills(g);
            var loc = g.GetComponent<SkillLocator>();
            loc.passiveSkill.enabled = false;
            var f = g.AddComponent<FormController>();
            f.body = g.GetComponent<CharacterBody>();
            const InterruptPriority Any = InterruptPriority.Any, Skill = InterruptPriority.Skill, High = InterruptPriority.PrioritySkill;

            cinderRot = Build.Skill<SkillDef>("CinderRot", typeof(Idle), "Weapon", 0f, "CinderRot", keywords: RotKey);
            frostRot = Build.Skill<SkillDef>("FrostRot", typeof(Idle), "Weapon", 0f, "FrostRot", keywords: FrostKey);
            f.passive = Build.Slot(g, "AshmanePassive", "ASHMANE_SLOT_PASSIVE", cinderRot, frostRot);

            var combo = Build.Skill<GlaiveSkillDef>("CoiledGlaive", typeof(States.CoiledGlaive), "Weapon", 0f, "GlaiveCombo", Any, keywords: RotKey);
            combo.stepCount = 3; combo.stepGraceDuration = .35f;
            var pierce = Build.Skill<GlaiveSkillDef>("Soulpiercer", typeof(States.SoulAim), "Weapon", 8f, "Soulpiercer", Skill, sprintStop: true, keywords: new[] { CatchKey, RotKey });
            pierce.stockToConsume = 0; pierce.suppressSkillActivation = true;
            ContentAddition.AddEntityState(typeof(States.Soulpiercer), out _); ContentAddition.AddEntityState(typeof(States.PounceEnd), out _);
            var bloom = Build.Skill<GlaiveSkillDef>("Gravebloom", typeof(States.Gravebloom), "Weapon", 7f, "Gravebloom", Skill, keywords: RotKey);
            var roll = Build.Skill<SkillDef>("AshenRoll", typeof(States.AshenRoll), "Body", 5f, "AshenRoll", High, combat: false, sprintStop: false);
            roll.baseMaxStock = 2;
            var step = Build.Skill<SkillDef>("WraithStep", typeof(States.WraithStep), "Body", 6f, "WraithStep", High, sprintStop: false, keywords: RotKey);
            var toBeast = Build.Skill<SkillDef>("BeastShift", typeof(States.BeastShift), "Weapon", 0f, "BeastShift", High, sprintStop: false, keywords: RotKey);
            var toKnight = Build.Skill<SkillDef>("KnightShift", typeof(States.KnightShift), "Weapon", 0f, "KnightShift", High, sprintStop: false, keywords: RotKey);
            var rend = Build.Skill<SteppedSkillDef>("Rend", typeof(States.Rend), "Weapon", 0f, "Rend", Any, sprintStop: false, keywords: new[] { Agile, RotKey });
            rend.stepCount = 3; rend.stepGraceDuration = .35f;
            var devour = Build.Skill<SkillDef>("Devour", typeof(States.Devour), "Weapon", 6f, "Devour", Skill, sprintStop: false, keywords: new[] { Agile, RotKey });
            var howl = Build.Skill<SkillDef>("Howl", typeof(States.Howl), "Weapon", 10f, "Howl", Skill, sprintStop: false, keywords: new[] { Agile, RotKey });
            var pounce = Build.Skill<SkillDef>("Pounce", typeof(States.Pounce), "Body", 6f, "Pounce", High, sprintStop: false, keywords: new[] { Stun, RotKey });
            foreach (var d in new SkillDef[] { pierce, bloom, roll, step, toBeast, toKnight, devour, howl }) d.mustKeyPress = true;

            pounce.mustKeyPress = false;
            f.knight = new[]
            {
                Build.Slot(g, "Primary", null, combo), Build.Slot(g, "Secondary", null, pierce, bloom),
                Build.Slot(g, "Utility", null, roll, step), Build.Slot(g, "Special", null, toBeast)
            };
            f.beast = new[]
            {
                Build.Slot(g, "BeastPrimary", "ASHMANE_SLOT_BEAST_PRIMARY", rend), Build.Slot(g, "BeastSecondary", "ASHMANE_SLOT_BEAST_SECONDARY", devour, howl),
                Build.Slot(g, "BeastUtility", "ASHMANE_SLOT_BEAST_UTILITY", pounce), Build.Slot(g, "BeastSpecial", "ASHMANE_SLOT_BEAST_SPECIAL", toKnight)
            };
            loc.primary = f.knight[0]; loc.secondary = f.knight[1]; loc.utility = f.knight[2]; loc.special = f.knight[3];
        }
    }
}
