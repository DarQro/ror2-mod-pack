using R2API;
using RoR2;
using UnityEngine;

namespace Ashmane
{
    internal static class Buffs
    {
        public static BuffDef beast, rot, frost, howl, prowl, oath, oathCooldown, brand, shiftBurstCooldown;

        public static void Init()
        {
            Color fire = new Color(1f, .5f, .15f), ice = new Color(.5f, .85f, 1f);
            beast = Make("BeastForm", "Beast", fire);
            rot = Make("CinderRot", "Rot", fire, stack: true, debuff: true);
            frost = Make("Frostbite", "Frost", ice, stack: true, debuff: true);
            howl = Make("Howl", "Rend", new Color(1f, .3f, .2f));
            prowl = Make("Prowl", "Prowl", new Color(.6f, 1f, .5f));
            oath = Make("AshenCovenant", "Oath", new Color(1f, .75f, .4f));
            oathCooldown = Make("AshenCovenantCooldown", "Oath", new Color(.5f, .5f, .55f), cooldown: true);
            brand = Make("DarkBrand", "Brand", new Color(.45f, .6f, 1f));
            shiftBurstCooldown = Make("ShiftBurstCooldown", "Beast", new Color(.58f, .5f, .44f), cooldown: true);
        }

        static BuffDef Make(string name, string icon, Color color, bool stack = false, bool debuff = false, bool cooldown = false)
        {
            var b = ScriptableObject.CreateInstance<BuffDef>();
            b.name = "bdAshmane" + name;
            b.iconSprite = Assets.Sprite("buff_" + icon + ".png");
            b.buffColor = color; b.canStack = stack; b.isDebuff = debuff; b.isCooldown = cooldown; b.ignoreGrowthNectar = cooldown || name == "BeastForm";
            ContentAddition.AddBuffDef(b);
            return b;
        }
    }
}
