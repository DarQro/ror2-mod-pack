using UnityEngine;
using UnityEngine.UI;

namespace Ashmane
{
    /// <summary>The timing bar under the crosshair while the glaive returns.</summary>
    public class CatchBar : MonoBehaviour
    {
        const float Width = 190f, Height = 7f;
        public FormController owner;
        public RectTransform good, perfect, cursor;
        public Image cursorImage, perfectImage;
        public Image[] pips;
        public CanvasGroup group;
        static GameObject prefab;

        public static GameObject Prefab => prefab ? prefab : prefab = Make();

        internal static Image Box(Transform parent, string name, Color c, Vector2 size, Vector2 at, float turn = 0f)
        {
            var g = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var r = (RectTransform)g.transform; r.SetParent(parent, false);
            r.sizeDelta = size; r.anchoredPosition = at; r.localEulerAngles = new Vector3(0f, 0f, turn);
            var i = g.AddComponent<Image>(); i.color = c; i.raycastTarget = false;
            return i;
        }

        static GameObject Make()
        {
            var g = Build.Empty("AshmaneCatchBar"); g.layer = 5;
            var r = g.AddComponent<RectTransform>(); r.sizeDelta = new Vector2(Width, 20f); r.anchoredPosition = new Vector2(0f, -64f);
            var b = g.AddComponent<CatchBar>();
            b.group = g.AddComponent<CanvasGroup>(); b.group.interactable = b.group.blocksRaycasts = false;
            Color iron = new Color(.62f, .56f, .46f, .95f);
            Box(g.transform, "Frame", iron, new Vector2(Width + 4f, Height + 4f), Vector2.zero);
            Box(g.transform, "Back", new Color(.05f, .045f, .05f, .95f), new Vector2(Width, Height), Vector2.zero);
            Box(g.transform, "EndL", iron, new Vector2(9f, 9f), new Vector2(-Width * .5f - 3f, 0f), 45f);
            Box(g.transform, "EndR", iron, new Vector2(9f, 9f), new Vector2(Width * .5f + 3f, 0f), 45f);
            b.good = Box(g.transform, "Good", new Color(.45f, .4f, .36f, 1f), new Vector2(10f, Height), Vector2.zero).rectTransform;
            b.perfectImage = Box(g.transform, "Perfect", Color.white, new Vector2(10f, Height), Vector2.zero); b.perfect = b.perfectImage.rectTransform;
            b.cursorImage = Box(g.transform, "Cursor", Color.white, new Vector2(3f, Height + 12f), Vector2.zero); b.cursor = b.cursorImage.rectTransform;
            b.pips = new Image[FormController.MaxChain];
            for (int i = 0; i < b.pips.Length; i++) b.pips[i] = Box(g.transform, "Pip" + i, iron, new Vector2(7f, 7f), new Vector2((i - 2) * 15f, -16f), 45f);
            return g;
        }

        float frozenAt = -1f;

        void Update()
        {
            if (!owner) return;
            var hot = Vfx.tint[owner.Element];
            float X(float seconds) => (seconds / FormController.FlightTime - .5f) * Width;
            if (owner.Verdict < 0)
            {
                float per = Width / FormController.FlightTime, half = owner.HalfWindow;
                perfect.sizeDelta = new Vector2(half * 2f * per, Height); good.sizeDelta = new Vector2((half + FormController.GoodMargin) * 2f * per, Height);
                perfect.anchoredPosition = good.anchoredPosition = new Vector2(X(FormController.WindowCentre), 0f);
                perfectImage.color = Color.Lerp(hot, Color.white, owner.Heated ? .6f : .25f);
                cursorImage.color = owner.Heated ? Color.Lerp(hot, Color.white, .5f) : Color.white;
            }
            else
            {
                if (frozenAt < 0f) frozenAt = Time.time;
                float t = Time.time - frozenAt;
                cursorImage.color = owner.Verdict == 2 ? Color.white : owner.Verdict == 1 ? new Color(1f, .85f, .5f) : new Color(1f, .15f, .1f);
                if (owner.Verdict == 2) { perfectImage.color = Color.Lerp(Color.white, hot, t * 4f); transform.localScale = Vector3.one * (1f + .18f * Mathf.Clamp01(1f - t * 5f)); }
                if (owner.Verdict == 0) perfectImage.color = new Color(.3f, .27f, .27f);
                group.alpha = owner.Verdict == 0 ? .75f : Mathf.Clamp01(1.4f - t * 4f);
            }
            float progress = owner.Verdict < 0 ? owner.Progress : owner.VerdictProgress;
            cursor.anchoredPosition = new Vector2((progress - .5f) * Width, 0f);
            for (int i = 0; i < pips.Length; i++) pips[i].color = i < owner.chain ? Color.Lerp(hot, Color.white, owner.Heated ? .65f : .3f) : new Color(.16f, .14f, .14f, .95f);
        }
    }
}
