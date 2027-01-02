using System.Collections.Generic;
using HarmonyLib;
using RoR2;
using UnityEngine.Networking;

namespace HoldToRevive
{
    /// <summary>
    /// XP in the game is one pool shared by the team, so it can't be withheld from one player. Instead each
    /// player carries the XP the team earned while they were down, and their level is worked out without it.
    /// The host counts it and sends it to everyone; every machine applies it in the stat calculation.
    /// </summary>
    internal static class XpPenalty
    {
        /// <summary>XP missed this run, by CharacterMaster net id.</summary>
        internal static readonly Dictionary<uint, ulong> Missed = new Dictionary<uint, ulong>();

        /// <summary>Host only: the player team was just awarded XP.</summary>
        internal static event System.Action<ulong> TeamGainedExperience;

        /// <summary>The body whose stats are being calculated right now.</summary>
        private static CharacterBody calculating;

        internal static void Set(uint master, ulong missed)
        {
            Missed.TryGetValue(master, out ulong old);
            if (old == missed)
            {
                return;
            }
            Missed[master] = missed;
            foreach (CharacterBody body in CharacterBody.readOnlyInstancesList)
            {
                if (body && body.master && body.master.netId.Value == master)
                {
                    body.MarkAllStatsDirty();
                }
            }
        }

        [HarmonyPatch]
        internal static class Patches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(TeamManager), nameof(TeamManager.GiveTeamExperience))]
            private static void Gained(TeamIndex teamIndex, ulong experience)
            {
                if (NetworkServer.active && teamIndex == TeamIndex.Player)
                {
                    TeamGainedExperience?.Invoke(experience);
                }
            }

            [HarmonyPrefix, HarmonyPatch(typeof(CharacterBody), nameof(CharacterBody.RecalculateStats))]
            private static void StatsStart(CharacterBody __instance) => calculating = __instance;

            [HarmonyFinalizer, HarmonyPatch(typeof(CharacterBody), nameof(CharacterBody.RecalculateStats))]
            private static void StatsEnd() => calculating = null;

            [HarmonyPostfix, HarmonyPatch(typeof(TeamManager), nameof(TeamManager.GetTeamLevel))]
            private static void TeamLevel(TeamManager __instance, TeamIndex teamIndex, ref uint __result)
            {
                if (!calculating || teamIndex != TeamIndex.Player || !calculating.isPlayerControlled
                    || !calculating.master
                    || !Missed.TryGetValue(calculating.master.netId.Value, out ulong missed))
                {
                    return;
                }
                ulong total = __instance.GetTeamExperience(teamIndex);
                ulong own = total > missed ? total - missed : 0uL;
                while (__result > 1u && TeamManager.GetExperienceForLevel(__result) > own)
                {
                    __result--;
                }
            }
        }
    }
}
