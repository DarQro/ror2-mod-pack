using System;
using System.Collections.Generic;
using HarmonyLib;
using R2API;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace Ashmane
{
    internal static class ItemEffects
    {
        public static int Count(CharacterBody b, ItemDef d) => b && b.inventory && d ? b.inventory.GetItemCountEffective(d) : 0;

        public static void Init()
        {
            RecalculateStatsAPI.GetStatCoefficients += Stats;
            GlobalEventManager.onServerDamageDealt += OnHit;
            GlobalEventManager.onDeathProcServer += OnKill;
            CharacterBody.onBodyStartGlobal += b => { if (NetworkServer.active) b.onSkillActivatedServer += s => OnSkill(b, s); };
        }

        static void Stats(CharacterBody b, RecalculateStatsAPI.StatHookEventArgs a)
        {
            int n;
            if (b.TryGetComponent(out FormController f))
            {
                if (f.IsBeast) { a.moveSpeedMultAdd += .2f; a.jumpCountAdd += 1; }
                else a.armorAdd += 15f;
            }
            if (b.HasBuff(Buffs.howl)) { a.attackSpeedMultAdd += .3f; a.moveSpeedMultAdd += .15f; }
            if ((n = b.GetBuffCount(Buffs.frost)) > 0) a.moveSpeedReductionMultAdd += .08f * n;
            if (n > 0 || b.HasBuff(Buffs.rot)) AfflictionVisual.Ensure(b);
            if (b.HasBuff(Buffs.prowl) && (n = Count(b, Items.anklet)) > 0) { a.damageMultAdd += .15f * n; a.moveSpeedMultAdd += .1f; }
            if (b.HasBuff(Buffs.oath) && (n = Count(b, Items.covenant)) > 0) { a.damageMultAdd += .25f + .2f * (n - 1); a.moveSpeedMultAdd += .2f; }
            if ((n = Count(b, Items.stew)) > 0) { a.attackSpeedMultAdd += .1f * n; a.moveSpeedMultAdd += .1f * n; a.healthMultAdd += .1f * n; }
        }

        /// <summary>Runs on the server before any damage is worked out.</summary>
        public static void ModifyDamage(HealthComponent victim, DamageInfo info, out float baseDamage)
        {
            baseDamage = info.damage;
            if (!info.attacker || !info.attacker.TryGetComponent(out CharacterBody a) || a == victim.body || info.damage <= 0f) return;
            // The second half of a delayed hit was already multiplied when it first landed.
            if (info.delayedDamageSecondHalf) return;
            int n;
            if (info.HasModdedDamageType(Rot.devour))
            {
                info.damage += a.damage * Rot.Worth(victim.body);
                if (!victim.body.isBoss && victim.combinedHealthFraction <= .15f)
                {
                    info.damageType |= DamageType.BypassArmor | DamageType.BypassBlock;
                    info.damage = Mathf.Max(info.damage, victim.combinedHealth + victim.barrier + 1f);
                }
            }
            baseDamage = info.damage;
            if (!a.inventory) return;
            bool dot = info.dotIndex != DotController.DotIndex.None;
            if (dot)
            {
                if ((n = Count(a, Items.fang)) > 0) info.damage *= 1f + .5f * n;
                if ((n = Count(a, Items.devoured)) > 0) info.damage *= 1f + .2f * n;
            }
            else if ((n = Count(a, Items.shackle)) > 0 && BackstabManager.IsBackstab(info.position - a.corePosition, victim.body)) info.damage *= 1f + .25f * n;
            if ((n = Count(a, Items.sigil)) > 0 && a.healthComponent) info.damage *= 1f + .8f * n * Mathf.Clamp01(1f - a.healthComponent.combinedHealthFraction);
        }

        /// <summary>The share of maximum health a Hollow Sigil lets you be healed to.</summary>
        public static float HealCap(int sigils) => sigils <= 0 ? 1f : .6f * Mathf.Pow(.85f, sigils - 1);

        static void OnHit(DamageReport r)
        {
            var b = r.attackerBody;
            if (!NetworkServer.active || !b || !r.victimBody || r.damageInfo.rejected || r.victimBody == b) return;
            int n;
            if (r.damageInfo.dotIndex != DotController.DotIndex.None)
            {
                if ((n = Count(b, Items.devoured)) > 0 && b.healthComponent.alive) Keeper.Feed(b, .003f * n, .04f + .03f * (n - 1));
                return;
            }
            float proc = r.damageInfo.procCoefficient;
            if (proc <= 0f || !b.master || r.victimTeamIndex == r.attackerTeamIndex || !r.victim.alive) return;
            if (b.HasBuff(Buffs.brand) && r.damageInfo.procChainMask.mask == 0 && Util.CheckRoll(100f * proc, 0f)) Rot.Cinder(b, r.victimBody, 1, r.damageInfo.inflictedHurtbox);
            if ((n = Count(b, Items.resin)) > 0 && Util.CheckRoll(10f * n * proc, b.master)) Rot.Cinder(b, r.victimBody, 2, r.damageInfo.inflictedHurtbox);
            if ((n = Count(b, Items.tar)) > 0 && Util.CheckRoll(10f * proc, b.master))
            {
                var victim = r.victimBody; var at = r.damageInfo.position; float most = b.damage * (3f + 2f * (n - 1)); var mask = r.damageInfo.procChainMask;
                // Delayed a moment so that a killing rupture never re-enters the damage code of the same enemy.
                Keeper.Later(.05f, () =>
                {
                    if (!b || !victim || !victim.healthComponent || !victim.healthComponent.alive) return;
                    float left = Mathf.Min(Rot.Remaining(victim), most);
                    if (left < 1f) return;
                    Rot.Halve(victim);
                    Vfx.Spawn(Vfx.voidBurst, at, 3f);
                    victim.healthComponent.TakeDamage(new DamageInfo
                    {
                        damage = left, attacker = b.gameObject, inflictor = b.gameObject, position = at, crit = false, procCoefficient = 0f,
                        procChainMask = mask, damageColorIndex = DamageColorIndex.Void, damageType = DamageType.Generic
                    });
                });
            }
        }

        static void OnKill(DamageReport r)
        {
            var b = r.attackerBody; var v = r.victimBody;
            if (!NetworkServer.active || !b || !b.inventory || !v) return;
            int fire = Count(b, Items.pyre), dark = Count(b, Items.abyss);
            // The last tick of a stack is dealt after the stack is gone, so a death by damage over time counts by itself.
            if (fire <= 0 && dark <= 0 || !Rot.Afflicted(v) && r.damageInfo.dotIndex == DotController.DotIndex.None) return;
            Vector3 at = v.corePosition; var team = b.teamComponent.teamIndex; float damage = b.damage; bool crit = b.RollCrit();
            if (fire > 0) Keeper.Later(.15f, () =>
            {
                Vfx.Spawn(Vfx.burst[0], at, 12f); Vfx.Spawn(Vfx.slam[0], at, 1.5f);
                if (!b) return;
                new BlastAttack
                {
                    attacker = b.gameObject, inflictor = b.gameObject, teamIndex = team, attackerFiltering = AttackerFiltering.NeverHitSelf, position = at, radius = 12f, falloffModel = BlastAttack.FalloffModel.None,
                    baseDamage = damage * (4f + 3f * (fire - 1)), crit = crit, procCoefficient = 0f, damageColorIndex = DamageColorIndex.Item, damageType = DamageType.Generic, baseForce = 500f
                }.Fire();
                foreach (var e in EnemiesNear(at, 12f, team)) Rot.Cinder(b, e, 3 + 2 * (fire - 1));
            });
            if (dark > 0)
            {
                var stacks = Rot.CopyStacks(v, 10);
                Keeper.Later(.1f, () =>
                {
                    Vfx.Spawn(Vfx.voidBurst, at, 10f);
                    var near = EnemiesNear(at, 20f, team);
                    near.Sort((x, y) => (x.corePosition - at).sqrMagnitude.CompareTo((y.corePosition - at).sqrMagnitude));
                    for (int i = 0; i < near.Count; i++)
                    {
                        var e = near[i];
                        float mass = e.characterMotor ? e.characterMotor.mass : e.rigidbody ? e.rigidbody.mass : 0f;
                        if (!e.isChampion && mass > 0f) e.healthComponent.TakeDamageForce((at - e.corePosition) * (mass * 1.6f) + Vector3.up * (mass * 5f), true);
                        if (i > dark) continue;
                        foreach (var s in stacks)
                        {
                            if (!s.attacker) continue;
                            var d = new InflictDotInfo { attackerObject = s.attacker, victimObject = e.gameObject, dotIndex = s.index, duration = s.timer, damageMultiplier = s.multiplier };
                            DotController.InflictDot(ref d);
                        }
                    }
                });
            }
        }

        static void OnSkill(CharacterBody b, GenericSkill slot)
        {
            if (!b || !b.skillLocator || slot != b.skillLocator.special && !(slot && slot.skillDef && slot.skillDef.skillName.EndsWith("Shift"))) return;
            if (Count(b, Items.covenant) <= 0 || b.HasBuff(Buffs.oathCooldown)) return;
            b.AddTimedBuff(Buffs.oath, 5f); b.AddTimedBuff(Buffs.oathCooldown, 10f);
            Vfx.Spawn(Vfx.burst[0], b.corePosition, 4f);
        }

        static bool Near(CharacterBody c, Vector3 at, float radius, TeamIndex team) => c && c.healthComponent && c.healthComponent.alive && c.teamComponent.teamIndex != team && c.teamComponent.teamIndex != TeamIndex.Neutral && (c.corePosition - at).sqrMagnitude <= (radius + c.radius) * (radius + c.radius);

        public static bool AnyEnemyNear(Vector3 at, float radius, TeamIndex team)
        {
            foreach (var c in CharacterBody.readOnlyInstancesList) if (Near(c, at, radius, team)) return true;
            return false;
        }

        public static List<CharacterBody> EnemiesNear(Vector3 at, float radius, TeamIndex team)
        {
            var found = new List<CharacterBody>();
            foreach (var c in CharacterBody.readOnlyInstancesList)
                if (Near(c, at, radius, team)) found.Add(c);
            return found;
        }

        public static bool FireUrn(EquipmentSlot slot)
        {
            var b = slot.characterBody;
            if (!b || !b.healthComponent) return false;
            Vfx.Spawn(Vfx.slam[0], b.footPosition, 1.4f); Vfx.Spawn(Vfx.burst[0], b.corePosition, 6f);
            CleanseSystem.CleanseBodyServer(b, true, false, false, true, true, false);
            b.healthComponent.HealFraction(.3f, default);
            if (b.skillLocator) b.skillLocator.ResetSkills();
            return true;
        }

        public static bool FireBrand(EquipmentSlot slot)
        {
            var b = slot.characterBody;
            if (!b || !b.healthComponent) return false;
            var h = b.healthComponent;
            // A price, not an attack: it ignores armour, cannot kill and triggers nothing.
            float cost = (h.health + h.shield) * .5f, fromHealth = Mathf.Min(cost, h.health - 1f);
            h.Networkhealth = h.health - fromHealth; h.Networkshield = Mathf.Max(h.shield - (cost - fromHealth), 0f);
            b.AddTimedBuff(Buffs.brand, 8f);
            Vfx.Spawn(Vfx.drain, b.corePosition, 3f); Vfx.Spawn(Vfx.lunarBurst, b.corePosition, 6f);
            return true;
        }
    }

    /// <summary>Server upkeep: delayed effects and the airborne buff of the Prowler's Anklet.</summary>
    internal class Keeper : MonoBehaviour
    {
        static readonly List<(float at, Action run)> queue = new List<(float, Action)>();
        float timer;

        public static void Later(float seconds, Action run) => queue.Add((Time.fixedTime + seconds, run));

        static readonly Dictionary<CharacterBody, (float since, float fed)> meals = new Dictionary<CharacterBody, (float, float)>();
        /// <summary>Heals a share of maximum health, up to a limit in any one second.</summary>
        public static void Feed(CharacterBody b, float share, float limit)
        {
            if (!meals.TryGetValue(b, out var m) || Time.fixedTime - m.since > 1f || Time.fixedTime < m.since) m = (Time.fixedTime, 0f);
            share = Mathf.Min(share, limit - m.fed);
            if (share <= 0f) return;
            meals[b] = (m.since, m.fed + share);
            b.healthComponent.HealFraction(share, default);
        }

        void FixedUpdate()
        {
            if (!Run.instance) { queue.Clear(); meals.Clear(); return; }
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (queue[i].at > Time.fixedTime) continue;
                var run = queue[i].run; queue.RemoveAt(i);
                try { run(); } catch (Exception e) { Log.Error(e); }
            }
            if (!NetworkServer.active || (timer -= Time.fixedDeltaTime) > 0f) return;
            timer = .1f;
            foreach (var b in CharacterBody.readOnlyInstancesList)
                if (b && b.characterMotor && !b.characterMotor.isGrounded && !b.characterMotor.isFlying && ItemEffects.Count(b, Items.anklet) > 0) b.AddTimedBuff(Buffs.prowl, .6f, 1);
        }
    }

    [HarmonyPatch(typeof(HealthComponent), "TakeDamageProcess")]
    internal static class DamagePatch
    {
        static void Prefix(HealthComponent __instance, DamageInfo damageInfo, out float __state)
        {
            __state = -1f;
            if (NetworkServer.active && damageInfo != null && !damageInfo.rejected && __instance.body) ItemEffects.ModifyDamage(__instance, damageInfo, out __state);
        }

        /// <summary>Items triggered by the hit size themselves from this number, and get the multipliers on their own hits. Leaving them in would count them twice.</summary>
        static void Postfix(DamageInfo damageInfo, float __state)
        {
            if (__state >= 0f) damageInfo.damage = __state;
        }
    }

    [HarmonyPatch(typeof(HealthComponent), nameof(HealthComponent.Heal))]
    internal static class HealPatch
    {
        // The first cut keeps healing that is not allowed from charging other items, the second catches what healing items add on top.
        static void Prefix(HealthComponent __instance, ref float amount, out float __state)
        {
            __state = __instance.health;
            int n = ItemEffects.Count(__instance.body, Items.sigil);
            if (n > 0) amount = Mathf.Min(amount, Mathf.Max(0f, __instance.fullHealth * ItemEffects.HealCap(n) - __instance.health));
        }

        static void Postfix(HealthComponent __instance, float __state)
        {
            int n = ItemEffects.Count(__instance.body, Items.sigil);
            if (n <= 0) return;
            float cap = Mathf.Max(__state, __instance.fullHealth * ItemEffects.HealCap(n));
            if (__instance.health > cap) __instance.Networkhealth = cap;
        }
    }

    [HarmonyPatch(typeof(EquipmentSlot), "PerformEquipmentAction")]
    internal static class EquipmentPatch
    {
        static bool Prefix(EquipmentSlot __instance, EquipmentDef equipmentDef, ref bool __result)
        {
            if (!NetworkServer.active || !equipmentDef || __instance.equipmentDisabled) return true;
            if (equipmentDef == Items.urn) { __result = ItemEffects.FireUrn(__instance); return false; }
            if (equipmentDef == Items.brand) { __result = ItemEffects.FireBrand(__instance); return false; }
            return true;
        }
    }

    [HarmonyPatch(typeof(BossGroup), "DropRewards")]
    internal static class BossDropPatch
    {
        static void Postfix(BossGroup __instance)
        {
            if (!NetworkServer.active || !Run.instance || !__instance.dropPosition || __instance.rng == null) return;
            if (!TeleporterInteraction.instance || TeleporterInteraction.instance.bossGroup != __instance) return;
            var pickup = PickupCatalog.FindPickupIndex(Items.fang.itemIndex);
            if (!Run.instance.IsPickupAvailable(pickup)) return;
            for (int i = 0; i < Run.instance.participatingPlayerCount; i++)
                if (__instance.rng.nextNormalizedFloat * 100f < Settings.fangChance.Value)
                    PickupDropletController.CreatePickupDroplet(new UniquePickup(pickup), __instance.dropPosition.position, Quaternion.AngleAxis(__instance.rng.RangeFloat(0f, 360f), Vector3.up) * (Vector3.up * 40f + Vector3.forward * 6f));
        }
    }
}
