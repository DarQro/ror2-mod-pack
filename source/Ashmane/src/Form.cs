using HarmonyLib;
using RoR2;
using RoR2.HudOverlay;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace Ashmane
{
    /// <summary>Holds both skill sets, swaps between knight and beast, and runs the glaive catch.</summary>
    public partial class FormController : MonoBehaviour
    {
        public CharacterBody body;
        public GenericSkill passive;
        public GenericSkill[] knight, beast;

        public bool IsBeast { get; private set; }
        /// <summary>0 for Cinder Rot, 1 for Frostbite.</summary>
        public int Element => passive && passive.skillDef && passive.skillDef == Survivor.frostRot ? 1 : 0;
        public AshmaneLook Look { get; private set; }
        public BeastAnimator Beast => Look ? Look.beast : null;
        float changedAt = -9f;

        void Start()
        {
            var t = body.modelLocator ? body.modelLocator.modelTransform : null;
            Look = t ? t.GetComponent<AshmaneLook>() : null;
            if (Beast) Beast.body = body;
        }

        public void SetForm(bool toBeast)
        {
            changedAt = Time.time;
            if (IsBeast == toBeast) return;
            IsBeast = toBeast;
            var set = toBeast ? beast : knight;
            var l = body.skillLocator;
            l.primary = set[0]; l.secondary = set[1]; l.utility = set[2]; l.special = set[3];
            if (!toBeast && Flying && body.healthComponent && body.healthComponent.alive && body.inputBank && body.hasEffectiveAuthority && Verdict < 0 &&
                Mathf.Abs(Time.fixedTime - thrownAt - WindowCentre) <= HalfWindow + GoodMargin)
                Attempt(Time.fixedTime - thrownAt);
            if (Look) { Look.beastForm = toBeast; Look.roll = 0f; Look.Show(); }
            body.MarkAllStatsDirty();
        }

        void Update()
        {
            bool alive = body.healthComponent && body.healthComponent.alive;
            View(alive);
            Meter(alive);
            if (!alive) { if (IsBeast) SetForm(false); EndFlight(); return; }
            // The buff is the server's record of the form. If a state was lost on the way, follow it.
            if (Time.time - changedAt > 1.5f && body.HasBuff(Buffs.beast) != IsBeast) SetForm(!IsBeast);
        }

        void FixedUpdate()
        {
            Slide();
            var input = body.inputBank;
            if (!input || !input.skill1.down) catchUsedPrimary = false;
            if (IsBeast && Flying && body.hasEffectiveAuthority && Time.fixedTime - thrownAt < FlightTime) return;
            if (!Flying) { if (chain > 0 && Time.fixedTime > chainUntil) chain = 0; return; }
            float t = Time.fixedTime - thrownAt;
            if (!body.hasEffectiveAuthority)
            {
                if (t >= WindowCentre) EndFlight();
                return;
            }
            if (t >= FlightTime)
            {
                if (Verdict < 0) { Verdict = 0; VerdictProgress = 1f; chain = 0; }
                EndFlight();
                return;
            }
            // The catch belongs to the flight, including when the aim state has already ended.
            if (Verdict >= 0 || !input || t <= .25f) return;
            bool primary = input.skill1.justPressed, secondary = input.skill2.justPressed;
            if (!primary && !secondary) return;
            if (primary) { catchUsedPrimary = true; input.skill1.hasPressBeenClaimed = true; }
            if (secondary) input.skill2.hasPressBeenClaimed = true;
            Attempt(t);
        }

        void OnDestroy() { if (cat) Destroy(cat); DropBar(); Meter(false); View(false); }

        // ---- Camera: closer while aiming, wider while rushing. ----

        float aimUntil = -1f, rushUntil = -1f;
        CameraTargetParams.CameraParamsOverrideHandle zoom, wide;
        RoR2.UI.CrosshairUtils.OverrideRequest crosshair;
        public bool Aiming => Time.time < aimUntil && !IsBeast;

        /// <summary>Called on every step of an aiming state, so that nothing has to be undone when the state is cut short.</summary>
        public void TakeAim() { aimUntil = Time.time + .1f; if (Look) Look.aimUntil = aimUntil; }
        public void Rush() => rushUntil = Time.time + .08f;

        void View(bool on)
        {
            var cam = body ? body.GetComponent<CameraTargetParams>() : null;
            if (!cam || !cam.cameraParams || !body.hasEffectiveAuthority) return;
            bool aim = on && Aiming, rush = on && !aim && Time.time < rushUntil;
            if (aim != zoom.isValid)
            {
                if (aim)
                {
                    var d = cam.cameraParams.data; var p = d.idealLocalCameraPos.value;
                    d.idealLocalCameraPos = new Vector3(p.x + 1.15f, p.y + .1f, p.z * .62f); d.fov = 50f;
                    zoom = cam.AddParamsOverride(new CameraTargetParams.CameraParamsOverrideRequest { cameraParamsData = d, priority = 1f }, .22f);
                    crosshair = RoR2.UI.CrosshairUtils.RequestOverrideForBody(body, Vfx.aimCrosshair, RoR2.UI.CrosshairUtils.OverridePriority.Skill);
                }
                else { zoom = cam.RemoveParamsOverride(zoom, .25f); crosshair?.Dispose(); crosshair = null; }
            }
            if (rush != wide.isValid)
            {
                if (rush)
                {
                    var d = cam.cameraParams.data; d.idealLocalCameraPos = d.idealLocalCameraPos.value * 1.1f; d.fov = 70f;
                    wide = cam.AddParamsOverride(new CameraTargetParams.CameraParamsOverrideRequest { cameraParamsData = d, priority = .5f }, .12f);
                }
                else wide = cam.RemoveParamsOverride(wide, .4f);
            }
        }

        // ---- Momentum: a roll or a pounce runs out into the sprint instead of stopping. ----

        Vector3 slide; float slideTime, slideLeft;
        /// <summary>How fast this body sprints, whether or not it is sprinting right now.</summary>
        public float SprintSpeed => body.isSprinting ? body.moveSpeed : body.moveSpeed * body.sprintingSpeedMultiplier;
        public void Glide(Vector3 velocity, float time) { velocity.y = 0f; slide = velocity; slideTime = slideLeft = time; }
        public void StopGlide() => slideLeft = 0f;

        /// <summary>A jump that keeps the speed of what came before it, up to a limit in sprint speeds. Returns the new velocity.</summary>
        public Vector3 LeapFrom(Vector3 flat, float limit)
        {
            var m = body.characterMotor; m.jumpCount++;
            var sfx = body.GetComponent<SfxLocator>(); if (sfx && !string.IsNullOrEmpty(sfx.jumpSound)) Util.PlaySound(sfx.jumpSound, gameObject);
            body.TriggerJumpEventGlobally();
            flat.y = 0f;
            return Vector3.ClampMagnitude(flat, SprintSpeed * limit) + Vector3.up * body.jumpPower;
        }

        void Slide()
        {
            if (slideLeft <= 0f || !body.hasEffectiveAuthority) return;
            slideLeft -= Time.fixedDeltaTime;
            var m = body.characterMotor; var to = body.inputBank ? body.inputBank.moveVector : Vector3.zero; to.y = 0f;
            // Letting go of the stick is asking to stop.
            if (!m || to.sqrMagnitude < .01f || slide.sqrMagnitude < 1f) { slideLeft = 0f; return; }
            slide = Vector3.RotateTowards(slide, to.normalized * slide.magnitude, 7f * Time.fixedDeltaTime, 0f);
            float speed = Mathf.Lerp(SprintSpeed, slide.magnitude, slideLeft / slideTime);
            // Leaving the ground hands the whole of it to the jump.
            if (!m.isGrounded && m.velocity.y > 3f) slideLeft = 0f;
            var flat = slide.normalized * Mathf.Max(speed, new Vector2(m.velocity.x, m.velocity.z).magnitude);
            m.velocity = new Vector3(flat.x, m.velocity.y, flat.z);
        }

        // ---- Soulpiercer: throw, then press the button again as the glaive comes home. ----

        public const float FlightTime = 1.35f, WindowCentre = .95f, GoodMargin = .13f;
        public const int MaxChain = 5;
        public const float HeatedMultiplier = 1.2f;
        static readonly float[] windows = { .28f, .23f, .18f };
        public int chain;
        public bool Flying { get; private set; }
        public bool Heated => chain >= 3;
        public bool CatchUsedPrimary => catchUsedPrimary && body.inputBank && body.inputBank.skill1.down;
        public float Progress => Mathf.Clamp01((Time.time - thrownAt) / FlightTime);
        public float HalfWindow => windows[Mathf.Min(chain, windows.Length - 1)] * .5f * Settings.catchWindow.Value;
        /// <summary>-1 undecided, 0 missed, 1 good, 2 perfect.</summary>
        public int Verdict { get; private set; } = -1;
        public float VerdictProgress { get; private set; }
        /// <summary>How long a perfect catch keeps the next throw empowered.</summary>
        public const float ChainTime = 5f;
        /// <summary>Server time of the last Devour that healed, so that a bite through a crowd heals once.</summary>
        [System.NonSerialized] public float fedAt = -9f;
        float thrownAt, chainUntil;
        bool catchUsedPrimary;
        FlyingGlaive glaive;
        OverlayController bar;

        public void BeginFlight(Vector3 from, Vector3 to)
        {
            DropGlaive();
            Flying = true; Verdict = -1; thrownAt = Time.fixedTime;
            if (Look && Look.glaive)
            {
                glaive = FlyingGlaive.Throw(Look, from, to, FlightTime, Element);
                Look.glaiveAway = true; Look.Show();
            }
            if (!body.hasEffectiveAuthority) return;
            DropBar();
            bar = HudOverlayManager.AddOverlay(gameObject, new OverlayCreationParams { prefab = CatchBar.Prefab, childLocatorEntry = "CrosshairExtras" });
            bar.onInstanceAdded += (c, g) => { if (g.TryGetComponent(out CatchBar b)) b.owner = this; };
        }

        void Attempt(float t)
        {
            VerdictProgress = t / FlightTime;
            float off = Mathf.Abs(t - WindowCentre);
            var skill = knight[1];
            if (off <= HalfWindow)
            {
                Verdict = 2;
                Gain(25);
                Sound(Voice.chime);
                Gate(Look && Look.glaive ? Look.glaive.transform.position : body.corePosition,
                    body.inputBank.aimDirection, 1.1f + chain*.17f, true);
                Util.PlaySound("Play_railgunner_m2_reload_pass", gameObject);
                Util.PlaySound("Play_merc_sword_impact", gameObject);
                Vfx.Spawn(Vfx.spark[Element], Look && Look.glaive ? Look.glaive.transform.position + Look.glaive.transform.up * .3f : body.corePosition, .8f);
                chain = Mathf.Min(chain + 1, MaxChain);
                chainUntil = Time.fixedTime + ChainTime;
                if (skill.stock < skill.maxStock) skill.stock++;
                if (skill.stock >= skill.maxStock) skill.rechargeStopwatch = 0f;
                // Keep the button held after the catch and the next throw is already being aimed.
                if (body.inputBank) body.inputBank.skill2.hasPressBeenClaimed = false;
                EndFlight(true);
            }
            else if (off <= HalfWindow + GoodMargin)
            {
                Verdict = 1; chain = 0;
                Util.PlaySound("Play_railgunner_m2_reload_basic", gameObject);
                Refund(skill);
                EndFlight(true);
            }
            else
            {
                Verdict = 0; chain = 0;
                if (glaive) glaive.missed = true;
                Util.PlaySound("Play_railgunner_m2_reload_fail", gameObject);
            }
        }

        static void Refund(GenericSkill s) { if (s.stock < s.maxStock) s.RechargeFraction(.5f); }

        public void EndFlight(bool caught = false)
        {
            // A catch leaves the glaive a last few centimetres to travel. Anything else that ends the flight does so at once.
            if (caught && glaive) { glaive.Snap(); glaive = null; }
            else if (Flying || Look && Look.flying) DropGlaive();
            if (!Flying) return;
            Flying = false;
            Invoke(nameof(DropBar), .35f);
        }

        void DropGlaive()
        {
            if (Look && Look.flying) Look.flying.Arrive();
            glaive = null;
        }

        void DropBar()
        {
            CancelInvoke(nameof(DropBar));
            if (bar != null) { HudOverlayManager.RemoveOverlay(bar); bar = null; }
        }
    }

    /// <summary>Glaive skills cannot be used while the glaive is in the air.</summary>
    public class GlaiveSkillDef : SteppedSkillDef
    {
        public override bool CanExecute(GenericSkill slot) => base.CanExecute(slot) && Held(slot, checkCatchInput: true);
        public override bool IsReady(GenericSkill slot) => base.IsReady(slot) && Held(slot);
        static bool Held(GenericSkill slot, bool checkCatchInput = false) =>
            !slot.characterBody || !slot.characterBody.TryGetComponent(out FormController f) ||
            !f.Flying && !(checkCatchInput && slot == f.knight[0] && f.CatchUsedPrimary);
    }

    [HarmonyPatch(typeof(CharacterBody), nameof(CharacterBody.RecalculateStats))]
    internal static class MirrorCooldowns
    {
        /// <summary>The game only updates the four active skills, so the resting form gets the same cooldown reduction and bonus stock here.</summary>
        static void Postfix(CharacterBody __instance)
        {
            if (!__instance.TryGetComponent(out FormController f) || f.knight == null || !f.knight[0]) return;
            var on = f.IsBeast ? f.beast : f.knight; var off = f.IsBeast ? f.knight : f.beast;
            for (int i = 0; i < 4; i++)
            {
                off[i].cooldownScale = on[i].cooldownScale;
                off[i].flatCooldownReduction = on[i].flatCooldownReduction;
                off[i].SetBonusStockFromBody(on[i].bonusStockFromBody / Mathf.Max(on[i].bonusStockMultiplier, 1));
            }
        }
    }

    [HarmonyPatch(typeof(CharacterBody), nameof(CharacterBody.OnInventoryChanged))]
    internal static class MirrorHeresy
    {
        /// <summary>Heresy items replace a skill in both forms. The shapeshift is kept (see KeepShift).</summary>
        static void Postfix(CharacterBody __instance)
        {
            if (!__instance.inventory || !__instance.TryGetComponent(out FormController f) || f.knight == null || !f.knight[0]) return;
            var off = f.IsBeast ? f.knight : f.beast;
            __instance.ReplaceSkillIfItemPresent(off[0], RoR2Content.Items.LunarPrimaryReplacement.itemIndex, CharacterBody.CommonAssets.lunarPrimaryReplacementSkillDef);
            __instance.ReplaceSkillIfItemPresent(off[1], RoR2Content.Items.LunarSecondaryReplacement.itemIndex, CharacterBody.CommonAssets.lunarSecondaryReplacementSkillDef);
            __instance.ReplaceSkillIfItemPresent(off[2], RoR2Content.Items.LunarUtilityReplacement.itemIndex, CharacterBody.CommonAssets.lunarUtilityReplacementSkillDef);
        }
    }

    /// <summary>Essence of Heresy would take away the only way to change shape, so it leaves both shapeshifts alone.</summary>
    [HarmonyPatch(typeof(CharacterBody), "ReplaceSkillIfItemPresent")]
    internal static class KeepShift
    {
        static bool Prefix(CharacterBody __instance, GenericSkill skill) =>
            !skill || !__instance.TryGetComponent(out FormController f) || f.knight == null || f.beast == null || skill != f.knight[3] && skill != f.beast[3];
    }
}
