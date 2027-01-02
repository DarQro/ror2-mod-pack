using System;
using UnityEngine;

namespace Ashmane
{
    /// <summary>The glaive's path through each strike, in arm lengths around the chest: right, up, forward. The same keys pose the arms and draw the trail.</summary>
    internal static class Cuts
    {
        public struct Key
        {
            public float t; public Vector3 hand, blade;
            public Key(float t, float x, float y, float z, float bx, float by, float bz) { this.t = t; hand = new Vector3(x, y, z); blade = new Vector3(bx, by, bz).normalized; }
        }

        /// <summary>1: compact diagonal from the right shoulder. 2: low return. 3: overhead drive that stays low. 4: tip first into the ground. The first key is replaced by wherever the blade is.</summary>
        public static readonly Key[][] all =
        {
            null,
            new[] { new Key(0f, .5f, .1f, .2f, .4f, .7f, .3f), new Key(.16f, .55f, .35f, -.10f, .35f, .75f, -.56f), new Key(.32f, .10f, .05f, .72f, -.55f, -.18f, .82f), new Key(.52f, -.32f, -.25f, .42f, -.82f, -.45f, .35f), new Key(1f, -.15f, -.20f, .35f, -.70f, -.35f, .45f) },
            new[] { new Key(0f, -.2f, -.2f, .35f, -.7f, -.4f, .3f), new Key(.16f, -.30f, -.30f, .25f, -.76f, -.42f, -.49f), new Key(.33f, .18f, -.12f, .72f, .45f, -.05f, .89f), new Key(.52f, .65f, .32f, .28f, .78f, .52f, .35f), new Key(1f, .5f, .2f, .3f, .6f, .65f, .2f) },
            new[] { new Key(0f, .4f, .5f, .1f, .3f, .8f, -.4f), new Key(.18f, .28f, .76f, .28f, .16f, .68f, -.72f), new Key(.34f, .05f, .18f, .78f, -.08f, -.25f, .96f), new Key(.50f, -.12f, -.42f, .48f, -.28f, -.68f, .68f), new Key(.74f, -.12f, -.42f, .46f, -.28f, -.70f, .66f), new Key(1.25f, .1f, -.3f, .4f, .1f, -.5f, .8f) },
            new[] { new Key(0f, .3f, .2f, .3f, .2f, .5f, .6f), new Key(.20f, .26f, .73f, .18f, .12f, .78f, -.61f), new Key(.32f, .09f, .32f, .67f, -.05f, -.72f, .68f), new Key(.43f, .02f, -.38f, .60f, 0f, -.98f, .20f), new Key(.68f, .07f, -.28f, .43f, -.28f, -.68f, .66f), new Key(.95f, .18f, .15f, .45f, .15f, -.65f, .74f) }
        };
        /// <summary>When the blade is moving, as a share of the swing.</summary>
        public static readonly Vector2[] strike = { default, new Vector2(.16f, .52f), new Vector2(.16f, .52f), new Vector2(.18f, .50f), new Vector2(.22f, .43f) };

        /// <summary>A smooth curve through the keys that rests at both ends.</summary>
        public static void Sample(Key[] k, float t, out Vector3 hand, out Vector3 blade)
        {
            int n = k.Length - 1, i = 0;
            t = Mathf.Clamp(t, k[0].t, k[n].t);
            while (i < n - 1 && t > k[i + 1].t) i++;
            float span = k[i + 1].t - k[i].t, u = (t - k[i].t) / span, u2 = u * u, u3 = u2 * u;
            float a = 2f * u3 - 3f * u2 + 1f, b = (u3 - 2f * u2 + u) * span, c = 1f - a, d = (u3 - u2) * span;
            hand = k[i].hand * a + Slope(k, i, false) * b + k[i + 1].hand * c + Slope(k, i + 1, false) * d;
            blade = k[i].blade * a + Slope(k, i, true) * b + k[i + 1].blade * c + Slope(k, i + 1, true) * d;
            blade = blade.sqrMagnitude > 1e-4f ? blade.normalized : k[i + 1].blade;
        }

        static Vector3 Slope(Key[] k, int i, bool blade)
        {
            if (i == 0 || i == k.Length - 1) return Vector3.zero;
            return (blade ? k[i + 1].blade - k[i - 1].blade : k[i + 1].hand - k[i - 1].hand) / (k[i + 1].t - k[i - 1].t);
        }
    }

    /// <summary>A burning trail drawn from the path of the weapon itself. There is one per weapon: a new strike takes it over from the last.</summary>
    public class Sweep : MonoBehaviour
    {
        /// <summary>World positions of both edges of a lane at a moment of the strike. The second value is the leading moment of the trail.</summary>
        public delegate void Path(int lane, float t, float lead, out Vector3 inner, out Vector3 outer);

        const int Steps = 22, MaxLanes = 4;
        Mesh mesh; MeshRenderer shown; MaterialPropertyBlock block;
        readonly Vector3[] points = new Vector3[(Steps + 1) * 2 * MaxLanes];
        Path path; int lanes; float age, seconds, begin, end, gone, strength, boost;

