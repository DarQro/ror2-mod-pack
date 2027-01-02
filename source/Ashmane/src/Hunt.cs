using R2API;
using R2API.Networking;
using R2API.Networking.Interfaces;
using RoR2;
using RoR2.HudOverlay;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace Ashmane
{
    // Kills and consumed stacks are known on the server. The owning machine runs skills.
    public class HuntEvent : INetMessage
    {
        internal const byte Feed=1, Reset=2, Finish=3;
        internal static DamageAPI.ModdedDamageType pounce;
        GameObject attacker;
        Vector3 at;
        byte kind;
        internal static void Init()
        {
            pounce = DamageAPI.ReserveDamageType();
            NetworkingAPI.RegisterMessageType<HuntEvent>();
            GlobalEventManager.onDeathProcServer += Kill;
        }
        static void Kill(DamageReport r)
        {
            if (!r.victimBody || !r.attackerBody || r.damageInfo == null || !r.attackerBody.TryGetComponent(out FormController form)) return;
            if (r.damageInfo.HasModdedDamageType(pounce)) Send(r,Reset);
            if (!r.damageInfo.HasModdedDamageType(Rot.devour)) return;
            Send(r,Finish);
            var at=r.victimBody.corePosition;
            foreach (var enemy in ItemEffects.EnemiesNear(at,8f,r.attackerBody.teamComponent.teamIndex))
                Rot.Afflict(r.attackerBody,enemy,2);
        }
        internal static void Send(DamageReport r, byte kind)
        {
            var msg=new HuntEvent {attacker=r.attackerBody.gameObject, at=r.victimBody.corePosition, kind=kind};
            if (NetworkClient.active) msg.Apply();
            msg.Send(NetworkDestination.Clients);
        }
        public void Serialize(NetworkWriter w) { w.Write(attacker); w.Write(at); w.Write(kind); }
        public void Deserialize(NetworkReader r) { attacker=r.ReadGameObject(); at=r.ReadVector3(); kind=r.ReadByte(); }
        public void OnReceived() { if (!NetworkServer.active) Apply(); }
        void Apply()
        {
            if (!attacker || !attacker.TryGetComponent(out FormController f)) return;
            if (kind==Finish) f.Finish(at);
            if (!f.body.hasEffectiveAuthority) return;
            if (kind==Feed) f.Gain(20);
            if (kind==Reset && f.beast[2] && Time.fixedTime-f.lastReset>.1f)
            {
                f.lastReset=Time.fixedTime;
                f.beast[2].stock=f.beast[2].maxStock;
                f.beast[2].rechargeStopwatch=0;
                f.Gate(at,Vector3.up,1.7f,true);
            }
        }
    }

    public class FuryBar : MonoBehaviour
    {
        public Image[] marks;
        public FormController owner;
        static GameObject prefab;
        internal static GameObject Prefab()
        {
            if (prefab) return prefab;
            prefab=Build.Empty("AshmaneFury");
            prefab.layer=5;
            var rect=prefab.AddComponent<RectTransform>();
            rect.anchoredPosition=new Vector2(0,-101);
            var bar=prefab.AddComponent<FuryBar>();
            bar.marks=new Image[10];
            for(int i=0;i<10;i++)
                bar.marks[i]=CatchBar.Box(rect,"Fury",Color.clear,new Vector2(8,8),new Vector2((i-4.5f)*14,0),45);
            return prefab;
        }
        void Update()
        {
            if (!owner) return;
            float fill=owner.AwakeLeft>0 ? owner.AwakeLeft : owner.fury*.1f;
            Color hot=Color.Lerp(Vfx.tint[owner.Element],Color.white,owner.AwakeLeft>0 ? .8f :
                owner.fury>=100 ? .5f+.45f*Mathf.Sin(Time.time*10) : .15f);
            for(int i=0;i<10;i++) marks[i].color=Color.Lerp(new Color(.09f,.06f,.08f,.68f),hot,fill-i);
        }
    }

    public partial class FormController
    {
        OverlayController meter;
        internal int fury;
        internal bool pouncing, plunge;
        internal float lastReset=-10f;
        float until, lastCut=-10, lastAttack=-10, spinReady;
        bool lastKnight;
        internal float AwakeLeft => Mathf.Max(0,until-Time.time);
        void Meter(bool alive)
        {
            if (!alive || !body.hasEffectiveAuthority || !body.isPlayerControlled)
            {
                if (meter!=null) HudOverlayManager.RemoveOverlay(meter);
                meter=null;
                return;
            }
            if (meter!=null) return;
            meter=HudOverlayManager.AddOverlay(gameObject,new OverlayCreationParams {prefab=FuryBar.Prefab(),childLocatorEntry="CrosshairExtras"});
            meter.onInstanceAdded+=(c,g)=>g.GetComponent<FuryBar>().owner=this;
        }
        internal void Gain(int points)
        {
            if (!body.hasEffectiveAuthority || AwakeLeft>0 || fury>=100) return;
            int previous=fury;
            fury=Mathf.Min(100,fury+points);
            if (previous<75 && fury>=75) Sound(Voice.wind);
            if (fury==100) { Sound(Voice.chime); Bloom(1.8f); }
        }
        internal void Strike(Vector3 aim,bool knightAttack)
        {
            if (knightAttack) lastCut=Time.time;
            if (lastKnight!=knightAttack && Time.time-lastAttack<3f) Gain(25);
            lastKnight=knightAttack;
            lastAttack=Time.time;
            if (AwakeLeft<=0) return;
            var target=body.corePosition+aim*(knightAttack?3f:2f);
            var start=body.corePosition+Vector3.up*1.6f;
            Trace(start,target,.17f,knightAttack);
            if (!knightAttack) Mark(SpellShapes.Crescent, target, Util.QuaternionSafeLookRotation(aim), 2f, .28f, 130);
            Keeper.Later(.17f,()=>{
                if (!this || !body || !body.healthComponent.alive) return;
                Gate(target,aim,1.25f);
                PulseDamage(target,3.4f,1.4f,170);
            });
        }
        internal void TransformAttack(bool beastForm,bool awaken,Vector3 aim)
        {
            if (awaken)
            {
                fury=0; until=Time.time+10f;
                Sound(Voice.roar,.55f); Sound(Voice.quake);
                Util.PlaySound("Play_acrid_R_devour_attack",gameObject);
                Bloom(4.5f);
                for(int i=0;i<6;i++)
                    Trace(body.footPosition,body.corePosition+Quaternion.Euler(0,i*60,0)*Vector3.forward*2+Vector3.up*4,.48f,false);
            }
            if (!beastForm && pouncing)
            {
                plunge=true;
                Slash(aim,2,.55f);
                if (Look) Look.OnSwing(4,.48f,true);
                Trace(body.corePosition+Vector3.up*2,body.footPosition,.24f,true);
            }
            if (beastForm && Time.time-lastCut<.55f && Time.time>=spinReady)
            {
                spinReady=Time.time+1f;
                if (Beast) { Beast.Play("swipe_r",.36f); Beast.Spin(); Beast.Claws(1,.36f,0,Element); }
                Slash(aim,1,.55f); Slash(-aim,0,.55f);
                PulseDamage(body.corePosition,5f,2.4f,420);
                Sound(Voice.snarl);
            }
        }
        void PulseDamage(Vector3 at,float radius,float power,float force)
        {
            if (!body.hasEffectiveAuthority || !body.healthComponent.alive) return;
            new BlastAttack { attacker=gameObject,inflictor=gameObject,position=at,radius=radius,
                teamIndex=body.teamComponent.teamIndex,attackerFiltering=AttackerFiltering.NeverHitSelf,
                baseDamage=body.damage*power,crit=body.RollCrit(),baseForce=force,procCoefficient=.25f,
                falloffModel=BlastAttack.FalloffModel.None,damageType=DamageType.Generic }.Fire();
        }
        internal void Finish(Vector3 at)
        {
            Vfx.Bite(Element,at,Quaternion.Euler(-75,0,0),2.1f,.18f,.32f,null);
            Mark(SpellShapes.Crown,at-Vector3.up,Quaternion.identity,2.6f,.42f,40);
            Vfx.Spawn(Vfx.burst[Element],at,1.7f,false);
            Vfx.Spawn(Vfx.voidBurst,at,1.2f,false);
            Trace(at,body.corePosition,.45f,false,true);
            Sound(Voice.snarl);
        }
        internal void Volley(Vector3 from,Ray aim,Vector3 end,int tier)
        {
            Strike(aim.direction,true);
            lastCut=-10f;
            if (tier<2) return;
            var focus=from+Vector3.ClampMagnitude(end-from,35f);
            var nearby=ItemEffects.EnemiesNear(from,36,body.teamComponent.teamIndex);
            float best=36;
            foreach (var e in nearby)
            {
                Vector3 delta=e.corePosition-aim.origin;
                float d=Vector3.Dot(delta,aim.direction);
                if (d<=0 || d>=best || d>Vector3.Distance(aim.origin,end)+e.radius ||
                    (delta-aim.direction*d).magnitude>e.radius+1.1f) continue;
                best=d; focus=e.corePosition;
            }
            for (int i=-1;i<=1;i+=2)
            {
                Vector3 dir=Quaternion.AngleAxis(i*7f,Vector3.up)*aim.direction;
                float distance=Vector3.Distance(aim.origin,end);
                if (Physics.Raycast(aim.origin,dir,out var hit,distance,LayerIndex.world.mask,QueryTriggerInteraction.Ignore)) distance=hit.distance;
                Trace(from,aim.origin+dir*Mathf.Min(distance,45),.23f,true);
                if (body.hasEffectiveAuthority)
                    new BulletAttack { owner=gameObject,weapon=gameObject,origin=aim.origin,aimVector=dir,
                        damage=body.damage*1.8f,isCrit=body.RollCrit(),radius=.85f,maxDistance=distance,procCoefficient=.3f,
                        stopperMask=LayerIndex.world.mask,falloffModel=BulletAttack.FalloffModel.None,
                        filterCallback=BulletAttack.ignoreAlliesFilterCallback,hitEffectPrefab=Vfx.spark[Element] }.Fire();
            }
            if (tier<3) return;
            for(int i=0;i<5;i++)
            {
                int index=i;
                Keeper.Later(.15f+i*.13f,()=>{
                    if (!this || !body || !body.healthComponent.alive) return;
                    Mark(SpellShapes.Seal,focus,Quaternion.identity,4.5f,.34f,135,true);
                    Mark(SpellShapes.Crescent,focus,Quaternion.Euler(15,index*72,0),4,.34f,180);
                    PulseDamage(focus,6,.55f,-400);
                    if (tier<5) return;
                    var point=focus+Quaternion.Euler(0,index*144,0)*Vector3.forward*1.8f;
                    Trace(point+Vector3.up*10,point,.16f,true);
                    Keeper.Later(.16f,()=>{
                        if (!this || !body || !body.healthComponent.alive) return;
                        Vfx.Spawn(Vfx.spark[Element],point,1.25f,false);
                        PulseDamage(point,4,.9f,80);
                    });
                });
            }
        }
    }
}
