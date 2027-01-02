using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using R2API.Utils;
using RoR2;
using RoR2.Networking;
using UnityEngine;
using UnityEngine.Networking;

namespace HoldToRevive
{
    [BepInPlugin(Guid, "HoldToRevive", Version)]
    [BepInDependency("com.bepis.r2api")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.EveryoneNeedSameModVersion)]
    public sealed class HoldToRevivePlugin : BaseUnityPlugin
    {
        public const string Guid = "com.shmos.holdtorevive";
        public const string Version = "1.1.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<float> HoldSeconds;
        internal static ConfigEntry<float> Radius;
        internal static ConfigEntry<float> ReviveWindow;

        private void Awake()
        {
            Log = Logger;
            HoldSeconds = Config.Bind("Revive", "HoldSeconds", 6f, new ConfigDescription(
                "How long Interact must be held to revive a teammate. The host's value is used for everyone.",
                new AcceptableValueRange<float>(0.5f, 60f)));
            Radius = Config.Bind("Revive", "Radius", 4f, new ConfigDescription(
                "How close to the body you must stand, in metres. The host's value is used for everyone.",
                new AcceptableValueRange<float>(1f, 30f)));

            ReviveWindow = Config.Bind("Revive", "ReviveWindowSeconds", 45f, new ConfigDescription(
                "How long after dying a revive can still be started. The host's value is used for everyone.",
                new AcceptableValueRange<float>(5f, 600f)));

            Run.onRunStartGlobal += _ => XpPenalty.Missed.Clear();
            Run.onRunDestroyGlobal += _ => XpPenalty.Missed.Clear();

            GameObject root = new GameObject("HoldToRevive");
            root.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(root);
            ReviveServer server = root.AddComponent<ReviveServer>();
            ReviveClient client = root.AddComponent<ReviveClient>();

            NetworkManagerSystem.onStartServerGlobal += () =>
                NetworkServer.RegisterHandler(HoldMessage.MsgType, server.OnHoldMessage);
            NetworkManagerSystem.onStartClientGlobal += networkClient =>
            {
                networkClient.RegisterHandler(DownedStateMessage.MsgType, client.OnDownedState);
                networkClient.RegisterHandler(MissedXpMessage.MsgType, client.OnMissedXp);
            };

            Harmony.CreateAndPatchAll(typeof(InteractionDriverPatch), Guid);
            Harmony.CreateAndPatchAll(typeof(XpPenalty.Patches), Guid);
            Log.LogInfo($"HoldToRevive {Version} loaded: hold Interact for {HoldSeconds.Value}s within {Radius.Value}m.");
        }
    }
}
