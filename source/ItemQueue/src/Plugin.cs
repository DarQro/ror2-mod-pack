using System;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.Permissions;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using R2API;
using R2API.Utils;
using RoR2;
using UnityEngine;

[module: UnverifiableCode]
#pragma warning disable CS0618
[assembly: SecurityPermission(SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore CS0618

namespace ItemQueue
{
    [BepInPlugin(Guid, "ItemQueue", Version)]
    [BepInDependency("com.bepis.r2api")]
    [BepInDependency("com.bepis.r2api.content_management")]
    [BepInDependency("com.bepis.r2api.language")]
    [BepInDependency(ProperSaveGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]
    public sealed class ItemQueuePlugin : BaseUnityPlugin
    {
        public const string Guid = "com.shmos.itemqueue";
        public const string Version = "1.2.0";
        internal const string ProperSaveGuid = "com.KingEnderBrine.ProperSave";

        internal static ManualLogSource Log;
        internal static ConfigEntry<string> SavedQueue;

        /// Queued items replace random drops of the same tier.
        internal static ArtifactDef Foresight;

        /// Monsters drop items straight into inventories, one player at a time.
        internal static ArtifactDef Tribute;

        internal static Sprite PickIcon;

        internal static bool ForesightOn => IsOn(Foresight);
        internal static bool TributeOn => IsOn(Tribute);

        internal static bool IsOn(ArtifactDef artifact) =>
            artifact && RunArtifactManager.instance && RunArtifactManager.instance.IsArtifactEnabled(artifact);

        private void Awake()
        {
            Log = Logger;
            SavedQueue = Config.Bind("Queue", "Items", "",
                "Your item queue. Edit it in the lobby with the Item queue button. Changes made during a run are not saved here.");

            Foresight = AddArtifact("ShmosForesight", "FORESIGHT", "foresight", "Artifact of Foresight",
                "Random drops become the next item of the same tier in your queue. Set it with the Item queue button in the lobby, or hold the scoreboard key during a run.");
            Tribute = AddArtifact("ShmosTribute", "TRIBUTE", "tribute", "Artifact of Tribute",
                "Monsters can drop items on death, but chests no longer spawn. Items go straight to players' inventories, taking turns. With Artifact of Command, each player picks theirs.");

            PickIcon = Icon("pick.png");

            Harmony harmony = new Harmony(Guid);
            Patch(harmony, typeof(Net.Patches));
            Patch(harmony, typeof(Queue.Patches));
            Patch(harmony, typeof(Queue.ChosenItemPatches));
            Patch(harmony, typeof(Delivery.Patches));
            Patch(harmony, typeof(QueuePanel.Patches));
            Patch(harmony, typeof(QueuePanel.RunPatches));
            Patch(harmony, typeof(PickPrompt.Patches));
            Delivery.Init();
            if (Chainloader.PluginInfos.ContainsKey(ProperSaveGuid))
            {
                try { SaveSupport.Init(); }
                catch (Exception e) { Log.LogError($"Could not set up ProperSave support: {e}"); }
            }
            Log.LogInfo($"ItemQueue {Version} loaded.");
        }

        private void Update() => Queue.ClientUpdate();

        // One broken feature after a game update should not take the others down.
        private static void Patch(Harmony harmony, Type type)
        {
            try { harmony.CreateClassProcessor(type).Patch(); }
            catch (Exception e) { Log.LogError($"Could not apply {type.FullName}: {e}"); }
        }

        private static ArtifactDef AddArtifact(string id, string token, string icon, string name, string description)
        {
            ArtifactDef def = ScriptableObject.CreateInstance<ArtifactDef>();
            def.cachedName = id;
            def.nameToken = $"SHMOS_ARTIFACT_{token}_NAME";
            def.descriptionToken = $"SHMOS_ARTIFACT_{token}_DESC";
            def.smallIconSelectedSprite = Icon(icon + "_on.png");
            def.smallIconDeselectedSprite = Icon(icon + "_off.png");
            LanguageAPI.Add(def.nameToken, name);
            LanguageAPI.Add(def.descriptionToken, description);
            if (!ContentAddition.AddArtifactDef(def)) Log.LogError($"{name} was not registered.");
            return def;
        }

        private static Sprite Icon(string file)
        {
            using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(file);
            byte[] data = new byte[stream.Length];
            stream.Read(data, 0, data.Length);
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = file, wrapMode = TextureWrapMode.Clamp };
            texture.LoadImage(data);
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }
    }
}
