using System;
using HarmonyLib;
using RoR2.Networking;
using UnityEngine.Networking;

namespace ModCheck
{
    /// The game looks the reason up by a type name without an assembly. That works only from inside
    /// RoR2.dll, so as soon as any mod patches this method every reason turns into an empty message.
    [HarmonyPatch(typeof(NetworkManagerSystem.KickMessage), nameof(NetworkManagerSystem.KickMessage.Deserialize))]
    internal static class KickReasonFix
    {
        [HarmonyPrefix]
        private static bool Read(NetworkManagerSystem.KickMessage __instance, NetworkReader reader)
        {
            __instance.kickReason = null;
            string name = reader.ReadString();
            Type type = string.IsNullOrEmpty(name) ? null : typeof(NetworkManagerSystem).Assembly.GetType(name, false);
            if (type == null || type.IsAbstract || !typeof(NetworkManagerSystem.BaseKickReason).IsAssignableFrom(type)) return false;
            var reason = (NetworkManagerSystem.BaseKickReason)Activator.CreateInstance(type);
            reason.Deserialize(reader);
            __instance.kickReason = reason;
            return false;
        }
    }
}
