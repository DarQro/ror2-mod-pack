using System;
using System.Collections.Generic;
using System.Linq;
using EntityStates;
using R2API;
using RoR2;
using RoR2.Skills;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ashmane
{
    /// <summary>Shared helpers for turning cloned vanilla rigs into the mod's characters.</summary>
    internal static class Build
    {
        static Transform holder;
        /// <summary>A blank prefab: an active object under an inactive, persistent parent.</summary>
        public static GameObject Empty(string name)
        {
            if (!holder)
            {
                var h = new GameObject("AshmanePrefabs");
                h.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(h);
                holder = h.transform;
            }
            var g = new GameObject(name);
            g.transform.SetParent(holder, false);
            return g;
        }

        public static Transform Child(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        /// <summary>Hides the vanilla renderers and binds our mesh to the original skeleton.</summary>
        public static SkinnedMeshRenderer Rebind(CharacterModel model, string rendererName, string mesh, Transform[] order = null)
        {
            var root = model.transform;
            var smr = Child(root, rendererName).GetComponent<SkinnedMeshRenderer>();
            var bones = order == null ? smr.bones : order.Select(o => o ? smr.bones.FirstOrDefault(b => b && b.name == o.name) ?? Child(root, o.name) : null).ToArray();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (r != smr) { r.enabled = false; if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) r.gameObject.SetActive(false); }
            // The rig's own lights (the Mercenary's blue blade) should glow in our colours.
            foreach (var l in root.GetComponentsInChildren<Light>(true)) l.color = new Color(1f, .5f, .18f);
            smr.bones = bones;
            smr.sharedMesh = Assets.Mesh(mesh, bones);
            smr.localBounds = new Bounds(new Vector3(0f, 1f, 0f), Vector3.one * 5f);
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.enabled = true;
            return smr;
        }

        public static MeshRenderer Prop(CharacterModel model, string bone, string name, string mesh, Quaternion rotation, Vector3 position = default)
        {
            var g = new GameObject(name) { layer = model.gameObject.layer };
            g.transform.SetParent(Child(model.transform, bone), false);
            g.transform.localPosition = position; g.transform.localRotation = rotation;
            g.AddComponent<MeshFilter>().sharedMesh = Assets.Mesh(mesh);
            return g.AddComponent<MeshRenderer>();
        }

        public static CharacterModel.RendererInfo Info(Renderer r, Material m)
        {
            r.sharedMaterial = m;
            return new CharacterModel.RendererInfo { renderer = r, defaultMaterial = m, defaultShadowCastingMode = ShadowCastingMode.On, ignoreOverlays = false };
        }

        /// <summary>Replaces the vanilla skins with Cinder and Boreal. Each part is (renderer, texture set name with {0} for the skin).</summary>
        public static SkinDef[] SkinPair(CharacterModel model, params (Renderer r, string tex)[] parts)
        {
            var skins = new SkinDef[2];
            string[] key = { "cinder", "boreal" };
            Color[][] icon = {
                new[] { new Color(.16f, .14f, .14f), new Color(1f, .45f, .12f), new Color(.42f, .10f, .08f), new Color(.62f, .50f, .36f) },
                new[] { new Color(.14f, .16f, .20f), new Color(.45f, .85f, 1f), new Color(.16f, .24f, .40f), new Color(.78f, .84f, .90f) } };
            for (int i = 0; i < 2; i++)
            {
                var c = icon[i];
                skins[i] = R2API.Skins.CreateNewSkinDef(new SkinDefParamsInfo
                {
                    Name = "skinAshmane" + (i == 0 ? "Cinder" : "Boreal"),
                    NameToken = i == 0 ? "ASHMANE_SKIN_CINDER" : "ASHMANE_SKIN_BOREAL",
                    Icon = R2API.Skins.CreateSkinIcon(c[0], c[1], c[2], c[3]),
                    RootObject = model.gameObject,
                    BaseSkins = Array.Empty<SkinDef>(),
                    RendererInfos = parts.Select(p => new CharacterModel.RendererInfo { renderer = p.r, defaultMaterial = Assets.Material(string.Format(p.tex, key[i])), defaultShadowCastingMode = ShadowCastingMode.On }).ToArray()
                });
            }
            Wear(model.GetComponent<ModelSkinController>() ?? model.gameObject.AddComponent<ModelSkinController>(), skins);
            return skins;
        }

        /// <summary>Uses our skins and drops the vanilla effects the rig would otherwise attach to itself on spawn.</summary>
        public static void Wear(ModelSkinController ctl, SkinDef[] skins)
        {
            ctl.skins = skins;
            ctl.prefabInstantiationDatas = Array.Empty<ModelSkinController.AsyncPrefabInstantiationData>();
        }

        public static T Skill<T>(string id, Type state, string machine, float cooldown, string icon, InterruptPriority priority = InterruptPriority.Skill, bool combat = true, bool sprintStop = true, params string[] keywords) where T : SkillDef
        {
            var d = ScriptableObject.CreateInstance<T>();
            ((ScriptableObject)d).name = "sdAshmane" + id;
            d.skillName = "Ashmane" + id;
            d.skillNameToken = "ASHMANE_SKILL_" + id.ToUpperInvariant() + "_NAME";
            d.skillDescriptionToken = "ASHMANE_SKILL_" + id.ToUpperInvariant() + "_DESC";
            d.keywordTokens = keywords;
            d.icon = icon == null ? null : Assets.Sprite("skill_" + icon + ".png");
            d.activationState = new SerializableEntityStateType(state);
            d.activationStateMachineName = machine;
            d.baseRechargeInterval = cooldown;
            d.interruptPriority = priority;
            d.isCombatSkill = combat;
            d.cancelSprintingOnActivation = sprintStop;
            d.mustKeyPress = false;
            if (cooldown <= 0f) { d.baseRechargeInterval = 0f; d.stockToConsume = 0; d.requiredStock = 1; }
            ContentAddition.AddSkillDef(d);
            if (state.Namespace != null && state.Namespace.StartsWith("Ashmane")) ContentAddition.AddEntityState(state, out _);
            return d;
        }

        public static GenericSkill Slot(GameObject body, string name, string title, params SkillDef[] variants)
        {
            var f = ScriptableObject.CreateInstance<SkillFamily>();
            ((ScriptableObject)f).name = "sf" + body.name + name;
            f.variants = variants.Select(v => new SkillFamily.Variant { skillDef = v, viewableNode = new ViewablesCatalog.Node(v.skillNameToken, false, null) }).ToArray();
            ContentAddition.AddSkillFamily(f);
            var g = body.AddComponent<GenericSkill>();
            g.skillName = name;
            g._skillFamily = f;
            if (title != null) g.loadoutTitleToken = title;
            return g;
        }

        public static void ClearSkills(GameObject body)
        {
            foreach (var g in body.GetComponents<GenericSkill>()) UnityEngine.Object.DestroyImmediate(g);
        }

        public static void Machine(GameObject body, string name, Type main, Type initial = null)
        {
            var e = body.GetComponents<EntityStateMachine>().FirstOrDefault(x => x.customName == name);
            if (!e) { Log.Error($"{body.name} has no '{name}' state machine"); return; }
            e.mainStateType = new SerializableEntityStateType(main);
            if (initial != null) e.initialStateType = new SerializableEntityStateType(initial);
        }
    }
}
