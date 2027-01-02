using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ashmane
{
    // Shared geometry in the XZ plane. Each strip samples the luminous edge of the weapon ramp.
    internal static class SpellShapes
    {
        internal static readonly Mesh Seal = Build(0), Crescent = Build(1), Crown = Build(2);
        static Mesh Build(int kind)
        {
            var points = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Vector3 Ray(float a) => new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
            void Strip(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = points.Count;
                points.Add(a); points.Add(b); points.Add(c); points.Add(d);
                uv.Add(new Vector2(.9f, .1f)); uv.Add(new Vector2(.9f, 1));
                uv.Add(new Vector2(.9f, .1f)); uv.Add(new Vector2(.9f, 1));
                triangles.Add(i); triangles.Add(i+1); triangles.Add(i+2);
                triangles.Add(i+2); triangles.Add(i+1); triangles.Add(i+3);
            }
            void Line(Vector3 a, Vector3 b, float width)
            {
                var side = Vector3.Cross(b-a, Vector3.up).normalized * width;
                Strip(a-side, a+side, b-side, b+side);
            }
            const float tau = Mathf.PI * 2;
            if (kind == 0)
            {
                for (int i = 0; i < 96; i++)
                {
                    var a = Ray(i*tau/96); var b = Ray((i+1)*tau/96);
                    if (i%12 < 10) Strip(a*.94f, a, b*.94f, b);
                    Strip(a*.63f, a*.666f, b*.63f, b*.666f);
                    if (i%3 == 0) Line(a*.86f, a*.93f, .018f);
                    if (i%12 != 0) continue;
                    var side = Vector3.Cross(a, Vector3.up)*.1f;
                    foreach (var corner in new[] { a*.78f+side, a*.78f-side })
                    {
                        Line(a*.57f, corner, .024f);
                        Line(corner, a*1.1f, .024f);
                    }
                    Line(a*.63f, Ray(i*tau/96 + tau*3/8)*.63f, .014f);
                }
            }
            else if (kind == 1)
            {
                for (int i = 0; i < 48; i++)
                {
                    float t = i/48f, u = (i+1)/48f;
                    var a = Ray((t-.5f)*3.4f); var b = Ray((u-.5f)*3.4f);
                    float w = Mathf.Sin(t*Mathf.PI), v = Mathf.Sin(u*Mathf.PI);
                    Strip(a*(1-.23f*w), a, b*(1-.23f*v), b);
                    Strip(a*1.04f, a*(1.04f+.04f*w), b*1.04f, b*(1.04f+.04f*v));
                }
            }
            else
            {
                for (int i = 0; i < 16; i++)
                {
                    var a = Ray(i*tau/16);
                    var tip = a + Vector3.up*(i%2 == 0 ? 1f : .53f);
                    var side = Vector3.Cross(a, Vector3.up)*.095f;
                    Strip(a*.67f-side, a*.67f+side, tip, tip);
                    Strip(a*.52f, a*.85f, tip, tip);
                }
            }
            var mesh = new Mesh { name = "AshmaneSpell"+kind, hideFlags = HideFlags.DontUnloadUnusedAsset };
            mesh.SetVertices(points); mesh.SetUVs(0, uv);
            mesh.colors = System.Array.ConvertAll(points.ToArray(), p => Color.white);
            mesh.SetTriangles(triangles, 0); mesh.UploadMeshData(true);
            return mesh;
        }
    }

    public partial class FormController
    {
        struct Pulse
        {
            public Mesh mesh;
            public Vector3 at;
            public Quaternion rotation;
            public float start, life, size, spin;
            public bool inward;
        }
        readonly Pulse[] pulses = new Pulse[16];
        int nextPulse;
        MaterialPropertyBlock glow;
        static readonly int Alpha = Shader.PropertyToID("_AlphaBoost");
        float nextStep, lastVertical;
        bool grounded, tracked;
        int jumps;

        void Mark(Mesh mesh, Vector3 at, Quaternion rotation, float size, float life, float spin, bool inward = false)
        {
            pulses[nextPulse++ % pulses.Length] = new Pulse { mesh = mesh, at = at, rotation = rotation,
                size = size, life = life, start = Time.time, spin = spin, inward = inward };
        }

        internal void Bloom(float size, bool inward = false)
        {
            var at = body.footPosition + Vector3.up*.13f;
            Mark(SpellShapes.Seal, at, Quaternion.identity, size, .62f, inward ? -65 : 65, inward);
            Mark(SpellShapes.Crown, at, Quaternion.identity, size*.86f, .42f, inward ? 24 : -24, inward);
            if (Look) Look.Flare(.35f);
        }

        internal void Gate(Vector3 at, Vector3 aim, float size, bool inward = false)
        {
            Mark(SpellShapes.Seal, at, Quaternion.FromToRotation(Vector3.up, aim), size, .35f, inward ? -95 : 95, inward);
        }

        internal void Slash(Vector3 aim, int step, float duration)
        {
            var facing = RoR2.Util.QuaternionSafeLookRotation(aim);
            float tilt = step == 2 ? 90 : step == 0 ? 32 : -32;
            float size = IsBeast ? 2.1f : step == 2 ? 3.2f : 2.65f;
            float life = Mathf.Clamp(duration*.43f, .12f, .33f);
            for (int i = 0; i < (IsBeast ? 3 : 1); i++)
                Mark(SpellShapes.Crescent, body.corePosition + facing*Vector3.up*(i*.17f),
                    facing*Quaternion.Euler(0,0,tilt+i*4), size-i*.1f, life, step == 0 ? -42 : 42);
            if (Look) Look.Flare(life);
        }

        void DrawSpell(Mesh mesh, Vector3 at, Quaternion rotation, Vector3 scale, float brightness)
        {
            if (glow == null) glow = new MaterialPropertyBlock();
            glow.SetFloat(Alpha, brightness);
            Graphics.DrawMesh(mesh, Matrix4x4.TRS(at, rotation, scale), Vfx.streak[Element],
                Look.gameObject.layer, null, 0, glow, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        void LateUpdate()
        {
            if (!Look || !body || !body.healthComponent || !body.healthComponent.alive || !Look.SpellsVisible)
            {
                if (streamers!=null) foreach (var t in streamers) if (t) t.emitting=false;
                return;
            }
            float now = Time.time;
            Regalia(now);
            var foot = body.footPosition + Vector3.up*.09f;
            var motor = body.characterMotor;
            if (motor)
            {
                bool ground = motor.isGrounded;
                float vy = motor.velocity.y;
                if (tracked && ((!ground && (motor.jumpCount > jumps || vy > 7 && vy-lastVertical > 7)) ||
                    (ground && !grounded && lastVertical < -5)))
                    Mark(SpellShapes.Seal, foot, Quaternion.identity, 1.2f, .38f, 55);
                tracked = true; grounded = ground; jumps = motor.jumpCount; lastVertical = vy;
                float speed = motor.velocity.magnitude;
                if (ground && speed > 3 && now >= nextStep)
                {
                    nextStep = now + (body.isSprinting ? .13f : .24f);
                    Mark(SpellShapes.Crescent, foot, RoR2.Util.QuaternionSafeLookRotation(-motor.velocity),
                        IsBeast ? .64f : .48f, .29f, 18);
                }
                if (!ground && vy < -6f)
                {
                    float reach = Mathf.Clamp01((-vy-6f)/12f);
                    for (int side = 0; side < 2; side++)
                        DrawSpell(SpellShapes.Crescent, foot + Vector3.up*.32f,
                            Quaternion.Euler(-24, now*240 + side*180, 0), Vector3.one*1.05f, reach*1.3f);
                }
                if (ground && speed < .5f && !Aiming)
                    DrawSpell(SpellShapes.Seal, foot, Quaternion.Euler(0, now*18, 0),
                        Vector3.one*(.78f+.06f*Mathf.Sin(now*3)), .52f+.14f*Mathf.Sin(now*3));
            }
            if (Look.flying)
                DrawSpell(SpellShapes.Crescent, Look.flying.transform.position,
                    Quaternion.Euler(18, now*870, 0), Vector3.one*1.22f, 2f);
            if (Aiming && !Flying && Look.glaive && body.inputBank)
                DrawSpell(SpellShapes.Seal, Look.glaive.transform.position,
                    Quaternion.FromToRotation(Vector3.up, body.inputBank.aimDirection)*Quaternion.Euler(0, -now*150, 0),
                    Vector3.one*.53f, 1.6f);
            for (int i = 0; i < pulses.Length; i++)
            {
                ref var p = ref pulses[i];
                if (!p.mesh) continue;
                float t = Mathf.Clamp01((now-p.start)/p.life);
                if (t >= 1) { p.mesh = null; continue; }
                float ease = t*(2-t);
                float radius = p.size*(p.inward ? 1-.86f*t*t : Mathf.Lerp(p.mesh == SpellShapes.Crescent ? .74f : .28f, 1, ease));
                var scale = Vector3.one*radius;
                if (p.mesh == SpellShapes.Crown) scale.y = p.size*Mathf.Sin(Mathf.PI*Mathf.Sqrt(t));
                DrawSpell(p.mesh, p.at, p.rotation*Quaternion.Euler(0, p.spin*ease, 0), scale, 2.25f*(1-t*t));
            }
        }
    }
}
