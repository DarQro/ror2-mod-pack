using UnityEngine;
using UnityEngine.Rendering;

namespace Ashmane
{
    public class SpiritFlight : MonoBehaviour
    {
        internal FormController owner;
        internal Vector3 from, to;
        internal float duration;
        internal bool home;
        float age;
        void LateUpdate()
        {
            age+=Time.deltaTime;
            float t=Mathf.Clamp01(age/duration);
            if (home && owner && owner.body) to=owner.body.corePosition;
            transform.position=Vector3.Lerp(from,to,t)+Vector3.up*(home?1.8f:.4f)*Mathf.Sin(t*Mathf.PI);
            transform.Rotate(Vector3.right,Time.deltaTime*1100);
            if (t>=1)
            {
                var trail=GetComponentInChildren<TrailRenderer>();
                if (trail) { trail.emitting=false; trail.transform.SetParent(null,true); Destroy(trail.gameObject,.26f); }
                Destroy(gameObject);
            }
        }
    }

    public partial class FormController
    {
        Mesh cat, weapon;
        Transform head, mane, helm;
        TrailRenderer[] streamers;
        static Mesh horn;
        static Mesh Horn => horn ? horn : horn=BuildHorn();

        static Mesh BuildHorn()
        {
            var m=new Mesh {name="AshmaneSpiritHorn",hideFlags=HideFlags.DontUnloadUnusedAsset};
            var vertices=new Vector3[36]; var uv=new Vector2[36]; var colors=new Color[36]; var indices=new int[180];
            for(int i=0;i<6;i++)
            for(int j=0;j<6;j++)
            {
                float t=i/5f, angle=j*Mathf.PI/3;
                int k=i*6+j, n=i*6+(j+1)%6;
                vertices[k]=new Vector3(.23f*Mathf.Sin(t*2.4f),t*.76f,-.58f*t*t)
                    +new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*(.125f*(1-t));
                uv[k]=new Vector2(.86f,j%2==0?.52f:.83f);
                colors[k]=Color.white;
                if(i==5) continue;
                int q=k*6;
                indices[q]=k; indices[q+1]=n; indices[q+2]=k+6;
                indices[q+3]=k+6; indices[q+4]=n; indices[q+5]=n+6;
            }
            m.vertices=vertices; m.uv=uv; m.colors=colors; m.triangles=indices;
            m.UploadMeshData(true);
            return m;
        }

        void Trace(Vector3 from,Vector3 to,float time,bool blade,bool home=false)
        {
            if (!Look || !Look.SpellsVisible || Application.isBatchMode) return;
            var g=new GameObject("AshmaneSpirit");
            g.transform.position=from;
            var flight=g.AddComponent<SpiritFlight>();
            flight.owner=this; flight.from=from; flight.to=to; flight.duration=time; flight.home=home;
            if (blade && Look.glaive)
            {
                if (!weapon) weapon=Look.glaive.GetComponent<MeshFilter>().sharedMesh;
                g.AddComponent<MeshFilter>().sharedMesh=weapon;
                var r=g.AddComponent<MeshRenderer>();
                r.sharedMaterial=Vfx.ghost[Element]; r.shadowCastingMode=ShadowCastingMode.Off;
            }
            Vfx.Trail(g.transform,Element,blade ? .42f : .25f,.22f);
            Destroy(g,time+.35f);
        }

        void Regalia(float now)
        {
            bool awake=AwakeLeft>0;
            float rank=awake ? 1 : Mathf.Clamp01((body.level-1)/14f);
            var core=body.corePosition;
            var facing=Look.transform.rotation;
            if (!helm) helm=Build.Child(Look.transform,"neck") ?? Look.transform;
            if (Beast && !head) { head=Beast.Bone("head"); mane=Beast.Bone("neck1"); }
            var crown=IsBeast && head ? head : helm;
            if (rank>.16f)
            {
                var center=IsBeast && mane ? mane.position : core;
                DrawSpell(SpellShapes.Seal,center-facing*Vector3.forward*.32f,
                    facing*Quaternion.Euler(90,now*35,0),Vector3.one*(.3f+.32f*rank),.8f+rank);
            }
            if (rank>.35f)
            {
                for(int i=-1;i<=1;i+=2)
                {
                    var root=crown.position+facing*new Vector3(i*.14f,IsBeast?.14f:.29f,.015f);
                    DrawSpell(Horn,root,facing,new Vector3(i,1,1)*rank,1.7f);
                    if (IsBeast)
                    {
                        var eye=head.TransformPoint(new Vector3(i*.1056f,.054f,.24f));
                        DrawSpell(SpellShapes.Crescent,eye,facing*Quaternion.Euler(90,0,i*25),Vector3.one*.076f,3);
                    }
                }
                if (IsBeast && mane)
                    DrawSpell(SpellShapes.Crown,mane.position,facing*Quaternion.Euler(-55,0,0),
                        new Vector3(.58f,.35f+rank*.57f,.58f),1.4f);
            }
            if (rank>.55f && streamers==null)
            {
                streamers=new TrailRenderer[2];
                for(int i=0;i<2;i++) streamers[i]=Vfx.Trail(transform,Element,.17f,.24f);
            }
            if (streamers!=null)
            {
                for(int i=0;i<2;i++)
                {
                    var t=streamers[i];
                    t.emitting=rank>.55f && (awake || body.isSprinting || pouncing || (!IsBeast && !Flying));
                    t.transform.position=!IsBeast && Look.glaive && !Flying ?
                        Look.glaive.transform.TransformPoint(Vector3.up*(i==0?1.12f:-.85f)) :
                        crown.position+facing*new Vector3(i==0?-.25f:.25f,.12f,0);
                }
            }
            if (rank>.72f && !IsBeast && !Flying && Look.glaive)
            {
                var blade=Look.glaive.transform;
                DrawSpell(SpellShapes.Crescent,blade.position,blade.rotation*Quaternion.Euler(90,now*215,0),
                    new Vector3(.3f,.3f,.3f),1.5f);
            }
            if (!awake) return;
            if (IsBeast && Beast && Beast.skin)
            {
                if (!cat) { cat=new Mesh {name="AshmanePrimalEcho"}; cat.MarkDynamic(); }
                var skin=Beast.skin;
                skin.BakeMesh(cat);
                var pose=skin.transform;
                var at=pose.position+facing*new Vector3(1.55f,.15f,-.6f);
                Graphics.DrawMesh(cat,Matrix4x4.TRS(at,pose.rotation,pose.lossyScale*1.45f),
                    Vfx.ghost[Element],Look.gameObject.layer,null,0,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            }
            else if (Look.glaive)
            {
                if (!weapon) weapon=Look.glaive.GetComponent<MeshFilter>().sharedMesh;
                for(int i=0;i<3;i++)
                {
                    float a=now*165+i*120;
                    var turn=Quaternion.Euler(0,a,0);
                    var at=core+turn*Vector3.forward*1.65f+Vector3.up*(.48f+.25f*Mathf.Sin(a*Mathf.Deg2Rad*2));
                    Graphics.DrawMesh(weapon,Matrix4x4.TRS(at,turn*Quaternion.Euler(20,0,65),Vector3.one*.8f),
                        Vfx.ghost[Element],Look.gameObject.layer,null,0,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
                    DrawSpell(SpellShapes.Crescent,core+Vector3.up*(i*.22f),turn*Quaternion.Euler(15,0,0),
                        Vector3.one*1.65f,.92f);
                }
            }
        }
    }
}
