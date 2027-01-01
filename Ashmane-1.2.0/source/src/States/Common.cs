using EntityStates;
using RoR2;
using UnityEngine;

namespace Ashmane.States
{
    /// <summary>Shared helpers for every Ashmane skill.</summary>
    public abstract class AshState : BaseSkillState
    {
        protected FormController form;
        protected Animator animator;
        protected bool crit;
        protected int Element => form ? form.Element : 0;

        public override void OnEnter()
        {
            base.OnEnter();
            form = GetComponent<FormController>();
            animator = GetModelAnimator();
            if (isAuthority) crit = RollCrit();
        }

        /// <summary>Just in front of the beast's muzzle.</summary>
        protected Vector3 Mouth(Vector3 aim) => (form.Beast ? form.Beast.Bone("head").position : characterBody.corePosition + aim) + aim * .45f;

        protected Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > .001f ? v.normalized : characterDirection.forward; }

        protected OverlapAttack Overlap(string box, float coefficient, DamageTypeCombo type, float push, float lift = 0f, float proc = 1f) => new OverlapAttack
        {
            attacker = gameObject, inflictor = gameObject, teamIndex = teamComponent.teamIndex, damage = damageStat * coefficient, isCrit = crit, procCoefficient = proc,
            hitBoxGroup = FindHitBoxGroup(box), hitEffectPrefab = Vfx.spark[Element], damageType = type, pushAwayForce = push, forceVector = Vector3.up * lift
        };

        protected BlastAttack.Result Blast(Vector3 at, float radius, float coefficient, DamageTypeCombo type, float force, Vector3 bonus = default, float proc = 1f) => new BlastAttack
        {
            attacker = gameObject, inflictor = gameObject, teamIndex = teamComponent.teamIndex, attackerFiltering = AttackerFiltering.NeverHitSelf, position = at, radius = radius,
            falloffModel = BlastAttack.FalloffModel.None, baseDamage = damageStat * coefficient, baseForce = force, bonusForce = bonus, crit = crit, damageType = type, procCoefficient = proc,
            impactEffect = EffectCatalog.FindEffectIndexFromPrefab(Vfx.spark[Element])
        }.Fire();

        protected void Swing(string state, float time, bool falling = false)
        {
            if (!animator) return;
            bool fullBody = !animator.GetBool("isMoving") && animator.GetBool("isGrounded");
            float fade = Mathf.Clamp(time * .14f, .02f, .12f);
            if (fullBody)
            {
                PlayCrossfade("Gesture, Additive", "BufferEmpty", fade);
                PlayCrossfade("Gesture, Override", "BufferEmpty", fade);
                PlayCrossfade("FullBody, Override", state, "GroundLight.playbackRate", time, fade);
            }
            else
            {
                PlayCrossfade("FullBody, Override", "BufferEmpty", fade);
                PlayCrossfade("Gesture, Additive", state, "GroundLight.playbackRate", time, fade);
                PlayCrossfade("Gesture, Override", state, "GroundLight.playbackRate", time, fade);
            }
            int step = state == "GroundLight1" ? 1 : state == "GroundLight2" ? 2 : state == "GroundLight3" ? 3 : 0;
            if (step > 0 && form && form.Look) form.Look.OnSwing(step, time, fullBody, falling);
        }

        /// <summary>The shield frames of a dodge.</summary>
        protected void Invulnerable(float seconds)
        {
            if (UnityEngine.Networking.NetworkServer.active) characterBody.AddTimedBuff(RoR2Content.Buffs.HiddenInvincibility, seconds);
        }
    }
}
