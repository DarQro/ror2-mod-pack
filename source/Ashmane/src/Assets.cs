using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using RoR2;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;

namespace Ashmane
{
    /// <summary>Loads the models, textures and icons embedded in this DLL and builds Unity assets from them at runtime.</summary>
    internal static class Assets
    {
        static readonly Dictionary<string, UnityEngine.Object> cache = new Dictionary<string, UnityEngine.Object>();

        public static T Load<T>(string address) where T : UnityEngine.Object
        {
            var asset = Addressables.LoadAssetAsync<T>(address).WaitForCompletion();
            if (!asset) Log.Error("Missing game asset: " + address);
            return asset;
        }

        public static byte[] Bytes(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new FileNotFoundException("Embedded asset not found: " + name);
                using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
        }

        public static Texture2D Texture(string file, bool mips = true)
        {
            if (cache.TryGetValue(file, out var hit)) return (Texture2D)hit;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, mips) { name = System.IO.Path.GetFileNameWithoutExtension(file), wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = mips ? 4 : 1 };
            if (!t.LoadImage(Bytes(file), false)) Log.Error("Could not decode " + file);
            if (mips && t.width % 4 == 0 && t.height % 4 == 0) t.Compress(true);
            t.Apply(false, true);
            cache[file] = t;
            return t;
        }

        public static Sprite Sprite(string file)
        {
            string key = "sprite:" + file;
            if (cache.TryGetValue(key, out var hit)) return (Sprite)hit;
            var t = Texture(file, false);
            var s = UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100f);
            s.name = t.name;
            cache[key] = s;
            return s;
        }

        /// <summary>Reads an .lmsh model. For skinned models, bone indices are remapped onto <paramref name="bones"/> by name.</summary>
        public static Mesh Mesh(string file, Transform[] bones = null)
        {
            string key = "mesh:" + file + (bones == null ? "" : ":" + string.Join("|", Array.ConvertAll(bones, b => b ? b.name : "-")).GetHashCode());
            if (cache.TryGetValue(key, out var hit)) return (Mesh)hit;
            using (var r = new BinaryReader(new MemoryStream(Bytes(file))))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(5)) != "LMSH1") throw new InvalidDataException(file);
                r.ReadByte();
                int nv = r.ReadInt32(), ni = r.ReadInt32(), nb = r.ReadInt32();
                bool rigged = nb > 0;
                var remap = new int[nb];
                var lost = new string[nb];
                Matrix4x4[] bind = rigged ? new Matrix4x4[bones.Length] : null;
                if (rigged) for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.identity;
                for (int i = 0; i < nb; i++)
                {
                    string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadUInt16()));
                    var m = new Matrix4x4();
                    for (int row = 0; row < 4; row++) for (int col = 0; col < 4; col++) m[row, col] = r.ReadSingle();
                    int idx = Array.FindIndex(bones, b => b && b.name == name);
                    // Helper bones are exported too and may be named differently in the game; that only matters if the skin uses them.
                    if (idx < 0) { lost[i] = name; continue; }
                    remap[i] = idx;
                    bind[idx] = m;
                }
                var pos = new Vector3[nv]; var nrm = new Vector3[nv]; var uv = new Vector2[nv];
                var bw = rigged ? new BoneWeight[nv] : null;
                for (int i = 0; i < nv; i++)
                {
                    pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    nrm[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    if (!rigged) continue;
                    var w = new BoneWeight { weight0 = r.ReadSingle(), weight1 = r.ReadSingle(), weight2 = r.ReadSingle(), weight3 = r.ReadSingle() };
                    int Bone(float weight)
                    {
                        int b = r.ReadUInt16();
                        if (weight > 0f && lost[b] != null) { Log.Error($"{file}: bone '{lost[b]}' is missing from the rig"); lost[b] = null; }
                        return remap[b];
                    }
                    w.boneIndex0 = Bone(w.weight0); w.boneIndex1 = Bone(w.weight1); w.boneIndex2 = Bone(w.weight2); w.boneIndex3 = Bone(w.weight3);
                    bw[i] = w;
                }
                var tri = new int[ni];
                for (int i = 0; i < ni; i++) tri[i] = r.ReadInt32();
                var mesh = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(file), indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.vertices = pos; mesh.normals = nrm; mesh.uv = uv; mesh.triangles = tri;
                if (rigged) { mesh.boneWeights = bw; mesh.bindposes = bind; }
                mesh.RecalculateBounds();
                mesh.RecalculateTangents();
                cache[key] = mesh;
                return mesh;
            }
        }

        /// <summary>A thin lit edge, through the standard shader's own rim settings.</summary>
        public static void Rim(Material m, Color c)
        {
            if (!m.HasProperty("_FresnelRamp") || m.IsKeywordEnabled("FRESNEL_EMISSION")) return;
            var t = new Texture2D(64, 2, TextureFormat.RGBA32, false) { name = "texAshmaneRim", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
            for (int x = 0; x < 64; x++) { float v = Mathf.Pow(x / 63f, 2f); for (int y = 0; y < 2; y++) t.SetPixel(x, y, new Color(c.r * v, c.g * v, c.b * v, 1f)); }
            t.Apply(false, true);
            m.EnableKeyword("FRESNEL_EMISSION"); m.SetFloat("_FEON", 1f);
            m.SetTexture("_FresnelRamp", t); m.SetFloat("_FresnelPower", 4.5f); m.SetFloat("_FresnelBoost", .35f);
        }

        static Shader standard;
        /// <summary>Standard Risk of Rain 2 lit material from a baked colour and emission texture.</summary>
        public static Material Material(string name, float emission = 1.6f, float smoothness = .45f, float specular = .18f)
        {
            string key = "mat:" + name;
            if (cache.TryGetValue(key, out var hit)) return (Material)hit;
            if (!standard) standard = Load<Shader>("RoR2/Base/Shaders/HGStandard.shader");
            if (!standard) standard = LegacyResourcesAPI.Load<Shader>("Shaders/Deferred/HGStandard");
            var m = new Material(standard) { name = "mat" + name };
            m.SetColor("_Color", Color.white);
            m.SetTexture("_MainTex", Texture(name + "_d.png"));
            m.SetTexture("_EmTex", Texture(name + "_e.png"));
            m.SetColor("_EmColor", Color.white);
            m.SetFloat("_EmPower", emission);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_SpecularStrength", specular);
            m.SetFloat("_SpecularExponent", 3.5f);
            m.SetFloat("_ForceSpecOn", 1f);
            m.EnableKeyword("DITHER");
            m.SetFloat("_DitherOn", 1f);
            m.SetFloat("_RampInfo", 0f);
            m.SetFloat("_Cull", 2f);
            cache[key] = m;
            return m;
        }
    }
}
