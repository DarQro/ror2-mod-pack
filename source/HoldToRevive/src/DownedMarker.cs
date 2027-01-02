using RoR2;
using RoR2.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace HoldToRevive
{
    /// <summary>Ring and beam in the world, plus a floating name, prompt and progress bar on screen.</summary>
    internal sealed class DownedMarker
    {
        private const int RingPoints = 48;
        private const float BeamHeight = 25f;
        private const float BarWidth = 220f;

        private static readonly Color DownedColor = new Color(1f, 0.32f, 0.28f, 0.9f);
        private static readonly Color RevivingColor = new Color(0.45f, 1f, 0.55f, 0.9f);

        private static Material lineMaterial;
        private static Canvas canvas;

        private readonly uint masterId;
        private readonly Vector3 position;
        private readonly GameObject world;
        private readonly LineRenderer ring;
        private readonly LineRenderer beam;
        private readonly RectTransform label;
        private readonly TextMeshProUGUI text;
        private readonly GameObject bar;
        private readonly RectTransform barFill;

        private string playerName;
        private float elapsed;
        private float remaining;
        private string interactGlyph = "";
        private float glyphTimer;

        public DownedMarker(Transform parent, uint masterId, Vector3 position, float radius)
        {
            this.masterId = masterId;
            this.position = position;

            world = new GameObject("DownedMarker");
            world.transform.SetParent(parent, worldPositionStays: false);
            ring = CreateLine("Ring", 0.12f);
            ring.loop = true;
            ring.positionCount = RingPoints;
            for (int i = 0; i < RingPoints; i++)
            {
                float angle = i * Mathf.PI * 2f / RingPoints;
                ring.SetPosition(i, ProjectToGround(
                    position + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius)));
            }
            beam = CreateLine("Beam", 0.3f);
            beam.positionCount = 2;
            beam.SetPosition(0, position);
            beam.SetPosition(1, position + Vector3.up * BeamHeight);

            label = CreateRect("DownedLabel", GetCanvas(parent).transform, new Vector2(500f, 70f));
            label.pivot = new Vector2(0.5f, 0f);

            text = CreateRect("Text", label, new Vector2(500f, 56f)).gameObject.AddComponent<HGTextMeshProUGUI>();
            text.rectTransform.anchoredPosition = new Vector2(0f, 10f);
            text.alignment = TextAlignmentOptions.Bottom;
            text.fontSize = 22f;
            text.raycastTarget = false;

            RectTransform barRect = CreateRect("Bar", label, new Vector2(BarWidth, 8f));
            barRect.anchoredPosition = new Vector2(0f, -30f);
            AddImage(barRect, new Color(0f, 0f, 0f, 0.65f));
            bar = barRect.gameObject;
            barFill = CreateRect("Fill", barRect, Vector2.zero);
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = new Vector2(0f, 1f);
            barFill.offsetMin = Vector2.zero;
            barFill.offsetMax = Vector2.zero;
            AddImage(barFill, RevivingColor);

            SetColor(DownedColor);
            bar.SetActive(false);
        }

        public void SetElapsed(float serverElapsed)
        {
            // The bar advances locally between updates; only correct it when it is visibly off.
            if (serverElapsed <= 0f || Mathf.Abs(serverElapsed - elapsed) > 0.35f)
            {
                elapsed = serverElapsed;
            }
        }

        public void SetRemaining(float serverRemaining)
        {
            remaining = serverRemaining;
        }

        public void Update(Camera camera, LocalUser user, float holdSeconds, bool inRange)
        {
            bool reviving = elapsed > 0f;
            if (reviving)
            {
                elapsed = Mathf.Min(elapsed + Time.deltaTime, holdSeconds);
            }
            else
            {
                // Counts down locally between the host's updates.
                remaining = Mathf.Max(0f, remaining - Time.deltaTime);
            }
            SetColor(reviving ? RevivingColor : DownedColor);

            Vector3 viewport = camera ? camera.WorldToViewportPoint(position + Vector3.up * 2f) : Vector3.back;
            bool visible = viewport.z > 0f;
            if (label.gameObject.activeSelf != visible)
            {
                label.gameObject.SetActive(visible);
            }
            if (!visible)
            {
                return;
            }

            Rect view = camera.rect;
            label.position = new Vector3(
                (view.x + viewport.x * view.width) * Screen.width,
                (view.y + viewport.y * view.height) * Screen.height,
                0f);

            if (bar.activeSelf != reviving)
            {
                bar.SetActive(reviving);
            }
            barFill.anchorMax = new Vector2(Mathf.Clamp01(elapsed / holdSeconds), 1f);

            string name = GetPlayerName();
            if (reviving)
            {
                text.text = $"Reviving {name}  {Mathf.Max(0f, holdSeconds - elapsed):0.0}s";
            }
            else if (inRange)
            {
                text.text = $"Hold <style=cKeyBinding>{GetInteractGlyph(user)}</style> to revive {name}  ({Mathf.CeilToInt(remaining)}s left)";
            }
            else
            {
                text.text = $"{name}  {Vector3.Distance(camera.transform.position, position):0}m  {Mathf.CeilToInt(remaining)}s";
            }
        }

        public void Destroy()
        {
            Object.Destroy(world);
            if (label)
            {
                Object.Destroy(label.gameObject);
            }
        }

        private string GetPlayerName()
        {
            if (string.IsNullOrEmpty(playerName))
            {
                GameObject masterObject = ClientScene.FindLocalObject(new NetworkInstanceId(masterId));
                PlayerCharacterMasterController player = masterObject
                    ? masterObject.GetComponent<PlayerCharacterMasterController>()
                    : null;
                playerName = player ? player.GetDisplayName() : null;
            }
            return string.IsNullOrEmpty(playerName) ? "teammate" : playerName;
        }

        private string GetInteractGlyph(LocalUser user)
        {
            glyphTimer -= Time.unscaledDeltaTime;
            if (glyphTimer <= 0f && user.eventSystem)
            {
                glyphTimer = 0.5f;
                interactGlyph = Glyphs.GetGlyphString(user.eventSystem, "Interact");
            }
            return interactGlyph;
        }

        private void SetColor(Color color)
        {
            ring.startColor = color;
            ring.endColor = color;
            beam.startColor = color;
            beam.endColor = new Color(color.r, color.g, color.b, 0f);
        }

        private static Vector3 ProjectToGround(Vector3 point)
        {
            Vector3 lift = Vector3.up * 0.15f;
            return Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 7f,
                LayerIndex.world.mask, QueryTriggerInteraction.Ignore)
                ? hit.point + lift
                : point + lift;
        }

        private LineRenderer CreateLine(string name, float width)
        {
            if (!lineMaterial)
            {
                Shader shader = Shader.Find("Sprites/Default");
                lineMaterial = shader ? new Material(shader) : new Material(Canvas.GetDefaultCanvasMaterial());
            }
            GameObject lineObject = new GameObject(name);
            lineObject.transform.SetParent(world.transform, worldPositionStays: false);
            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static Canvas GetCanvas(Transform parent)
        {
            if (!canvas)
            {
                GameObject canvasObject = new GameObject("HoldToReviveCanvas");
                canvasObject.transform.SetParent(parent, worldPositionStays: false);
                canvas = canvasObject.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = -100;
                CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 1f;
            }
            return canvas;
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 size)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, worldPositionStays: false);
            rect.sizeDelta = size;
            return rect;
        }

        private static void AddImage(RectTransform rect, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }
    }
}
