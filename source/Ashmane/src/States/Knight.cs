using System.Collections.Generic;
using EntityStates;
using EntityStates.Merc.Weapon;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace Ashmane.States
{
    /// <summary>Coiled Glaive: two sweeps and an overhead finisher.</summary>
    public class CoiledGlaive : AshState, SteppedSkillDef.IStepSetter
    {
        const float Begin = .2f, End = .5f;
        int step;
        float duration;
        bool swung;
        OverlapAttack attack;
        readonly List<HurtBox> struck = new List<HurtBox>();
        bool Heavy => step == 2;

        void SteppedSkillDef.IStepSetter.SetStep(int i) { step = i; }

        public override void OnEnter()
        {
            base.OnEnter();
            duration = (Heavy ? .95f : .7f) / attackSpeedStat;
            StartAimMode();
            Swing("GroundLight" + (step + 1), duration);
            if (characterDirection) characterDirection.forward = GetAimRay().direction;
            if (isAuthority) attack = Overlap(Heavy ? "AshGlaiveHeavy" : "AshGlaive", Heavy ? 3.6f : 2f, Rot.Type(DamageSource.Primary, Heavy ? 2 : 0), Heavy ? 700f : 250f, Heavy ? 350f : 0f);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            float t = fixedAge / duration;
            if (!swung && t >= Begin)
            {
                swung = true;
                form.Slash(GetAimRay().direction, step, duration);
                form.Strike(GetAimRay().direction, true);
                Util.PlaySound(Heavy ? "Play_merc_m1_hard_swing" : "Play_merc_sword_swing", gameObject);
            }
            if (!isAuthority) return;
            if (attack != null && t >= Begin && t <= End)
            {
                struck.Clear();
                if (attack.Fire(struck))
                {
                    Util.PlaySound("Play_merc_sword_impact", gameObject);
                    if (form.Look) form.Look.OnHit();
                    // A small lift keeps an airborne knight level with what it is cutting.
                    if (characterMotor && !isGrounded) characterMotor.velocity.y = Mathf.Max(characterMotor.velocity.y, 5f);
                }
            }
            if (t < .45f && characterMotor && isGrounded && inputBank.moveVector != Vector3.zero) characterMotor.rootMotion += characterDirection.forward * (3f * GetDeltaTime());
            if (fixedAge >= duration) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => fixedAge < duration * .8f ? InterruptPriority.Skill : InterruptPriority.Any;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write((byte)step); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); step = r.ReadByte(); }
    }

    /// <summary>Holding the button draws the glaive back and takes aim. The primary button throws, letting go lowers it again at no cost.</summary>
    public class SoulAim : AshState
    {
        const float Draw = .24f;
        float held;
        bool wanted;

        public override void OnEnter()
        {
            base.OnEnter();
            PlayCrossfade("Gesture, Override", "BufferEmpty", .1f); PlayCrossfade("Gesture, Additive", "BufferEmpty", .1f);
            if (!form.Flying) Util.PlaySound("Play_huntress_R_snipe_readyBow", gameObject);
            form.TakeAim();
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            form.TakeAim();
            StartAimMode(.5f);
            held = form.Flying ? 0f : held + GetDeltaTime();
            if (!isAuthority) return;
            characterBody.isSprinting = false;
            bool player = characterBody.isPlayerControlled, ready = held >= Draw / attackSpeedStat;
            if (form.Flying)
            {
                wanted = false;
            }
            else
            {
                wanted |= player ? inputBank.skill1.justPressed && !form.CatchUsedPrimary : ready;
                if (form.knight[1].stock < 1) { if (held > .1f) outer.SetNextStateToMain(); return; }
                if (wanted && ready) { outer.SetNextState(new Soulpiercer()); return; }
            }
            // A quick press of both buttons still gets its throw.
            if (player && !inputBank.skill2.down && !wanted || !player && form.Flying) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Skill;
    }

    /// <summary>Soulpiercer: hurl the glaive through everything in line. The catch is handled by the form controller.</summary>
    public class Soulpiercer : AshState
    {
        const float Windup = .06f, Recover = .2f, Range = 70f;
        static readonly float[] power = { 6f, 7.2f, 8.4f, 8.4f * FormController.HeatedMultiplier };
        bool thrown;
        byte tier;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write(tier); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); tier = r.ReadByte(); }

        public override void OnEnter()
        {
            base.OnEnter();
            StartAimMode(1f);
            if (isAuthority) tier = (byte)form.chain;
            form.TakeAim();
            if (form.Look) form.Look.Release();
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            form.TakeAim();
            if (!thrown && fixedAge >= Windup) Throw();
            if (!isAuthority || fixedAge < Windup + Recover) return;
            if (characterBody.isPlayerControlled && inputBank.skill2.down) outer.SetNextState(new SoulAim()); else outer.SetNextStateToMain();
        }

        void Throw()
        {
            thrown = true;
            var aim = GetAimRay();
            Util.PlaySound("Play_merc_m1_hard_swing", gameObject);
            Util.PlaySound("Play_huntress_R_snipe_shoot", gameObject);
            Vector3 end = aim.GetPoint(Range);
            if (Physics.Raycast(aim, out var wall, Range, LayerIndex.world.mask, QueryTriggerInteraction.Ignore)) end = wall.point;
            Vector3 from = form.Look && form.Look.glaive ? form.Look.glaive.transform.position : characterBody.corePosition;
            if (isAuthority)
            {
                // The cooldown is only spent here, so taking aim and thinking better of it is free.
                form.knight[1].DeductStock(1);
                characterBody.OnSkillActivated(form.knight[1]);
                AddRecoil(-2f, -3f, -.5f, .5f);
                new BulletAttack
                {
                    owner = gameObject, weapon = gameObject, origin = aim.origin, aimVector = aim.direction, damage = damageStat * power[Mathf.Min(form.chain, power.Length - 1)], isCrit = crit, force = 150f,
                    procCoefficient = 1f, damageType = Rot.Type(DamageSource.Secondary, 3), radius = 1.1f, maxDistance = Range, falloffModel = BulletAttack.FalloffModel.None, smartCollision = true,
                    tracerEffectPrefab = Vfx.lance[Element], hitEffectPrefab = Vfx.spark[Element], muzzleName = "GroundLight3", filterCallback = BulletAttack.ignoreAlliesFilterCallback,
                    allowTrajectoryAimAssist = false, teamIndexOverride = teamComponent.teamIndex, stopperMask = LayerIndex.world.mask, minSpread = 0f, maxSpread = 0f
                }.Fire();
                if (characterMotor && !isGrounded) characterMotor.velocity.y = Mathf.Max(characterMotor.velocity.y, 6f);
            }
            // The glaive visibly turns around at most 45 m out, so it can be followed by eye.
            form.Gate(from, aim.direction, 1.45f);
            form.Volley(from, aim, end, tier);
            form.BeginFlight(from, from + Vector3.ClampMagnitude(end - from, 45f));
        }

        public override InterruptPriority GetMinimumInterruptPriority() => thrown ? InterruptPriority.Skill : InterruptPriority.PrioritySkill;
    }

    /// <summary>Gravebloom: drive the glaive into the ground and let the rot bloom.</summary>
    public class Gravebloom : AshState
    {
        public const float Radius = 10f;
        float windup, duration;
        bool struck;

        public override void OnEnter()
        {
            base.OnEnter();
            windup = .28f / attackSpeedStat; duration = .65f / attackSpeedStat;
            PlayCrossfade("FullBody, Override", "GroundLight3", "GroundLight.playbackRate", duration * 1.6f, .07f);
            if (form.Look) form.Look.OnSwing(4, duration, true);
            Util.PlaySound("Play_merc_m1_hard_swing", gameObject);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!struck && fixedAge >= windup)
            {
                struck = true;
                form.Bloom(3.6f);
                form.Sound(Voice.quake);
                form.Strike(GetAimRay().direction,true);
                Util.PlaySound("Play_acrid_m2_explode", gameObject);
                if (isAuthority)
                {
                    var at = characterBody.footPosition;
                    Vfx.Shockwave(at, Element, Radius);
                    Vfx.Spawn(Vfx.slam[Element], at, 2.6f); Vfx.Spawn(Vfx.burst[Element], at + Vector3.up * .4f, 2.2f);
                    ShakeEmitter.CreateSimpleShakeEmitter(at, new Wave { amplitude = .4f, frequency = 13f }, .16f, 18f, true);
                    Blast(at + Vector3.up, Radius, 3.5f, Rot.Type(DamageSource.Secondary, 4), 400f, Vector3.up * 600f);
                }
            }
            if (isAuthority && fixedAge >= duration) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => struck ? InterruptPriority.Skill : InterruptPriority.PrioritySkill;
    }

    /// <summary>Ashen Roll: a diving roll, invulnerable for nearly all of it. Jump out of it to carry its speed into the air.</summary>
    public class AshenRoll : AshState
    {
        const float Duration = .48f, Safe = .4f, JumpFrom = .16f;
        Vector3 direction;
        float speed;
        bool jump, leapt;

        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority) direction = inputBank.moveVector == Vector3.zero ? Flat(characterDirection.forward) : Flat(inputBank.moveVector);
            Invulnerable(Safe);
            form.Gate(characterBody.corePosition, GetAimRay().direction, 1.1f);
            if (form.Look) { form.Look.rollLength = Duration; form.Look.roll = Duration; }
            PlayAnimation("FullBody, Override", "BufferEmpty"); PlayAnimation("Gesture, Override", "BufferEmpty"); PlayAnimation("Gesture, Additive", "BufferEmpty");
            Util.PlaySound("Play_commando_shift", gameObject);
            Object.Destroy(Vfx.Streaks(transform, characterDirection ? characterDirection.targetTransform : null, Element, .22f), Duration + .3f);
            if (!isAuthority) return;
            var weapon = EntityStateMachine.FindByCustomName(gameObject, "Weapon");
            if (weapon && weapon.state is CoiledGlaive) weapon.SetNextStateToMain();
            form.StopGlide();
            speed = form.SprintSpeed;
            if (isGrounded) Vfx.Dust(characterBody.footPosition, 2f);
            // A low dive from the ground, a proper lift in the air.
            characterMotor.Motor.ForceUnground();
            characterMotor.velocity = new Vector3(0f, Mathf.Max(characterMotor.velocity.y, isGrounded ? 5f : 8f), 0f);
            characterDirection.forward = direction;
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority || leapt) return;
            form.Rush();
            if (inputBank.jump.justPressed) { jump = true; inputBank.jump.hasPressBeenClaimed = true; }
            // Quick off the mark, easing out into a run. The dive can be bent a little on the way.
            float t = Mathf.Clamp01(fixedAge / Duration), now = speed * Mathf.Lerp(3.3f, 1.6f, t * (2f - t));
            if (inputBank.moveVector != Vector3.zero) direction = Vector3.RotateTowards(direction, Flat(inputBank.moveVector), 2.5f * GetDeltaTime(), 0f);
            characterDirection.moveVector = direction;
            var v = direction * now; v.y = Mathf.Max(characterMotor.velocity.y, -12f);
            characterMotor.velocity = v;
            if (jump && fixedAge >= JumpFrom && characterMotor.jumpCount <= characterBody.maxJumpCount)
            {
                leapt = true; characterBody.isSprinting = true;
                outer.SetNextStateToMain();
                return;
            }
            if (fixedAge < Duration) return;
            characterBody.isSprinting = true;
            form.Glide(v, .3f);
            outer.SetNextStateToMain();
        }

        public override void OnExit()
        {
            if (form.Look) form.Look.roll = leapt ? Mathf.Min(form.Look.roll, .12f) : 0f;
            if (isAuthority && leapt) { characterMotor.Motor.ForceUnground(); characterMotor.velocity = form.LeapFrom(direction * speed * 3f, 2f); }
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Frozen;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write(direction); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); direction = r.ReadVector3(); }
    }

    /// <summary>Wraith Step: become smoke and pass through everything in the way.</summary>
    public class WraithStep : AshState
    {
        const float Duration = .24f, Distance = 18f;
        Vector3 direction;
        CharacterModel model;
        OverlapAttack attack;

        public override void OnEnter()
        {
            base.OnEnter();
            if (isAuthority) direction = GetAimRay().direction;
            Invulnerable(Duration + .1f);
            var t = GetModelTransform();
            form.Gate(characterBody.corePosition, GetAimRay().direction, 1.65f, true);
            Ghost.Leave(form.Look, Element);
            if (t && t.TryGetComponent(out model)) model.invisibilityCount++;
            Object.Destroy(Vfx.Trail(transform, Element, 2f, .3f).gameObject, Duration + .35f);
            Util.PlaySound("Play_merc_shift_start", gameObject);
            if (isAuthority) form.StopGlide();
            if (isAuthority) attack = Overlap("AshDash", 2f, Rot.Type(DamageSource.Utility, 2), 0f);
            characterBody.fakeActorCounter++;
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!isAuthority) return;
            characterMotor.Motor.ForceUnground();
            characterMotor.velocity = Vector3.zero;
            characterMotor.rootMotion += direction * (Distance / Duration * GetDeltaTime());
            characterDirection.forward = direction;
            form.Rush();
            attack.Fire();
            if (fixedAge >= Duration) outer.SetNextStateToMain();
        }

        public override void OnExit()
        {
            if (model) model.invisibilityCount--;
            characterBody.fakeActorCounter--;
            // Leaving the smoke at a run instead of standing still.
            if (isAuthority) { characterMotor.velocity = direction * (form.SprintSpeed * 1.6f); form.Glide(characterMotor.velocity, .3f); }
            if (form.Look) form.Look.Lunge();
            form.Gate(characterBody.corePosition, GetAimRay().direction, 1.45f);
            Vfx.Place(Vfx.blink[Element], characterBody.corePosition, Quaternion.identity, .7f);
            Util.PlaySound("Play_merc_shift_end", gameObject);
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Frozen;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write(direction); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); direction = r.ReadVector3(); }
    }
}
