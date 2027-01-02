using System;
using System.Collections.Generic;
using HarmonyLib;
using RoR2;
using RoR2.Networking;
using UnityEngine.Networking;

namespace ModCheck
{
    /// The game tells the host nothing when it turns a player away.
    [HarmonyPatch(typeof(NetworkManagerSystem), nameof(NetworkManagerSystem.ServerKickClient))]
    internal static class HostNotice
    {
        internal static Action<string> Say = Chat.AddMessage;

        [HarmonyPostfix]
        private static void Kicked(NetworkConnection conn, NetworkManagerSystem.BaseKickReason reason)
        {
            try
            {
                ulong id = (conn as SteamNetworkConnection)?.steamId.ID ?? 0;
                if (reason is NetworkManagerSystem.ModMismatchKickReason)
                    Mismatch(id != 0 ? LobbyMods.NameOf(id) : "", id != 0 ? LobbyMods.OfMember(id) : null);
                else if (reason is NetworkManagerSystem.SimpleLocalizedKickReason simple && simple.baseToken == "KICK_REASON_BADVERSION" && simple.formatArgs?.Length == 2)
                    Say(Messages.HostVersion(id != 0 ? LobbyMods.NameOf(id) : "", ModList.Clean(simple.formatArgs[0]), simple.formatArgs[1]));
            }
            catch (Exception e) { ModCheckPlugin.Log.LogError(e); }
        }

        internal static void Mismatch(string name, List<ModEntry> theirs)
        {
            Comparison mods = theirs == null ? null : Comparison.Of(
                Comparison.CheckedLines(theirs), NetworkModCompatibilityHelper.networkModList, theirs, LobbyMods.Mine);
            foreach (string line in Messages.ForHost(name, mods)) Say(line);
        }
    }
}
