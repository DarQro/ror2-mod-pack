using System.Collections.Generic;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Ashmane
{
    /// <summary>Cinder Rot (a damage over time that is allowed to kill) and Frostbite, its frost counterpart.</summary>
    internal static class Rot
    {
        public const float Duration = 4f, Interval = .5f, PerStack = 1.2f, DevourPerStack = 1f;
        public const int ShatterAt = 6;
        public const float ShatterDamage = 3.6f, ShatterRadius = 6f, FrostDuration = 6f;

        public static DotController.DotIndex cinder;
        /// <summary>Damage types carried by an attack: apply 1, 2, 3 or 4 stacks, or devour what is there.</summary>
        public static DamageAPI.ModdedDamageType[] apply = new DamageAPI.ModdedDamageType[4];
        public static DamageAPI.ModdedDamageType devour;

        public static void Init()
        {
            for (int i = 0; i < apply.Length; i++) apply[i] = DamageAPI.ReserveDamageType();
            devour = DamageAPI.ReserveDamageType();
            cinder = DotAPI.RegisterDotDef(Interval, PerStack * Interval / Duration, DamageColorIndex.Item, Buffs.rot);
            GlobalEventManager.onServerDamageDealt += OnHit;
        }

        public static DamageTypeCombo Type(DamageSource source, int stacks, DamageType type = DamageType.Generic)
        {
            var t = new DamageTypeCombo(type, DamageTypeExtended.Generic, source);
            if (stacks > 0) t.AddModdedDamageType(apply[Mathf.Min(stacks, apply.Length) - 1]);
            return t;
        }

        static void OnHit(DamageReport r)
        {
            if (!NetworkServer.active || !r.victimBody || !r.attackerBody || r.damageInfo.rejected || r.victim == r.attackerBody.healthComponent) return;
            var info = r.damageInfo;
            if (info.HasModdedDamageType(devour))
            {
                // Only a bite that landed swallows anything. A killing bite leaves the stacks, so effects on afflicted deaths still see them.
                if (Worth(r.victimBody) > 0f) HuntEvent.Send(r, HuntEvent.Feed);
                if (r.victim.alive) Consume(r.victimBody);
                if (!r.attackerBody.TryGetComponent(out FormController f) || Time.fixedTime - f.fedAt > .25f)
                {
                    if (f) f.fedAt = Time.fixedTime;
                    r.attackerBody.healthComponent.HealFraction(.08f, default);
                }
                if (!r.victim.alive && r.attackerBody.skillLocator) r.attackerBody.skillLocator.DeductCooldownFromAllSkillsServer(2f);
            }
            if (!r.victim.alive) return;
            for (int i = apply.Length - 1; i >= 0; i--)
                if (info.HasModdedDamageType(apply[i])) { Afflict(r.attackerBody, r.victimBody, i + 1, info.inflictedHurtbox); break; }
        }

        /// <summary>Applies the affliction the attacker has chosen as passive; anyone else applies Cinder Rot.</summary>
        public static void Afflict(CharacterBody attacker, CharacterBody victim, int stacks, HurtBox box = null)
        {
            if (attacker.TryGetComponent(out FormController f) && f.Element == 1) Frostbite(attacker, victim, stacks);
            else Cinder(attacker, victim, stacks, box);
        }

        public static void Cinder(CharacterBody attacker, CharacterBody victim, int stacks, HurtBox box = null)
        {
            if (!attacker || !victim || !victim.healthComponent || !victim.healthComponent.alive) return;
            for (int i = 0; i < stacks; i++)
            {
                var d = new InflictDotInfo { attackerObject = attacker.gameObject, victimObject = victim.gameObject, dotIndex = cinder, duration = Duration, damageMultiplier = 1f, hitHurtBox = box };
                DotController.InflictDot(ref d);
            }
        }

        static void Frostbite(CharacterBody attacker, CharacterBody victim, int stacks)
        {
            int total = victim.GetBuffCount(Buffs.frost) + stacks;
            victim.ClearTimedBuffs(Buffs.frost);
            if (total < ShatterAt)
            {
                for (int i = 0; i < total; i++) victim.AddTimedBuff(Buffs.frost, FrostDuration);
                return;
            }
            for (int i = 0; i < Mathf.Min(total - ShatterAt, ShatterAt - 1); i++) victim.AddTimedBuff(Buffs.frost, FrostDuration);
            var at = victim.corePosition;
            Vfx.Spawn(Vfx.shatter, at, 3f);
            Vfx.Spawn(Vfx.burst[1], at, ShatterRadius);
            // Delayed a moment so that one hit never re-enters the damage code of the same enemy.
            Keeper.Later(.05f, () =>
            {
                if (!attacker) return;
                if (victim && victim.healthComponent && victim.healthComponent.alive && !victim.isChampion && victim.TryGetComponent(out SetStateOnHurt s) && s.canBeFrozen) s.SetFrozen(1.5f);
                new BlastAttack
                {
                    attacker = attacker.gameObject, inflictor = attacker.gameObject, teamIndex = attacker.teamComponent.teamIndex, attackerFiltering = AttackerFiltering.NeverHitSelf,
                    position = at, radius = ShatterRadius, falloffModel = BlastAttack.FalloffModel.None, baseDamage = attacker.damage * ShatterDamage, crit = attacker.RollCrit(),
                    procCoefficient = .15f, damageColorIndex = DamageColorIndex.Item, damageType = DamageType.Generic, baseForce = 200f
                }.Fire();
            });
        }

        static readonly List<DotController.DotStack> none = new List<DotController.DotStack>();
        static List<DotController.DotStack> Stacks(CharacterBody b)
        {
            var c = b ? DotController.FindDotController(b.gameObject) : null;
            return c ? c.dotStackList : none;
        }

        /// <summary>True for any damage over time, and for Frostbite.</summary>
        public static bool Afflicted(CharacterBody b) => b && (Stacks(b).Count > 0 || b.HasBuff(Buffs.frost) || b.HasBuff(Buffs.rot));

        /// <summary>Damage every damage over time on this body would still deal.</summary>
        public static float Remaining(CharacterBody b)
        {
            float sum = 0f;
            foreach (var s in Stacks(b))
                if (s.dotDef != null && s.dotDef.interval > 0f) sum += s.damage * Mathf.Ceil(Mathf.Max(s.timer, 0f) / s.dotDef.interval - .001f);
            return sum;
        }

        /// <summary>Halves the time every damage over time on this body has left.</summary>
        public static void Halve(CharacterBody b) { foreach (var s in Stacks(b)) s.timer *= .5f; }

        /// <summary>The bonus damage coefficient of all devourable stacks on a body.</summary>
        public static float Worth(CharacterBody b)
        {
            int n = b.GetBuffCount(Buffs.frost);
            foreach (var s in Stacks(b)) if (s.dotIndex == cinder) n++;
            return n * DevourPerStack;
        }

        static void Consume(CharacterBody b)
        {
            if (b.HasBuff(Buffs.frost)) b.ClearTimedBuffs(Buffs.frost);
            var c = DotController.FindDotController(b.gameObject);
            if (c)
                for (int i = c.dotStackList.Count - 1; i >= 0; i--)
                    if (c.dotStackList[i].dotIndex == cinder) c.RemoveDotStackAtServer(i);
        }

        public struct Copy { public GameObject attacker; public DotController.DotIndex index; public float timer, multiplier; }

        public static List<Copy> CopyStacks(CharacterBody b, int limit)
        {
            var found = new List<Copy>();
            foreach (var s in Stacks(b))
            {
                if (found.Count >= limit) break;
                if (!s.attackerObject || s.timer <= 0f || s.dotDef == null || !s.attackerObject.TryGetComponent(out CharacterBody a)) continue;
                float unit = Mathf.Max(a.damage * s.dotDef.damageCoefficient, .01f);
                found.Add(new Copy { attacker = s.attackerObject, index = s.dotIndex, timer = s.timer, multiplier = s.dotIndex == DotController.DotIndex.Poison ? 1f : s.damage / unit });
            }
            return found;
        }
    }

    /// <summary>Embers or rime clinging to an afflicted body. Purely visual, runs on every machine.</summary>
    internal class AfflictionVisual : MonoBehaviour
    {
        CharacterBody body;
        readonly ParticleSystem[] fx = new ParticleSystem[2];
        float timer, idle;

        public static void Ensure(CharacterBody b)
        {
            if (b && !b.GetComponent<AfflictionVisual>()) b.gameObject.AddComponent<AfflictionVisual>().body = b;
        }

        void Update()
        {
            if ((timer -= Time.deltaTime) > 0f) return;
            timer = .15f;
            if (!body) { Destroy(this); return; }
            bool any = false;
            for (int i = 0; i < 2; i++)
            {
                int n = body.healthComponent && body.healthComponent.alive ? body.GetBuffCount(i == 0 ? Buffs.rot : Buffs.frost) : 0;
                any |= n > 0;
                if (n > 0 && !fx[i])
                {
                    float r = Mathf.Clamp(body.bestFitRadius, .5f, 6f);
                    fx[i] = Vfx.Flame(body.coreTransform ? body.coreTransform : body.transform, i, .45f + r * .25f, 1f, r * .55f);
                }
                if (fx[i]) { var e = fx[i].emission; e.rateOverTime = n > 0 ? Mathf.Min(6f + 5f * n, 45f) : 0f; }
            }
            idle = any ? 0f : idle + .15f;
            if (idle > 1f) Destroy(this);
        }

        void OnDestroy() { foreach (var p in fx) if (p) Destroy(p.gameObject); }
    }
}
