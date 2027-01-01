using System.Collections.Generic;
using System.Linq;
using R2API;
using RoR2;
using RoR2.ExpansionManagement;
using UnityEngine;

namespace Ashmane
{
    /// <summary>Definitions of the mod's 11 items and 2 equipment, one for every tier.</summary>
    internal static class Items
    {
        public static ItemDef resin, anklet, pyre, fang, sigil, tar, shackle, abyss, devoured, stew, covenant;
        public static EquipmentDef urn, brand;

        static ExpansionDef Expansion(string address) => Assets.Load<ExpansionDef>(address);

        public static void Init()
        {
            const string C = "RoR2/Base/Common/", V = "RoR2/DLC1/Common/";
            var dlc1 = Expansion("RoR2/DLC1/Common/DLC1.asset");
            resin = Item("CharcoalResin", C + "Tier1Def.asset", null, ItemTag.Damage, ItemTag.CanBeTemporary, ItemTag.AllowedForUseAsCraftingIngredient);
            anklet = Item("ProwlersAnklet", C + "Tier2Def.asset", null, ItemTag.Damage, ItemTag.Utility, ItemTag.AIBlacklist, ItemTag.CanBeTemporary, ItemTag.AllowedForUseAsCraftingIngredient);
            pyre = Item("HeartOfThePyre", C + "Tier3Def.asset", null, ItemTag.Damage, ItemTag.OnKillEffect, ItemTag.CanBeTemporary);
            fang = Item("CinderlordFang", C + "BossTierDef.asset", null, ItemTag.Damage, ItemTag.CanBeTemporary);
            sigil = Item("HollowSigil", C + "LunarTierDef.asset", null, ItemTag.Damage, ItemTag.Cleansable, ItemTag.AIBlacklist);
            tar = Item("AbyssalTar", V + "VoidTier1Def.asset", dlc1, ItemTag.Damage, ItemTag.CanBeTemporary);
            shackle = Item("StalkersShackle", V + "VoidTier2Def.asset", dlc1, ItemTag.Damage, ItemTag.AIBlacklist, ItemTag.CanBeTemporary);
            abyss = Item("AbyssHeart", V + "VoidTier3Def.asset", dlc1, ItemTag.Damage, ItemTag.OnKillEffect, ItemTag.CanBeTemporary);
            devoured = Item("DevouredFang", V + "VoidBossDef.asset", dlc1, ItemTag.Damage, ItemTag.Healing);
            stew = Item("EmberStew", "RoR2/DLC3/FoodTier.asset", Expansion("RoR2/DLC3/DLC3.asset"), ItemTag.Damage, ItemTag.Healing, ItemTag.Utility, ItemTag.FoodRelated);
            covenant = Item("AshenCovenant", "RoR2/DLC4/CursedTierDef.asset", Expansion("RoR2/DLC4/DLC4.asset"), ItemTag.Damage, ItemTag.Utility);

            urn = Equipment("KindlingUrn", 60f, false);
            brand = Equipment("DarkBrand", 45f, true);

            Corrupts((resin, tar), (anklet, shackle), (pyre, abyss), (fang, devoured));
            Recipes();
            Displays();
        }

        static string Token(string id) => "ASHMANE_" + (id == "KindlingUrn" || id == "DarkBrand" ? "EQUIP_" : "ITEM_") + id.ToUpperInvariant();

        static readonly Dictionary<string, ItemDisplayRuleDict> rules = new Dictionary<string, ItemDisplayRuleDict>();

        static ItemDef Item(string id, string tier, ExpansionDef expansion, params ItemTag[] tags)
        {
            var d = ScriptableObject.CreateInstance<ItemDef>();
            d.name = "Ashmane" + id;
            string t = Token(id);
            d.nameToken = t + "_NAME"; d.pickupToken = t + "_PICKUP"; d.descriptionToken = t + "_DESC"; d.loreToken = t + "_LORE";
            d.pickupIconSprite = Assets.Sprite("icon_" + id + ".png");
            d.pickupModelPrefab = Pickup(id);
            d.tags = tags; d.canRemove = true; d.hidden = false;
            d.requiredExpansion = expansion;
            d._itemTierDef = Assets.Load<ItemTierDef>(tier);
            ItemAPI.Add(new CustomItem(d, rules[id] = new ItemDisplayRuleDict()));
            return d;
        }

