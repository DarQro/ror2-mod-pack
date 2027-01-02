using HarmonyLib;
using RoR2;
using UnityEngine;

namespace HoldToRevive
{
    /// <summary>
    /// The game repeats interactions while Interact is held, so without this, looking at a chest
    /// or the teleporter mid-revive would buy or activate it.
    /// </summary>
    [HarmonyPatch(typeof(InteractionDriver), nameof(InteractionDriver.FindBestInteractableObject))]
    internal static class InteractionDriverPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(InteractionDriver __instance, ref GameObject __result)
        {
            if (!ReviveClient.IsReviving(__instance.gameObject))
            {
                return true;
            }
            __result = null;
            return false;
        }
    }
}
