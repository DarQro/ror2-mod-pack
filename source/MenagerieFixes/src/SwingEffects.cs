using System.Collections.Generic;
using System.Reflection;
using EntityStates;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace MenagerieFixes
{
    /// <summary>Tracks which melee state is running so the effect patch knows whose swing it is.</summary>
    [HarmonyPatch]
    internal static class MeleeSwing
    {
        public static EntityState Current;

        private static MethodBase TargetMethod() => AccessTools.Method("Menagerie.States.MeleeState:FixedUpdate");

        private static void Prefix(EntityState __instance) => Current = __instance;

        private static void Finalizer() => Current = null;
    }

    /// <summary>
    /// MercSwordSlash isn't a registered effect, so EffectManager refuses it and every melee swing
    /// was invisible. The base game attaches these to the model directly, so do that.
    /// </summary>
    [HarmonyPatch]
    internal static class SwingEffect
    {
        private static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();

        private static MethodBase TargetMethod() => AccessTools.Method("Menagerie.Props:Effect");

        private static bool Prefix(GameObject prefab, Vector3 at)
        {
            if (!prefab || prefab.name != "MercSwordSlash")
            {
                return true;
            }
            Animator animator = MeleeSwing.Current != null ? Model.Animator(MeleeSwing.Current) : null;
            if (!animator || !animator.TryGetComponent(out LastSwing swing) || swing.state == null)
            {
                return false;
            }

            string address;
            string child;
            switch (swing.state)
            {
                case "SwingFistLeft":
                    address = "RoR2/Base/Loader/LoaderSwingBasic.prefab";
                    child = "SwingLeft";
                    break;
                case "SwingFistRight":
                    address = "RoR2/Base/Loader/LoaderSwingBasic.prefab";
                    child = "SwingRight";
                    break;
                case "GroundLight3":
                    address = "RoR2/Base/Merc/MercSwordFinisherSlash.prefab";
                    child = "GroundLight3Slash";
                    break;
                default:
                    address = "RoR2/Base/Merc/MercSwordSlash.prefab";
                    child = swing.state + "Slash";
                    break;
            }

            GameObject effect = Load(address);
            Transform parent = Point(animator, child);
            if (effect && parent)
            {
                UnityEngine.Object.Destroy(UnityEngine.Object.Instantiate(effect, parent), 1.5f);
            }
            else
            {
                Plugin.Log.LogWarning($"No swing effect for {animator.name}: {address} at {child}");
            }
            return false;
        }

        private static Transform Point(Animator animator, string name)
        {
            Transform found = animator.TryGetComponent(out ChildLocator locator) ? locator.FindChild(name) : null;
            if (found)
            {
                return found;
            }
            // Merc has these points on the model but doesn't list them in its ChildLocator.
            foreach (Transform t in animator.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }
            return null;
        }

        private static GameObject Load(string address)
        {
            if (!Prefabs.TryGetValue(address, out GameObject prefab) || !prefab)
            {
                prefab = Prefabs[address] = Addressables.LoadAssetAsync<GameObject>(address).WaitForCompletion();
            }
            return prefab;
        }
    }
}
