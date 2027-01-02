using System;
using System.Security;
using System.Security.Permissions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using R2API;
using R2API.Utils;

[module: UnverifiableCode]
#pragma warning disable CS0618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618
[assembly: HG.Reflection.SearchableAttribute.OptIn]

namespace Ashmane
{
    internal static class Log
    {
        public static ManualLogSource src;
        public static void Info(object o) => src.LogInfo(o);
        public static void Error(object o) => src.LogError(o);
    }

    [BepInDependency(R2API.ContentManagement.R2APIContentManager.PluginGUID)]
    [BepInDependency(R2API.Networking.NetworkingAPI.PluginGUID)]
    [BepInDependency(ItemAPI.PluginGUID)]
    [BepInDependency(LanguageAPI.PluginGUID)]
    [BepInDependency(PrefabAPI.PluginGUID)]
    [BepInDependency(RecalculateStatsAPI.PluginGUID)]
    [BepInDependency(Skins.PluginGUID)]
    [BepInDependency(DotAPI.PluginGUID)]
    [BepInDependency(DamageAPI.PluginGUID)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]
    [BepInPlugin(Guid, "Ashmane", Version)]
    public class AshmanePlugin : BaseUnityPlugin
    {
        public const string Guid = "com.shmos.ashmane", Version = "1.5.0";
        internal static AshmanePlugin instance;

        void Awake()
        {
            instance = this;
            Log.src = Logger;
            Settings.Init(Config);
            Step("effects", Vfx.Init);
            Step("voice", Voice.Init);
            Step("hunt", HuntEvent.Init);
            Step("buffs", Buffs.Init);
            Step("rot", Rot.Init);
            Step("survivor", Survivor.Init);
            Step("items", Items.Init);
            Step("text", Text.Init);
            Step("hooks", () => { new Harmony(Guid).PatchAll(typeof(AshmanePlugin).Assembly); ItemEffects.Init(); });
            gameObject.AddComponent<Keeper>();
            Log.Info("Ashmane " + Version + " loaded");
        }

        static void Step(string what, Action run)
        {
            try { run(); }
            catch (Exception e) { Log.Error($"Setting up {what} failed: {e}"); }
        }
    }

    internal static class Settings
    {
        public static ConfigEntry<float> catchWindow, fangChance, volume;
        public static void Init(ConfigFile c)
        {
            volume = c.Bind("Audio", "Primal volume", .8f, new ConfigDescription("Extra local Ashmane sound effects.", new AcceptableValueRange<float>(0f,1f)));
            catchWindow = c.Bind("Soulpiercer", "Catch window size", 1f, new ConfigDescription("Multiplies how long the perfect catch window lasts. 1 is the intended difficulty.", new AcceptableValueRange<float>(.5f, 2.5f)));
            fangChance = c.Bind("Items", "Cinderlord Fang drop chance", 10f, new ConfigDescription("Percent chance, per player, for a teleporter boss to drop a Cinderlord Fang.", new AcceptableValueRange<float>(0f, 100f)));
        }
    }
}