        public static Sweep Create(Transform parent, string name)
        {
            var g = new GameObject(name) { layer = parent.gameObject.layer };
            g.transform.SetParent(parent, false);
            var s = g.AddComponent<Sweep>();
            var uv = new Vector2[s.points.Length]; var col = new Color[uv.Length]; var tri = new int[Steps * 6 * MaxLanes];
            for (int l = 0, k = 0; l < MaxLanes; l++)
                for (int i = 0; i <= Steps; i++)
                {
                    int v = (l * (Steps + 1) + i) * 2;
                    uv[v] = new Vector2(i / (float)Steps, 0f); uv[v + 1] = new Vector2(i / (float)Steps, 1f); col[v] = col[v + 1] = Color.white;
                    if (i == Steps) continue;
                    tri[k++] = v; tri[k++] = v + 1; tri[k++] = v + 2; tri[k++] = v + 1; tri[k++] = v + 3; tri[k++] = v + 2;
                }
            var m = s.mesh = new Mesh { name = name }; m.MarkDynamic();
            m.vertices = s.points; m.uv = uv; m.colors = col; m.triangles = tri; m.normals = Array.ConvertAll(uv, _ => Vector3.up);
            m.bounds = new Bounds(Vector3.up, Vector3.one * 12f);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            s.shown = g.AddComponent<MeshRenderer>(); s.shown.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; s.shown.receiveShadows = false; s.shown.enabled = false;
            s.block = new MaterialPropertyBlock();
            return s;
        }

        /// <summary>Starts over with a new path. Times are shares of <paramref name="length"/> seconds.</summary>
        public void Strike(Path along, int count, int element, float length, float from, float to, float until, float bright = 1f)
        {
            path = along; lanes = Mathf.Min(count, MaxLanes); age = 0f; seconds = Mathf.Max(length, .01f); begin = from; end = to; gone = until; strength = bright;
            shown.sharedMaterial = Vfx.streak[element]; boost = shown.sharedMaterial.GetFloat("_AlphaBoost");
            shown.enabled = false;
        }

        public void Stop() { path = null; if (shown) shown.enabled = false; }

        /// <summary>Called once the weapon has been posed for the frame.</summary>
        public void Tick(float dt)
        {
            if (path == null) return;
            age += dt;
            float t = age / seconds;
            if (t >= gone) { Stop(); return; }
            if (t <= begin) return;
            float lead = Mathf.Min(t, end), tail = Mathf.Lerp(begin, end, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Lerp(begin, end, .5f), gone, t)));
            for (int l = 0; l < MaxLanes; l++)
                for (int i = 0; i <= Steps; i++)
                {
                    int v = (l * (Steps + 1) + i) * 2;
                    Vector3 a = transform.position, b = a;
                    if (l < lanes) path(l, Mathf.Lerp(tail, lead, i / (float)Steps), lead, out a, out b);
                    points[v] = transform.InverseTransformPoint(a); points[v + 1] = transform.InverseTransformPoint(b);
                }
            mesh.vertices = points;
            block.SetFloat("_AlphaBoost", boost * strength * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Lerp(end, gone, .25f), gone, t))));
            shown.SetPropertyBlock(block);
            shown.enabled = true;
        }

        void OnDestroy() { if (mesh) Destroy(mesh); }
    }

    /// <summary>The shape left behind by a Wraith Step, burning away where it stood.</summary>
    public class Ghost : MonoBehaviour
    {
        const float Life = .38f;
        float age, boost; Material glow; Mesh mesh;

        public static void Leave(AshmaneLook look, int element)
        {
            if (!(look && look.knight is SkinnedMeshRenderer body) || !Vfx.ghost[element]) return;
            var g = new GameObject("AshmaneGhost"); var s = g.AddComponent<Ghost>();
            g.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
            s.mesh = new Mesh { name = "AshmaneGhost" }; body.BakeMesh(s.mesh, true);
            g.transform.localScale = body.transform.lossyScale;
            s.glow = new Material(Vfx.ghost[element]); s.boost = s.glow.HasProperty("_AlphaBoost") ? s.glow.GetFloat("_AlphaBoost") : 1f;
            void Part(Transform at, Mesh m)
            {
                var p = at == g.transform ? g : new GameObject("Glaive");
                if (p != g) { p.transform.SetPositionAndRotation(at.position, at.rotation); p.transform.localScale = at.lossyScale; p.transform.SetParent(g.transform, true); }
                p.AddComponent<MeshFilter>().sharedMesh = m;
                var r = p.AddComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var mats = new Material[m.subMeshCount]; for (int i = 0; i < mats.Length; i++) mats[i] = s.glow; r.sharedMaterials = mats;
            }
            Part(g.transform, s.mesh);
            if (look.glaive && !look.glaiveAway) Part(look.glaive.transform, look.glaive.GetComponent<MeshFilter>().sharedMesh);
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= Life) { Destroy(gameObject); return; }
            float left = 1f - age / Life;
            glow.SetFloat("_AlphaBoost", boost * left * left);
        }
        void OnDestroy() { if (glow) Destroy(glow); if (mesh) Destroy(mesh); }
    }
}