        static EquipmentDef Equipment(string id, float cooldown, bool lunar)
        {
            var d = ScriptableObject.CreateInstance<EquipmentDef>();
            d.name = "Ashmane" + id;
            string t = Token(id);
            d.nameToken = t + "_NAME"; d.pickupToken = t + "_PICKUP"; d.descriptionToken = t + "_DESC"; d.loreToken = t + "_LORE";
            d.pickupIconSprite = Assets.Sprite("icon_" + id + ".png");
            d.pickupModelPrefab = Pickup(id);
            d.cooldown = cooldown; d.canDrop = true; d.isLunar = lunar; d.enigmaCompatible = !lunar; d.canBeRandomlyTriggered = !lunar;
            d.colorIndex = lunar ? ColorCatalog.ColorIndex.LunarItem : ColorCatalog.ColorIndex.Equipment;
            ItemAPI.Add(new CustomEquipment(d, rules[id] = new ItemDisplayRuleDict()));
            return d;
        }

        /// <summary>The model shown on the ground and in the logbook.</summary>
        static GameObject Pickup(string id)
        {
            var g = Build.Empty("Pickup" + id);
            var model = new GameObject("Model");
            model.transform.SetParent(g.transform, false);
            model.transform.localScale = Vector3.one * 1.9f;
            model.AddComponent<MeshFilter>().sharedMesh = Assets.Mesh("item_" + id + ".lmsh");
            model.AddComponent<MeshRenderer>().sharedMaterial = Assets.Material("item_" + id, 1.4f, .5f, .25f);
            var focus = new GameObject("FocusPoint").transform; focus.SetParent(g.transform, false);
            var cam = new GameObject("CameraPosition").transform; cam.SetParent(g.transform, false); cam.localPosition = new Vector3(0f, .35f, 2f);
            var p = g.AddComponent<ModelPanelParameters>();
            p.focusPointTransform = focus; p.cameraPositionTransform = cam; p.minDistance = 1.2f; p.maxDistance = 5f;
            return g;
        }

        static void Corrupts(params (ItemDef from, ItemDef to)[] pairs)
        {
            var p = ScriptableObject.CreateInstance<ItemRelationshipProvider>();
            p.name = "AshmaneContagiousItemProvider";
            p.relationshipType = Assets.Load<ItemRelationshipType>("RoR2/DLC1/Common/ContagiousItem.asset");
            p.relationships = pairs.Select(x => new ItemDef.Pair { itemDef1 = x.from, itemDef2 = x.to }).ToArray();
            ContentAddition.AddItemRelationshipProvider(p);
        }

        static void Recipes()
        {
            var steak = Assets.Load<ItemDef>("RoR2/Base/FlatHealth/FlatHealth.asset");
            var fungus = Assets.Load<ItemDef>("RoR2/Base/Mushroom/Mushroom.asset");
            Recipe R(params ItemDef[] items) => new Recipe { amountToDrop = 1, ingredients = items.Select(i => new RecipeIngredient { pickup = i }).ToArray() };
            var c = ScriptableObject.CreateInstance<CraftableDef>();
            c.name = "cdAshmaneEmberStew";
            c.pickup = stew;
            c.recipes = new[] { R(resin, steak), R(anklet, fungus) };
            ContentAddition.AddCraftableDef(c);
        }

