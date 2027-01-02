using System.Collections.Generic;
using System.Linq;
using R2API;
using RoR2;
using UnityEngine;

namespace Ashmane
{
    /// <summary>Ember and frost coloured versions of vanilla effects, plus small helpers to spawn them.</summary>
    internal static class Vfx
    {
        /// <summary>Index 0 is cinder, 1 is boreal.</summary>
        public static GameObject[] bite, spark, burst, slam, blink, lance, fist;
        static GameObject[] shockwave;
        /// <summary>Shown while the glaive is drawn back.</summary>
        public static GameObject aimCrosshair, dust;
        public static GameObject shatter, voidBurst, drain, lunarBurst;
        public static readonly Color[] tint = { new Color(1f, .42f, .1f), new Color(.35f, .75f, 1f) };
        static readonly Color violet = new Color(.95f, .35f, 1f);
        static Material[] flame, ember;
        /// <summary>The weapon trails, and the shape a Wraith Step leaves standing.</summary>
        public static Material[] streak, ghost;

        static GameObject[] Pair(string address, string name, bool effect = true) =>
            new[] { Recolor(address, "Ashmane" + name + "Cinder", tint[0], effect), Recolor(address, "Ashmane" + name + "Boreal", tint[1], effect) };

        public static void Init()
        {
            dust = LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/ImpactEffects/CharacterLandImpact");
            aimCrosshair = Assets.Load<GameObject>("RoR2/Base/UI/StandardCrosshairSmall.prefab");
            fist = Pair("RoR2/Base/Croco/CrocoFistEffect.prefab", "Fist", false);
            spark = Pair("RoR2/Base/Merc/OmniImpactVFXSlashMerc.prefab", "Spark");
            burst = Pair("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", "Burst");
            slam = Pair("RoR2/Base/Loader/LoaderGroundSlam.prefab", "Slam");
            blink = Pair("RoR2/Base/Huntress/HuntressBlinkEffect.prefab", "Blink");
            lance = Pair("RoR2/Base/Huntress/TracerHuntressSnipe.prefab", "Lance");
            shatter = Recolor("RoR2/Base/Common/VFX/OmniImpactVFXFrozen.prefab", "AshmaneShatter", tint[1]);
            voidBurst = Recolor("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", "AshmaneVoidBurst", violet);
            lunarBurst = Recolor("RoR2/Base/Common/VFX/OmniExplosionVFXQuick.prefab", "AshmaneLunarBurst", new Color(.35f, .55f, 1f));
            drain = Recolor("RoR2/Base/Common/VFX/OmniImpactVFXSlash.prefab", "AshmaneDrain", new Color(1f, .12f, .08f));
            flame = new[] { Tongue(0), Tongue(1) };
            streak = new[] { Streak(0), Streak(1) };
            var ring = ShockwaveEffect.RingMesh();
            shockwave = new[] { ShockwaveEffect.Prefab(0, ring), ShockwaveEffect.Prefab(1, ring) };
            ghost = Tinted("RoR2/Base/Huntress/matHuntressFlashExpanded.mat");
            bite = new[] { Jaws(0), Jaws(1) };
            ember = Tinted("RoR2/Base/Common/VFX/matGenericFire.mat");
        }

        /// <summary>Two rows of burning fangs, about a metre and a half across, that snap shut.</summary>
        static GameObject Jaws(int e)
        {
            var empty = new GameObject("AshmaneBite" + e); var g = empty.InstantiateClone(empty.name, false); Object.Destroy(empty);
            var mesh = FangRow(); var j = g.AddComponent<JawSnap>();
            var m = new Material(flame[e]) { name = "matAshmaneFang" + e }; m.SetFloat("_Cull", 0f);
            Transform Row(string name)
            {
                var r = new GameObject(name); r.transform.SetParent(g.transform, false); r.transform.localPosition = Vector3.back * .5f;
                r.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = r.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return r.transform;
            }
            j.upper = Row("Upper"); j.lower = Row("Lower");
            return g;
        }

