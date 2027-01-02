using System.Reflection;
using EntityStates;
using HarmonyLib;
using RoR2;

namespace MenagerieFixes
{
    /// <summary>
    /// Tumbrel's ball ends itself on a Utility press but never marks the press as used. The main
    /// state then sees the button still held and curls straight back up whenever Curl Up is off
    /// cooldown. The ball also ignores presses in its first 0.3s and never handles Special.
    /// </summary>
    [HarmonyPatch]
    internal static class BallToggle
    {
        private static readonly AccessTools.FieldRef<object, bool> Released =
            AccessTools.FieldRefAccess<bool>(AccessTools.TypeByName("Menagerie.States.TumbrelBall"), "released");

        private static MethodBase TargetMethod() => AccessTools.Method("Menagerie.States.TumbrelBall:FixedUpdate");

        private static void Postfix(EntityState __instance)
        {
            EntityStateMachine machine = __instance.outer;
            InputBankTest input = machine.commonComponents.inputBank;
            if (!input || !Util.HasEffectiveAuthority(machine.gameObject))
            {
                return;
            }

            if (Released(__instance) && input.skill3.justPressed)
            {
                if (!machine.HasPendingState())
                {
                    machine.SetNextStateToMain();
                }
                input.skill3.hasPressBeenClaimed = true;
                return;
            }

            // Only the main state runs skills, so the form menu has to be opened from here.
            SkillLocator skills = machine.commonComponents.skillLocator;
            if (input.skill4.justPressed && !input.skill4.hasPressBeenClaimed && skills && skills.special && skills.special.ExecuteIfReady())
            {
                input.skill4.hasPressBeenClaimed = true;
            }
        }
    }
}