        /// <summary>The items that stay in sight on the cat, and where.</summary>
        internal static bool OnBeast(ItemIndex item, out (string bone, Vector3 pos, Vector3 turn, float size) at)
        {
            at = default;
            if (item == ItemIndex.None) return false;
            if (item == anklet.itemIndex) at = ("hock_hr", new Vector3(0f, -.17f, .05f), new Vector3(-18f, 0f, 0f), .34f);
            else if (item == shackle.itemIndex) at = ("hock_hl", new Vector3(0f, -.17f, .05f), new Vector3(-18f, 0f, 0f), .34f);
            else if (item == pyre.itemIndex || item == abyss.itemIndex) at = ("chest", new Vector3(0f, -.34f, .52f), new Vector3(20f, 0f, 0f), .26f);
            return at.bone != null;
        }

        /// <summary>Where each item is worn on the knight: bone, offset, rotation, size.</summary>
        static void Displays()
        {
            void Wear(string id, string bone, Vector3 pos, Vector3 rot, float size)
            {
                var g = Build.Empty("Display" + id);
                var model = new GameObject("Model"); model.transform.SetParent(g.transform, false);
                model.AddComponent<MeshFilter>().sharedMesh = Assets.Mesh("item_" + id + ".lmsh");
                var r = model.AddComponent<MeshRenderer>(); r.sharedMaterial = Assets.Material("item_" + id, 1.4f, .5f, .25f);
                g.AddComponent<ItemDisplay>().rendererInfos = new[] { new CharacterModel.RendererInfo { renderer = r, defaultMaterial = r.sharedMaterial, defaultShadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On } };
                rules[id].Add("AshmaneBody", new ItemDisplayRule { ruleType = ItemDisplayRuleType.ParentedPrefab, followerPrefab = g, childName = bone, localPos = pos, localAngles = rot, localScale = Vector3.one * size });
            }
            // PLACEMENTS
            Wear("CharcoalResin", "Pelvis", new Vector3(0.2392f, 0.1698f, 0.0103f), new Vector3(0.00f, 90.00f, -168.13f), 0.27f);
            Wear("AbyssalTar", "Pelvis", new Vector3(0.2392f, 0.1698f, 0.0103f), new Vector3(0.00f, 90.00f, -168.13f), 0.27f);
            Wear("ProwlersAnklet", "CalfR", new Vector3(-0.0372f, 0.2710f, -0.0072f), new Vector3(12.43f, 179.83f, 176.90f), 0.3f);
            Wear("StalkersShackle", "CalfL", new Vector3(0.0372f, 0.2710f, -0.0072f), new Vector3(12.43f, -179.83f, -176.90f), 0.3f);
            Wear("HeartOfThePyre", "Chest", new Vector3(-0.0009f, 0.0171f, 0.2072f), new Vector3(16.02f, -0.27f, 0.10f), 0.24f);
            Wear("AbyssHeart", "Chest", new Vector3(-0.0009f, 0.0171f, 0.2072f), new Vector3(16.02f, -0.27f, 0.10f), 0.24f);
            Wear("CinderlordFang", "Pelvis", new Vector3(0.1292f, 0.2166f, -0.1637f), new Vector3(-11.87f, -180.00f, 160.00f), 0.28f);
            Wear("DevouredFang", "Pelvis", new Vector3(0.1292f, 0.2166f, -0.1637f), new Vector3(-11.87f, -180.00f, 160.00f), 0.28f);
            Wear("HollowSigil", "Head", new Vector3(-0.0002f, 0.0909f, -0.1554f), new Vector3(-0.19f, -0.00f, 0.24f), 0.75f);
            Wear("EmberStew", "Pelvis", new Vector3(-0.0008f, 0.0597f, 0.2427f), new Vector3(-1.87f, -180.00f, -180.00f), 0.38f);
            Wear("AshenCovenant", "ThighR", new Vector3(-0.1090f, 0.2442f, -0.0099f), new Vector3(-4.41f, -90.52f, -177.96f), 0.36f);
            Wear("KindlingUrn", "Chest", new Vector3(0.6194f, 0.4618f, 0.0002f), new Vector3(8.02f, -0.28f, 0.10f), 0.4f);
            Wear("DarkBrand", "Chest", new Vector3(0.6194f, 0.4618f, 0.0002f), new Vector3(7.50f, 19.90f, 2.85f), 0.4f);
        }
    }
}