        /// <summary>Seven fangs along an arc, pointing down, with the hinge of the jaw at the origin.</summary>
        static Mesh FangRow()
        {
            const int Teeth = 7, Steps = 6;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); var col = new List<Color>();
            for (int k = 0; k < Teeth; k++)
            {
                float a = Mathf.Lerp(-72f, 72f, k / (Teeth - 1f)) * Mathf.Deg2Rad; bool canine = k == 2 || k == 4;
                Vector3 outward = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)), along = new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a)), root = new Vector3(0f, 0f, .35f) + Vector3.Scale(outward, new Vector3(.62f, 0f, .7f));
                float length = canine ? .95f : .6f, half = canine ? .26f : .2f; int first = v.Count;
                for (int s = 0; s <= Steps; s++)
                {
                    float t = s / (float)Steps; var c = root + Vector3.down * (length * t) - outward * (.22f * t * t);
                    v.Add(c - along * half); v.Add(c + along * half); uv.Add(new Vector2(0f, t)); uv.Add(new Vector2(1f, t)); col.Add(Color.white); col.Add(Color.white);
                    if (s < Steps) { int i = first + s * 2; tri.AddRange(new[] { i, i + 1, i + 2, i + 1, i + 3, i + 2 }); }
                }
            }
            var m = new Mesh { name = "AshmaneFangs", hideFlags = HideFlags.DontUnloadUnusedAsset };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>A small licking flame: the game's fire shader with a drawn flame shape and a ramp in our colour.</summary>
        static Material Tongue(int element)
        {
            const int N = 64;
            var shape = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "texAshmaneFlame", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float u = (x + .5f) / N * 2f - 1f, v = (y + .5f) / N;
                float half = .62f * Mathf.Pow(Mathf.Sin(Mathf.Pow(v, .55f) * Mathf.PI), .9f) * (1f - .45f * v), bend = .16f * Mathf.Sin(v * 4.5f) * v;
                float a = half <= .001f ? 0f : Mathf.Clamp01((1f - Mathf.Abs(u - bend) / half) * 1.5f) * Mathf.Clamp01(v * 8f) * Mathf.Clamp01((1f - v) * 5f);
                shape.SetPixel(x, y, new Color(a, a, a, a));
            }
            shape.Apply(true, true);
            var ramp = new Texture2D(128, 4, TextureFormat.RGBA32, false) { name = "texAshmaneFlameRamp", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            var c = tint[element]; var deep = element == 0 ? new Color(.75f, .1f, .02f) : new Color(.08f, .22f, .8f); var core = element == 0 ? new Color(1f, .88f, .5f) : new Color(.7f, .92f, 1f);
            for (int x = 0; x < 128; x++) for (int y = 0; y < 4; y++)
            {
                float t = x / 127f; var k = t < .5f ? Color.Lerp(deep, c, t * 2f) : Color.Lerp(c, core, t * 2f - 1f); k.a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - .08f) * 2.2f));
                ramp.SetPixel(x, y, new Color(k.r * k.a, k.g * k.a, k.b * k.a, k.a));
            }
            ramp.Apply(false, true);
            var m = new Material(Assets.Load<Material>("RoR2/Base/Common/VFX/matFirePillarParticle.mat")) { name = "matAshmaneFlame" + element };
            m.SetTexture("_MainTex", shape); m.SetTexture("_RemapTex", ramp); m.SetColor("_TintColor", Color.white);
            m.SetFloat("_Boost", .9f); m.SetFloat("_AlphaBoost", 1.6f);
            return m;
        }

        /// <summary>The fire material cut to a stroke: nothing at the tail, a hot line along the edge of the blade, and a clean front.</summary>
        static Material Streak(int element)
        {
            const int W = 128, H = 64;
            var shape = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "texAshmaneStreak", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                float u = (x + .5f) / W, v = (y + .5f) / H;
                float hair = .62f + .38f * Mathf.PerlinNoise(v * 15f, u * 1.6f), edge = Mathf.Exp(-Mathf.Pow((v - .80f) / .10f, 2f));
                float body = Mathf.Pow(Mathf.Sin(Mathf.Pow(v, 1.7f) * Mathf.PI), 1.1f) * .62f * hair;
                float a = Mathf.Clamp01(body + edge * .75f) * Mathf.Pow(u, 1.25f) * Mathf.Clamp01((1f - u) * 22f);
                shape.SetPixel(x, y, new Color(a, a, a, a));
            }
            shape.Apply(true, true);
            var m = new Material(flame[element]) { name = "matAshmaneStreak" + element };
            m.SetTexture("_MainTex", shape); m.SetFloat("_Cull", 0f); m.SetFloat("_Boost", 1.05f); m.SetFloat("_AlphaBoost", 1.5f);
            return m;
        }

        static Material[] Tinted(string address)
        {
            var src = Assets.Load<Material>(address);
            return tint.Select(c => { var m = new Material(src) { name = src.name + "Ashmane" }; Paint(m, c); return m; }).ToArray();
        }

        /// <summary>A soft, continuously burning flame in world space.</summary>
        public static ParticleSystem Flame(Transform parent, int element, float size, float rate, float radius, Vector3 at = default)
        {
            var g = new GameObject("AshmaneFlame") { layer = parent.gameObject.layer };
            g.transform.SetParent(parent, false); g.transform.localPosition = at;
            var p = g.AddComponent<ParticleSystem>();
            p.Stop();
            var m = p.main; m.simulationSpace = ParticleSystemSimulationSpace.World; m.startLifetime = new ParticleSystem.MinMaxCurve(.35f, .7f); m.startSpeed = new ParticleSystem.MinMaxCurve(.2f, .8f);
            m.startSize = new ParticleSystem.MinMaxCurve(size * .6f, size * 1.2f); m.startRotation = new ParticleSystem.MinMaxCurve(-.5f, .5f); m.gravityModifier = -.12f; m.maxParticles = 80; m.scalingMode = ParticleSystemScalingMode.Shape;
            var e = p.emission; e.rateOverTime = rate;
            var s = p.shape; s.shapeType = ParticleSystemShapeType.Sphere; s.radius = radius;
            var z = p.sizeOverLifetime; z.enabled = true; z.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .4f), new Keyframe(.25f, 1f), new Keyframe(1f, 0f)));
            var c = p.colorOverLifetime; c.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(.7f, .2f), new GradientAlphaKey(0f, 1f) });
            c.color = gr;
            var r = g.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = flame[element]; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.Play();
            return p;
        }

        /// <summary>Embers drawn in from all around: what Devour swallows.</summary>
        public static void Inhale(Transform mouth, int element)
        {
            var p = Flame(mouth, element, .16f, 0f, 1.5f, Vector3.forward * .3f);
            var m = p.main; m.simulationSpace = ParticleSystemSimulationSpace.Local; m.startLifetime = .26f; m.startSpeed = -5.5f; m.gravityModifier = 0f;
            var s = p.shape; s.radiusThickness = .2f;
            p.Emit(22);
            Object.Destroy(p.gameObject, .6f);
        }

        /// <summary>The ribbon that follows the thrown glaive, a pounce or a roll.</summary>
        public static TrailRenderer Trail(Transform parent, int element, float width, float time)
        {
            var g = new GameObject("AshmaneTrail"); g.transform.SetParent(parent, false);
            var t = g.AddComponent<TrailRenderer>();
            t.time = time; t.minVertexDistance = .15f; t.sharedMaterial = ember[element]; t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, 0f));
            var c = tint[element]; t.startColor = c; t.endColor = new Color(c.r, c.g, c.b, 0f);
            return t;
        }

        /// <summary>The kick of dust under a leap.</summary>
        public static void Dust(Vector3 at, float scale) => EffectManager.SpawnEffect(dust, new EffectData { origin = at, scale = scale }, true);

        /// <summary>Two thin streaks from the flanks instead of one broad ribbon, which would hide the body from behind.</summary>
        public static GameObject Streaks(Transform parent, Transform sides, int element, float time)
        {
            var g = new GameObject("AshmaneStreaks"); g.transform.SetParent(parent, false); g.transform.rotation = sides ? sides.rotation : parent.rotation;
            foreach (float x in new[] { -.55f, .55f }) { var t = Trail(g.transform, element, .16f, time); t.transform.localPosition = new Vector3(x, -.15f, 0f); }
            return g;
        }

        /// <summary>A local effect without networking, placed freely in the world.</summary>
        public static void Place(GameObject prefab, Vector3 at, Quaternion rotation, float scale, float life = 1.2f, Transform parent = null)
        {
            if (!prefab) return;
            var g = Object.Instantiate(prefab, at, rotation);
            g.transform.localScale *= scale;
            if (parent) g.transform.SetParent(parent, true);
            Object.Destroy(g, life);
        }

        /// <summary>The jaws of a bite, shutting in the same time as the real ones.</summary>
        public static JawSnap Bite(int element, Vector3 at, Quaternion rotation, float scale, float close, float life, Transform parent)
        {
            var g = Object.Instantiate(bite[element], at, rotation); g.transform.localScale *= scale;
            if (parent) g.transform.SetParent(parent, true);
            var j = g.GetComponent<JawSnap>(); j.close = close; j.end = Mathf.Min(.32f, life);
            Object.Destroy(g, j.end + .1f);
            return j;
        }

        static readonly Dictionary<(Texture, Color), Texture> ramps = new Dictionary<(Texture, Color), Texture>();

        /// <summary>A copy of a colour ramp in one hue. Brightness and transparency stay as they were, so the effect keeps its shape.</summary>
        static Texture Ramp(Texture source, Color to)
        {
            if (ramps.TryGetValue((source, to), out var done)) return done;
            var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Graphics.Blit(source, rt); RenderTexture.active = rt;
            var t = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false) { name = source.name + "Ashmane", wrapMode = source.wrapMode, filterMode = source.filterMode, hideFlags = HideFlags.DontUnloadUnusedAsset };
            t.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), lo = Mathf.Min(c.r, Mathf.Min(c.g, c.b)), white = v > 0f ? lo / v : 0f;
                var hue = Color.Lerp(to, Color.white, white * white * .5f);
                px[i] = new Color(hue.r * v, hue.g * v, hue.b * v, c.a);
            }
            t.SetPixels(px); t.Apply(false, true);
            return ramps[(source, to)] = t;
        }

        /// <summary>Recolours a material. Returns true when a ramp carries the colour, in which case everything multiplied on top must stay neutral.</summary>
        static bool Paint(Material m, Color to)
        {
            var ramp = m.HasProperty("_RemapTex") ? m.GetTexture("_RemapTex") : null;
            if (ramp) m.SetTexture("_RemapTex", Ramp(ramp, to));
            foreach (var p in new[] { "_TintColor", "_Color", "_EmissionColor", "_EmColor" })
                if (m.HasProperty(p)) m.SetColor(p, Shift(m.GetColor(p), ramp ? Color.white : to));
            return ramp;
        }

        static Color Shift(Color c, Color to)
        {
            float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), lo = Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            if (v <= 0f || (v - lo) / v < .12f) return c;
            return new Color(to.r * v, to.g * v, to.b * v, c.a);
        }

        static Gradient Shift(Gradient g, Color to)
        {
            if (g == null) return null;
            var n = new Gradient { mode = g.mode };
            n.SetKeys(g.colorKeys.Select(k => new GradientColorKey(Shift(k.color, to), k.time)).ToArray(), g.alphaKeys);
            return n;
        }

        static ParticleSystem.MinMaxGradient Shift(ParticleSystem.MinMaxGradient m, Color to)
        {
            switch (m.mode)
            {
                case ParticleSystemGradientMode.Color: m.color = Shift(m.color, to); break;
                case ParticleSystemGradientMode.TwoColors: m.colorMin = Shift(m.colorMin, to); m.colorMax = Shift(m.colorMax, to); break;
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor: m.gradient = Shift(m.gradient, to); break;
                case ParticleSystemGradientMode.TwoGradients: m.gradientMin = Shift(m.gradientMin, to); m.gradientMax = Shift(m.gradientMax, to); break;
            }
            return m;
        }

        static GameObject Recolor(string address, string name, Color to, bool effect = true)
        {
            var source = Assets.Load<GameObject>(address);
            if (!source) return null;
            var g = source.InstantiateClone(name, false);
            foreach (var r in g.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool ramped = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    mats[i] = new Material(mats[i]);
                    ramped |= Paint(mats[i], to);
                }
                r.sharedMaterials = mats;
                // Solid smoke this close to the camera hides the fight.
                if (mats.Any(m => m && m.shader.name.Contains("Opaque Cloud"))) { r.enabled = false; continue; }
                var over = ramped ? Color.white : to;
                if (r is LineRenderer line) line.colorGradient = Shift(line.colorGradient, over);
                if (r is TrailRenderer trail) trail.colorGradient = Shift(trail.colorGradient, over);
                var ps = r.GetComponent<ParticleSystem>();
                if (!ps) continue;
                var main = ps.main; main.startColor = Shift(main.startColor, over);
                var life = ps.colorOverLifetime; if (life.enabled) life.color = Shift(life.color, over);
                var speed = ps.colorBySpeed; if (speed.enabled) speed.color = Shift(speed.color, over);
                var tr = ps.trails; if (tr.enabled) { tr.colorOverLifetime = Shift(tr.colorOverLifetime, over); tr.colorOverTrail = Shift(tr.colorOverTrail, over); }
            }
            // Omni effects swap in their own materials when they spawn, so those need the colour too.
            foreach (var omni in g.GetComponentsInChildren<OmniEffect>(true))
                foreach (var group in omni.omniEffectGroups)
                    foreach (var e in group.omniEffectElements)
                    {
                        if (!e.particleSystemOverrideMaterial) continue;
                        e.particleSystemOverrideMaterial = new Material(e.particleSystemOverrideMaterial);
                        Paint(e.particleSystemOverrideMaterial, to);
                    }
            foreach (var l in g.GetComponentsInChildren<Light>(true)) { l.color = to; l.intensity *= .15f; l.range *= .6f; }
            if (effect)
            {
                if (!g.GetComponent<EffectComponent>()) g.AddComponent<EffectComponent>().applyScale = true;
                if (!g.GetComponent<VFXAttributes>()) g.AddComponent<VFXAttributes>().vfxPriority = VFXAttributes.VFXPriority.Medium;
                ContentAddition.AddEffect(g);
            }
            return g;
        }

        public static void Spawn(GameObject prefab, Vector3 at, float scale = 1f, bool transmit = true, Vector3? up = null)
        {
            if (!prefab) return;
            EffectManager.SpawnEffect(prefab, new EffectData { origin = at, start = at, scale = scale, rotation = Util.QuaternionSafeLookRotation(up ?? Vector3.up) }, transmit);
        }

        public static void Shockwave(Vector3 at, int element, float radius)
        {
            EffectManager.SpawnEffect(shockwave[element], new EffectData { origin = at, scale = radius, rotation = Quaternion.identity }, true);
        }
    }

    /// <summary>Two burning rings expand around the impact and fade as they reach the edge.</summary>
    public class ShockwaveEffect : MonoBehaviour
    {
        const float Duration = .48f, EchoDelay = .09f;
        static readonly int AlphaBoost = Shader.PropertyToID("_AlphaBoost");
        public MeshRenderer front, echo;
        EffectComponent effect;
        MaterialPropertyBlock properties;
        float radius, age;

        internal static GameObject Prefab(int element, Mesh mesh)
        {
            var g = Build.Empty("AshmaneShockwave" + element);
            var wave = g.AddComponent<ShockwaveEffect>();
            MeshRenderer Ring(string name)
            {
                var child = new GameObject(name);
                child.transform.SetParent(g.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Vfx.streak[element];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                return renderer;
            }
            wave.front = Ring("Front");
            wave.echo = Ring("Echo");
            g.AddComponent<EffectComponent>().applyScale = false;
            g.AddComponent<VFXAttributes>().vfxPriority = VFXAttributes.VFXPriority.Medium;
            g.AddComponent<DestroyOnTimer>().duration = Duration + EchoDelay;
            ContentAddition.AddEffect(g);
            return g;
        }

        internal static Mesh RingMesh()
        {
            const int Segments = 64;
            var vertices = new Vector3[(Segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var triangles = new int[Segments * 6];
            for (int i = 0; i <= Segments; i++)
            {
                float angle = i * (2f * Mathf.PI / Segments);
                var outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                int v = i * 2;
                vertices[v] = outward * .87f + Vector3.up * .034f;
                vertices[v + 1] = outward + Vector3.up * .008f;
                uv[v] = new Vector2(.78f, 0f);
                uv[v + 1] = new Vector2(.78f, 1f);
                colors[v] = colors[v + 1] = Color.white;
                if (i == Segments) continue;
                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            var mesh = new Mesh { name = "AshmaneShockwaveRing", vertices = vertices, uv = uv, colors = colors, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void Awake()
        {
            effect = GetComponent<EffectComponent>();
            properties = new MaterialPropertyBlock();
        }

        void OnEnable()
        {
            age = 0f;
            front.enabled = echo.enabled = false;
        }

        void Update()
        {
            if (age == 0f) radius = effect.effectData.scale;
            age += Time.deltaTime;
            Draw(front, age / Duration, radius, 3f);
            Draw(echo, (age - EchoDelay) / Duration, radius * .8f, 1.75f);
        }

        void Draw(MeshRenderer ring, float t, float reach, float brightness)
        {
            ring.enabled = t >= 0f && t < 1f;
            if (!ring.enabled) return;
            float remaining = 1f - t;
            ring.transform.localScale = Vector3.one * Mathf.Lerp(.08f, 1f, 1f - remaining * remaining) * reach;
            properties.SetFloat(AlphaBoost, brightness * remaining);
            ring.SetPropertyBlock(properties);
        }
    }

    /// <summary>Closes the fangs of a bite and lets them burn out. It never grows past the size it was placed with.</summary>
    public class JawSnap : MonoBehaviour
    {
        public Transform upper, lower;
        public float close = .09f, end = .32f;
        float age; MaterialPropertyBlock block; Renderer[] rows; float boost;

        void Start() { rows = GetComponentsInChildren<Renderer>(); block = new MaterialPropertyBlock(); boost = rows[0].sharedMaterial.GetFloat("_AlphaBoost"); Pose(); }
        void Update() { age += Time.deltaTime; Pose(); }

        /// <summary>The next strike has begun.</summary>
        public void Fade() => end = Mathf.Min(end, Mathf.Max(age, close * .5f) + .05f);

        void Pose()
        {
            float t = Mathf.Clamp01(age / close), open = Mathf.Lerp(48f, 6f, t * t);
            // A bite hinges at the back; the lower row is the upper one turned over.
            upper.localRotation = Quaternion.Euler(-open, 0f, 0f); lower.localRotation = Quaternion.Euler(open, 0f, 180f);
            upper.localPosition = new Vector3(0f, .3f, -.5f); lower.localPosition = new Vector3(0f, -.3f, -.5f);
            block.SetFloat("_AlphaBoost", boost * Mathf.Clamp01((end - age) / (Mathf.Max(end - close, .02f) * .7f)));
            foreach (var r in rows) { r.SetPropertyBlock(block); r.enabled = age < end; }
        }
    }
}
