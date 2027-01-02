using System;
using System.Security;
using System.Security.Permissions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

[module: UnverifiableCode]
#pragma warning disable CS0618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618

namespace ModCheck
{
    // No R2API dependency on purpose: R2API checks every mod that depends on it, and this one
    // must never be the reason someone is turned away.
    [BepInPlugin(Guid, "ModCheck", Version)]
    [BepInDependency("com.shmos.runkeeper", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class ModCheckPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.shmos.modcheck";
        public const string Version = "1.0.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> ShareModList;

        private void Awake()
        {
            Log = Logger;
            ShareModList = Config.Bind("General", "ShareModList", true,
                "Let others in your Steam lobby read which mods you have, so both sides can see what differs.");
            var harmony = new Harmony(Guid);
            Feature("kick reasons", () => harmony.CreateClassProcessor(typeof(KickReasonFix)).Patch());
            Feature("sharing mod lists", () => gameObject.AddComponent<LobbyMods>());
            Feature("explaining disconnects", () => Explainer.Init(harmony, gameObject));
            Feature("telling the host", () => harmony.CreateClassProcessor(typeof(HostNotice)).Patch());
            Log.LogInfo($"ModCheck {Version} loaded.");
        }

        // One broken feature after a game update should not take the others down.
        private static void Feature(string name, Action init)
        {
            try { init(); }
            catch (Exception e) { Log.LogError($"Could not set up {name}: {e}"); }
        }
    }
}
