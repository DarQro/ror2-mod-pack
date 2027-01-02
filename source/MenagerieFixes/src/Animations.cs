using System.Collections;
using System.Reflection;
using EntityStates;
using HarmonyLib;
using UnityEngine;

namespace MenagerieFixes
{
    /// <summary>Remembers the last swing so its effect can appear on the matching side.</summary>
    internal class LastSwing : MonoBehaviour
    {
        public string state;
    }

    /// <summary>
    /// Menagerie plays each move on one animator layer. The characters it borrows from spread most
    /// moves over two, and some layers are nearly invisible alone (Loader's "Gesture, Override" has
    /// a weight of 0.29). This plays them the way the base game does.
    /// </summary>
    [HarmonyPatch]
    internal static class AnimationLayers
    {
        private const string Override = "Gesture, Override";
        private const string Additive = "Gesture, Additive";
        private const string FullBody = "FullBody, Override";
        private const float Fade = 0.06f;

        private static MethodBase TargetMethod() => AccessTools.Method("Menagerie.States.FormState:Anim");

        private static bool Prefix(EntityState __instance, string layer, string state, string rate, float time)
        {
            Animator animator = Model.Animator(__instance);
            if (!animator || time <= 0f)
            {
                return true;
            }

            switch (state)
            {
                // Clubtail and Tumbrel
                case "SwingFistLeft":
                case "SwingFistRight":
                    Remember(animator, state);
                    Play(animator, Additive, state, rate, time);
                    Play(animator, Override, state, rate, time);
                    return false;

                // Tumbrel's Scale Burst. The punch only shows in full on the full body layer.
                case "ChargePunch":
                    Play(animator, FullBody, state, rate, time);
                    return false;

                // Clubtail's Colossus. The wind-up leads into an endless loop, so end it by hand.
                case "ChargePunchIntro":
                    Play(animator, Additive, state, rate, time);
                    Play(animator, Override, state, rate, time);
                    Run(animator, EndAfter(animator, time, "BufferEmpty", new[] { Additive, Override }, "ChargePunchIntro", "ChargePunchLoop"));
                    return false;

                // Geodon and Skitterjack. Geodon's Crystal Wave asks for the full body layer itself.
                case "GroundLight1":
                case "GroundLight2":
                case "GroundLight3":
                    if (layer != Override)
                    {
                        return true;
                    }
                    Remember(animator, state);
                    if (!animator.GetBool("isMoving") && animator.GetBool("isGrounded"))
                    {
                        Play(animator, FullBody, state, rate, time);
                    }
                    else
                    {
                        Play(animator, Additive, state, rate, time);
                        Play(animator, Override, state, rate, time);
                    }
                    return false;

                // Rook's Sample
                case "ThrowGrenade":
                    Play(animator, Additive, state, rate, time);
                    Play(animator, Override, state, rate, time);
                    return false;

                // Thornwick, Brine and Voltaine. FireGauntlet is only the recoil and expects the arms
                // to be raised already. Cast1 is the whole throw.
                case "FireGauntletLeft":
                    Play(animator, Additive, "Cast1Left", rate, time);
                    return false;
                case "FireGauntletRight":
                    Play(animator, Additive, "Cast1Right", rate, time);
                    return false;

                // Voltaine's Amplify. Left alone this holds the arms up for 80 loops.
                case "HoldGauntletsUp":
                    Play(animator, Additive, state, rate, time);
                    Run(animator, EndAfter(animator, time, "LowerGauntlets", new[] { Additive }, "HoldGauntletsUp"));
                    return false;

                // Thornwick's Flashover hands back to the main state at once, which resets the body
                // layer, so start the launch after that has happened.
                case "FlyUp":
                    Run(animator, PlayOnceInMain(__instance.outer, animator, layer, state, rate, time));
                    return false;
            }
            return true;
        }

        private static void Play(Animator animator, string layer, string state, string rate, float time)
        {
            int index = animator.GetLayerIndex(layer);
            if (index < 0 || !animator.HasState(index, Animator.StringToHash(state)))
            {
                Plugin.Log.LogWarning($"{animator.name} has no '{state}' on '{layer}'");
                return;
            }
            animator.speed = 1f;
            animator.Update(0f);
            animator.SetFloat(rate, 1f);
            animator.CrossFadeInFixedTime(state, Fade, index);
            animator.Update(0f);
            float length = animator.GetNextAnimatorStateInfo(index).length;
            if (length > 0f)
            {
                animator.SetFloat(rate, length / time);
            }
        }

        private static void Remember(Animator animator, string state)
        {
            if (!animator.TryGetComponent(out LastSwing swing))
            {
                swing = animator.gameObject.AddComponent<LastSwing>();
            }
            swing.state = state;
        }

        private static void Run(Animator animator, IEnumerator routine)
        {
            if (!animator.TryGetComponent(out LastSwing host))
            {
                host = animator.gameObject.AddComponent<LastSwing>();
            }
            host.StartCoroutine(routine);
        }

        private static IEnumerator EndAfter(Animator animator, float time, string exit, string[] layers, params string[] states)
        {
            yield return new WaitForSeconds(time);
            if (!animator)
            {
                yield break;
            }
            foreach (string layer in layers)
            {
                int index = animator.GetLayerIndex(layer);
                AnimatorStateInfo info = animator.IsInTransition(index) ? animator.GetNextAnimatorStateInfo(index) : animator.GetCurrentAnimatorStateInfo(index);
                foreach (string state in states)
                {
                    // Something else may have started on this layer since. Leave that alone.
                    if (info.shortNameHash == Animator.StringToHash(state))
                    {
                        animator.CrossFadeInFixedTime(exit, 0.15f, index);
                        break;
                    }
                }
            }
        }

        private static IEnumerator PlayOnceInMain(RoR2.EntityStateMachine machine, Animator animator, string layer, string state, string rate, float time)
        {
            for (float waited = 0f; waited < 0.25f; waited += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                if (!machine || !animator)
                {
                    yield break;
                }
                if (machine.IsInMainState() && !machine.HasPendingState())
                {
                    Play(animator, layer, state, rate, time);
                    yield break;
                }
            }
        }
    }

    /// <summary>
    /// The Loader and Merc rigs stop moving their bones when Unity thinks the original model is off
    /// screen. Menagerie replaces that model, so keep every form animating.
    /// </summary>
    [HarmonyPatch]
    internal static class AlwaysAnimate
    {
        private static MethodBase TargetMethod() => AccessTools.Method("Menagerie.FormLook:Start");

        private static void Postfix(MonoBehaviour __instance)
        {
            if (__instance.TryGetComponent(out Animator animator))
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }
    }

    internal static class Model
    {
        public static Animator Animator(EntityState state)
        {
            RoR2.ModelLocator locator = state.outer.commonComponents.modelLocator;
            return locator && locator.modelTransform ? locator.modelTransform.GetComponent<Animator>() : null;
        }
    }
}
