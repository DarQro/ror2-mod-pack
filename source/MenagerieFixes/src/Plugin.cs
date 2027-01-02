using System;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

namespace MenagerieFixes
{
    /// <summary>
    /// Client-side fixes for Menagerie 0.1.0. Does nothing on any other version, so a fixed
    /// Menagerie release is never patched twice.
    /// </summary>
    [BepInPlugin(Guid, "MenagerieFixes", "0.1.0")]
    [BepInDependency(MenagerieGuid)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "local.menageriefixes";
        private const string MenagerieGuid = "com.shmos.menagerie";
        private static readonly Version Supported = new Version(0, 1, 0);

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Version found = Chainloader.PluginInfos[MenagerieGuid].Metadata.Version;
            if (found != Supported)
            {
                Log.LogWarning($"Made for Menagerie {Supported}, found {found}. Not applying any fixes.");
                return;
            }

            var harmony = new Harmony(Guid);
            foreach (Type patch in new[] { typeof(BallToggle), typeof(AnimationLayers), typeof(AlwaysAnimate), typeof(MeleeSwing), typeof(SwingEffect) })
            {
                try
                {
                    harmony.CreateClassProcessor(patch).Patch();
                    Log.LogInfo($"{patch.Name} applied");
                }
                catch (Exception e)
                {
                    Log.LogError($"{patch.Name} failed: {e}");
                }
            }
        }
    }
}
