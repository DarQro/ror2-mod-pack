using EntityStates;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Networking;

namespace Ashmane.States
{
    /// <summary>Rend: left paw, right paw, bite.</summary>
    public class Rend : AshState, SteppedSkillDef.IStepSetter
    {
        int step;
        float duration;
        bool swung;
        OverlapAttack attack;
        bool Bite => step == 2;
        void SteppedSkillDef.IStepSetter.SetStep(int i) { step = i; }

        public override void OnEnter()
        {
            base.OnEnter();
            duration = (Bite ? .65f : .45f) / attackSpeedStat;
            StartAimMode();
            characterDirection.forward = GetAimRay().direction;
            if (form.Beast)
            {
                var aim = GetAimRay().direction;
                form.Beast.Play(Bite ? "bite" : step == 0 ? "swipe_l" : "swipe_r", duration * 1.05f);
                if (!Bite) form.Beast.Claws(step == 0 ? -1 : 1, duration, -Mathf.Asin(Mathf.Clamp(aim.y, -1f, 1f)) * Mathf.Rad2Deg, Element);
            }
            if (isAuthority) attack = Overlap(Bite ? "AshBite" : "AshRend", Bite ? 2.3f : 1.35f, Rot.Type(DamageSource.Primary, Bite ? 2 : 0), Bite ? 400f : 150f);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            float t = fixedAge / duration;
            if (!swung && t >= .24f)
            {
                swung = true;
                form.Strike(GetAimRay().direction,false);
                Util.PlaySound(Bite ? "Play_acrid_m2_bite_shoot" : "Play_acrid_m1_slash", gameObject);
                var aim = GetAimRay().direction;
                if (Bite) form.Gate(Mouth(aim), aim, 1f, true);
                else form.Slash(aim, step, duration);
                if (Bite && form.Beast) form.Beast.Bare(Vfx.Bite(Element, Mouth(aim), Util.QuaternionSafeLookRotation(aim), 1f, BeastAnimator.CloseTime(duration * 1.05f), duration * .7f, transform));
            }
            if (!isAuthority) return;
            if (t >= .24f && t <= .6f && attack.Fire())
            {
                Util.PlaySound(Bite ? "Play_acrid_m2_bite_hit" : "Play_acrid_m1_hit", gameObject);
                if (!isGrounded) characterMotor.velocity.y = Mathf.Max(characterMotor.velocity.y, 4f);
            }
            // The whole body goes with the blow.
            if (t > .1f && t < .5f && inputBank.moveVector != Vector3.zero) characterMotor.rootMotion += Flat(GetAimRay().direction) * ((Bite ? 7f : 4f) * GetDeltaTime());
            if (fixedAge >= duration) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => fixedAge < duration * .8f ? InterruptPriority.Skill : InterruptPriority.Any;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write((byte)step); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); step = r.ReadByte(); }
    }

    /// <summary>Devour: one great bite that swallows every stack of affliction on what it hits.</summary>
    public class Devour : AshState
    {
        float duration;
        bool bitten, fed;
        OverlapAttack attack;

        public override void OnEnter()
        {
            base.OnEnter();
            duration = .6f / attackSpeedStat;
            StartAimMode();
            characterDirection.forward = GetAimRay().direction;
            if (form.Beast) form.Beast.Play("bite", duration, true);
            Util.PlaySound("Play_acrid_R_devour_lunge", gameObject);
            if (!isAuthority) return;
            var type = Rot.Type(DamageSource.Secondary, 0);
            R2API.DamageAPI.AddModdedDamageType(ref type, Rot.devour);
            attack = Overlap("AshBite", 3.5f, type, 500f);
            var aim = GetAimRay().direction;
            characterMotor.Motor.ForceUnground();
            characterMotor.velocity = aim * (moveSpeedStat * 1.7f) + Vector3.up * 3.5f;
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            float t = fixedAge / duration;
            if (!bitten && t >= .3f)
            {
                bitten = true;
                form.Sound(Voice.snarl);
                form.Strike(GetAimRay().direction,false);
                form.Gate(Mouth(GetAimRay().direction), GetAimRay().direction, 1.65f, true);
                Util.PlaySound("Play_acrid_R_devour_attack", gameObject);
                var aim = GetAimRay().direction;
                if (form.Beast) form.Beast.Bare(Vfx.Bite(Element, Mouth(aim), Util.QuaternionSafeLookRotation(aim), 1.35f, BeastAnimator.CloseTime(duration), duration * .65f, transform));
                if (form.Look) form.Look.Flare(.35f);
            }
            // Only the owner's bite does harm. Everyone else looks for something in front of the jaws, for the show of it.
            if (!isAuthority) { if (!fed && t >= .3f && t <= .7f && ItemEffects.AnyEnemyNear(Mouth(GetAimRay().direction), 2f, teamComponent.teamIndex)) Feed(); return; }
            if (t >= .3f && t <= .7f && attack.Fire()) { Util.PlaySound("Play_acrid_R_devour_hit", gameObject); Feed(); }
            if (fixedAge >= duration) outer.SetNextStateToMain();
        }

        void Feed()
        {
            if (fed) return;
            fed = true;
            if (!form.Beast) return;
            form.Beast.Wrench();
            Vfx.Inhale(form.Beast.Bone("head"), Element);
        }

        public override InterruptPriority GetMinimumInterruptPriority() => fixedAge < duration * .6f ? InterruptPriority.PrioritySkill : InterruptPriority.Any;
    }

    /// <summary>Howl: strike nearby enemies with a roar, spread affliction, and work yourself into a frenzy.</summary>
    public class Howl : AshState
    {
        public const float Radius = 20f, BuffTime = 6f;
        float duration;
        bool howled;

        public override void OnEnter()
        {
            base.OnEnter();
            duration = .6f / attackSpeedStat;
            if (form.Beast) form.Beast.Play("roar", duration * 1.2f);
            Util.PlaySound("Play_bison_charge_attack_tell", gameObject);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (!howled && fixedAge >= duration * .4f) Voice();
            if (isAuthority && fixedAge >= duration) outer.SetNextStateToMain();
        }
        void Voice()
        {
            howled = true;
            form.Sound(Ashmane.Voice.roar);
            form.Strike(GetAimRay().direction,false);
            form.Bloom(2.8f);
            form.Gate(Mouth(GetAimRay().direction), GetAimRay().direction, 2.1f);
            Util.PlaySound("Play_acrid_R_shoot", gameObject);
            if (form.Look) form.Look.Flare(.65f);
            if (NetworkServer.active)
            {
                var at = characterBody.corePosition;
                Vfx.Shockwave(characterBody.footPosition, Element, Radius);
                Vfx.Spawn(Vfx.burst[Element], at, 2.8f);
                characterBody.AddTimedBuff(Buffs.howl, BuffTime);
                if (!isAuthority) crit = RollCrit();
                Blast(at, Radius, 2f, Rot.Type(DamageSource.Secondary, 0), 0f, proc: .5f);
                foreach (var e in ItemEffects.EnemiesNear(at, Radius, teamComponent.teamIndex)) Rot.Afflict(characterBody, e, 2);
            }
        }

        // The server can hear that a client's howl is over a little before its own copy got to the point of it.
        public override void OnExit()
        {
            if (!howled && NetworkServer.active && !isAuthority && healthComponent.alive && fixedAge >= duration * .2f) Voice();
            base.OnExit();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => howled ? InterruptPriority.Skill : InterruptPriority.PrioritySkill;
    }

    /// <summary>Pounce: an aimed leap that keeps its speed, crashes down on whatever it meets and springs off again.</summary>
    public class Pounce : BaseCharacterMain
    {
        const float Radius = 8f, Turn = 150f, Fall = 26f, JumpMemory = .2f;
        FormController form;
        float control, jumpAt = -9f, stuck, fall;
        bool impact, crit, done;
        Vector3 leave; float glide;
        GameObject trail;

        public override void OnEnter()
        {
            base.OnEnter();
            form = GetComponent<FormController>();
            // The motor's own air control pulls a leap back down to running speed, so the steering is done here instead.
            control = characterMotor.airControl; characterMotor.airControl = 0f;
            if (form.Beast) { form.Beast.airborne = true; form.Beast.Stop(); }
            Util.PlaySound("Play_acrid_shift_jump", gameObject);
            form.Bloom(1.45f);
            form.pouncing = true;
            trail = Vfx.Streaks(transform, characterDirection ? characterDirection.targetTransform : null, form.Element, .3f);
            if (NetworkServer.active) characterBody.AddTimedBuff(JunkContent.Buffs.IgnoreFallDamage, .25f, 1);
            if (!isAuthority) return;
            crit = RollCrit();
            form.StopGlide();
            float speed = form.SprintSpeed;
            characterBody.isSprinting = true;
            var aim = GetAimRay().direction;
            if (isGrounded) Vfx.Dust(characterBody.footPosition, 3f);
            // A held reset follows the next visible enemy in the aim cone.
            if (Time.fixedTime-form.lastReset<.55f && !inputBank.skill3.justPressed)
            {
                float best=.55f;
                foreach (var enemy in ItemEffects.EnemiesNear(characterBody.corePosition,24,teamComponent.teamIndex))
                {
                    var delta=enemy.corePosition-characterBody.corePosition;
                    float score=Vector3.Dot(delta.normalized,GetAimRay().direction)-delta.magnitude*.007f;
                    if (score<=best || Physics.Linecast(characterBody.corePosition,enemy.corePosition,LayerIndex.world.mask)) continue;
                    best=score;
                    aim=delta.normalized;
                }
            }
            // From the air you can dive straight at something below; from the ground it is always a leap.
            bool dive = !isGrounded && aim.y < -.25f;
            if (!dive) aim.y = Mathf.Max(aim.y, .05f);
            characterMotor.Motor.ForceUnground();
            characterMotor.velocity = aim.normalized * (speed * 2.35f) + (dive ? Vector3.zero : Vector3.up * 9f);
            characterDirection.moveVector = aim;
            characterMotor.onMovementHit += Hit;
        }

        // Bodies end the leap. Walls and slopes are only slid along.
        void Hit(ref CharacterMotor.MovementHitInfo info) { if (info.hitCollider && (info.hitCollider.GetComponent<HurtBox>() || info.hitCollider.GetComponentInParent<CharacterBody>())) impact = true; }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (NetworkServer.active) characterBody.AddTimedBuff(JunkContent.Buffs.IgnoreFallDamage, .25f, 1);
            if (!isAuthority || done) return;
            form.Rush();
            if (inputBank.jump.justPressed) { jumpAt = fixedAge; inputBank.jump.hasPressBeenClaimed = true; }
            float dt = GetDeltaTime();
            var v = characterMotor.velocity; var flat = new Vector3(v.x, 0f, v.z);
            characterMotor.moveDirection = inputBank.moveVector;
            if (inputBank.moveVector != Vector3.zero && flat != Vector3.zero) flat = Vector3.RotateTowards(flat, Flat(inputBank.moveVector) * flat.magnitude, Turn * Mathf.Deg2Rad * dt, 0f);
            if (v.y < 0f) v.y -= Fall * dt;
            characterMotor.velocity = new Vector3(flat.x, v.y, flat.z);
            if (flat != Vector3.zero) characterDirection.moveVector = flat;
            // The collision has already turned the speed round by the time the landing is noticed, so the fall is remembered from before.
            if (form.plunge && v.y > -38f) characterMotor.velocity = flat*.48f + Vector3.down*42f;
            if (v.y < 0f && !impact && !isGrounded) fall = -v.y;
            stuck = v.sqrMagnitude < 9f ? stuck + dt : 0f;
            if (fixedAge > .12f && (impact || isGrounded || stuck > .2f)) Land(flat);
            else if (fixedAge > 6f) { done = true; leave = v; outer.SetNextStateToMain(); }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.normalized; }

        void Land(Vector3 flat)
        {
            done = true;
            var at = characterBody.footPosition;
            if (form.plunge)
            {
                form.Bloom(4.5f);
                Vfx.Spawn(Vfx.burst[form.Element],at,4.4f);
            }
            Vfx.Shockwave(at, form.Element, Radius);
            Vfx.Spawn(Vfx.slam[form.Element], at, 1.5f); Vfx.Spawn(Vfx.burst[form.Element], at, Radius * .25f);
            ShakeEmitter.CreateSimpleShakeEmitter(at, new Wave { amplitude = .45f, frequency = 12f }, .18f, 20f, true);
            var type = Rot.Type(DamageSource.Utility, 2, DamageType.Stun1s);
            R2API.DamageAPI.AddModdedDamageType(ref type, HuntEvent.pounce);
            var r = new BlastAttack
            {
                attacker = gameObject, inflictor = gameObject, teamIndex = teamComponent.teamIndex, attackerFiltering = AttackerFiltering.NeverHitSelf, position = at + Vector3.up * .5f, radius = Radius,
                falloffModel = BlastAttack.FalloffModel.None, baseDamage = damageStat * (form.plunge ? 5.6f : 3.2f), baseForce = 900f, bonusForce = Vector3.up * 500f, crit = crit, procCoefficient = 1f,
                damageType = type, impactEffect = EffectCatalog.FindEffectIndexFromPrefab(Vfx.spark[form.Element])
            }.Fire();
            if (r.hitCount > 0 && form.beast[2]) form.beast[2].RunRecharge(Mathf.Min(r.hitCount, 3));
            bool jump = fixedAge - jumpAt < JumpMemory, spring = impact && !isGrounded;
            // Springing off an enemy gives the jumps back. A jump pressed just before landing carries the speed with it.
            if (spring) { characterMotor.jumpCount = 0; leave = flat * .5f + Vector3.up * 14f; }
            else if (jump) leave = form.LeapFrom(flat, 1.9f);
            else { leave = Vector3.ClampMagnitude(flat, form.SprintSpeed * 2.2f); glide = .35f; }
            outer.SetNextState(new PounceEnd { ending = spring ? PounceEnd.Ending.Spring : jump ? PounceEnd.Ending.Leap : PounceEnd.Ending.Ground, fall = fall });
        }

        public override void OnExit()
        {
            if (isAuthority) characterMotor.onMovementHit -= Hit;
            form.pouncing = form.plunge = false;
            characterMotor.airControl = control;
            if (form.Beast) form.Beast.airborne = false;
            if (trail) { trail.transform.SetParent(null, true); Object.Destroy(trail, .4f); }
            if (isAuthority && done)
            {
                if (leave.y > 1f) characterMotor.Motor.ForceUnground();
                characterMotor.velocity = leave;
                if (glide > 0f) form.Glide(leave, glide);
            }
            base.OnExit();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    /// <summary>The first moment after a pounce. The player is already back in control; it exists so that every machine knows how the leap ended. A leap that is cut short never gets here.</summary>
    public class PounceEnd : GenericCharacterMain
    {
        public enum Ending : byte { Ground, Spring, Leap }
        public Ending ending; public float fall;

        public override void OnEnter()
        {
            base.OnEnter();
            Util.PlaySound("Play_acrid_shift_land", gameObject);
            if (!TryGetComponent(out FormController form)) return;
            form.Sound(Voice.quake);
            form.Bloom(ending == Ending.Ground ? 3f : 1.6f, ending == Ending.Spring);
            if (form.IsBeast && form.Beast) form.Beast.EndPounce(ending, fall);
            if (form.Look && ending == Ending.Ground) form.Look.Flare(.22f);
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (isAuthority && fixedAge >= .08f) outer.SetNextStateToMain();
        }

        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.Any;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write((byte)ending); w.Write((byte)Mathf.Clamp(fall * 4f, 0f, 255f)); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); ending = (Ending)r.ReadByte(); fall = r.ReadByte() / 4f; }
    }

    /// <summary>Both shapeshifts. The form changes on every machine as the state begins; the server also records it in a buff.</summary>
    public abstract class Shift : AshState
    {
        const float Duration = .28f;
        public const float BurstCooldown = 5f;
        protected abstract bool ToBeast { get; }
        bool awaken;
        public override void OnSerialize(NetworkWriter w) { base.OnSerialize(w); w.Write(awaken); }
        public override void OnDeserialize(NetworkReader r) { base.OnDeserialize(r); awaken = r.ReadBoolean(); }

        public override void OnEnter()
        {
            base.OnEnter();
            PlayAnimation("FullBody, Override", "BufferEmpty"); PlayAnimation("Gesture, Override", "BufferEmpty"); PlayAnimation("Gesture, Additive", "BufferEmpty");
            if (isAuthority) awaken = form.fury >= 100;
            form.SetForm(ToBeast);
            form.Bloom(2.25f, !ToBeast);
            if (form.Look) form.Look.ShiftSweeps(ToBeast);
            Util.PlaySound(ToBeast ? "Play_acrid_R_shoot" : "Play_merc_m2_uppercut", gameObject);
            if (ToBeast) { if (form.Beast) form.Beast.Play("shift", .38f); }
            else Swing("GroundLight3", .52f, true);
            form.TransformAttack(ToBeast, awaken, GetAimRay().direction);

            if (NetworkServer.active)
            {
                if (ToBeast) { if (!characterBody.HasBuff(Buffs.beast)) characterBody.AddBuff(Buffs.beast); }
                else if (characterBody.HasBuff(Buffs.beast)) characterBody.RemoveBuff(Buffs.beast);

                if (!characterBody.HasBuff(Buffs.shiftBurstCooldown))
                {
                    characterBody.AddTimedBuff(Buffs.shiftBurstCooldown, BurstCooldown);
                    if (!ToBeast) healthComponent.AddBarrier(healthComponent.fullCombinedHealth * .08f);
                    if (!isAuthority) crit = RollCrit();
                    float radius = ToBeast ? 8f : 7f;
                    Vfx.Shockwave(characterBody.footPosition, Element, radius);
                    Vfx.Spawn(Vfx.burst[Element], characterBody.corePosition, 2.25f);
                    Blast(characterBody.corePosition, radius, ToBeast ? 3f : 2.5f, Rot.Type(DamageSource.Special, ToBeast ? 2 : 1), 600f);
                }
            }
        }

        public override void FixedUpdate()
        {
            base.FixedUpdate();
            if (isAuthority && fixedAge >= Duration) outer.SetNextStateToMain();
        }
        public override InterruptPriority GetMinimumInterruptPriority() => InterruptPriority.PrioritySkill;
    }

    public class BeastShift : Shift { protected override bool ToBeast => true; }
    public class KnightShift : Shift { protected override bool ToBeast => false; }
}
