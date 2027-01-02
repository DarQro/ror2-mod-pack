using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RoR2;
using RoR2.ExpansionManagement;
using RoR2.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ItemQueue
{
    /// The item queue editor while Artifact of Foresight is on. In the lobby it edits the saved queue.
    /// During a run its button is on the scoreboard, and it edits what is left of this run's queue.
    internal sealed class QueuePanel : MonoBehaviour
    {
        private static readonly Color Dim = new Color(0f, 0f, 0f, 0.75f);
        private static readonly Color Back = new Color(0.075f, 0.09f, 0.13f, 0.98f);
        private static readonly Color Well = new Color(0f, 0f, 0f, 0.35f);
        private static readonly Color Muted = new Color(0.68f, 0.72f, 0.8f);
        private const float Chip = 64f, Cell = 84f, Gap = 8f;

        private sealed class Tab
        {
            public string name;
            public Color color;
            public PickupIndex[] items;
            public TextMeshProUGUI label;
            public Image underline;
        }

        private HUD hud; // null in the lobby
        private int shownVersion;
        private GameObject template;
        private GameObject openButton;
        private Action<string> setOpenLabel;
        private Transform savedRuns;
        private Vector2 home;
        private GameObject root;
        private RectTransform chips;
        private RectTransform grid;
        private TextMeshProUGUI queueLabel;
        private TextMeshProUGUI emptyLabel;
        private readonly List<Tab> tabs = new List<Tab>();
        private readonly List<KeyValuePair<PickupIndex, TextMeshProUGUI>> counts = new List<KeyValuePair<PickupIndex, TextMeshProUGUI>>();
        private Tab current;
        private List<PickupIndex> queue;

        [HarmonyPatch]
        internal static class Patches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(CharacterSelectController), nameof(CharacterSelectController.Awake))]
            private static void LobbyOpened(CharacterSelectController __instance)
            {
                try { __instance.gameObject.AddComponent<QueuePanel>().Build(); }
                catch (Exception e) { ItemQueuePlugin.Log.LogError($"Could not add the Item queue button: {e}"); }
            }
        }

        [HarmonyPatch]
        internal static class RunPatches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(HUD), nameof(HUD.Awake))]
            private static void HudCreated(HUD __instance)
            {
                try { __instance.gameObject.AddComponent<QueuePanel>().BuildForRun(__instance); }
                catch (Exception e) { ItemQueuePlugin.Log.LogError($"Could not add the Edit item queue button: {e}"); }
            }
        }

        private static bool ArtifactSelected
        {
            get
            {
                if (!PreGameController.instance) return false;
                RuleDef rule = RuleCatalog.FindRuleDef("Artifacts." + ItemQueuePlugin.Foresight.cachedName);
                return rule != null && PreGameController.instance.readOnlyRuleBook.GetRuleChoice(rule).localName == "On";
            }
        }

        private void Build()
        {
            queue = Queue.LoadSaved();
            template = transform.GetChild(2).GetChild(4).GetChild(0).gameObject;
            openButton = MakeButton(template.transform.parent, "Item queue", Open).gameObject;
            openButton.name = "[ItemQueue] Item queue";
            LanguageTextMeshController label = openButton.GetComponentInChildren<LanguageTextMeshController>(true);
            setOpenLabel = text => label.token = text;
            RectTransform rect = openButton.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1.5f);
            home = rect.anchoredPosition;
            openButton.SetActive(false);
            UpdateOpenLabel();
        }

        private void BuildForRun(HUD owner)
        {
            hud = owner;
            queue = new List<PickupIndex>();
            // Below the scoreboard, which already shows the cursor while it is open.
            MPButton button = TextButton(hud.scoreboardPanel.transform, "", Open, out TextMeshProUGUI label);
            ColorBlock colors = button.colors;
            colors.normalColor = Back;
            colors.highlightedColor = colors.selectedColor = new Color(0.2f, 0.24f, 0.33f, 1f);
            button.colors = colors;
            openButton = button.gameObject;
            openButton.name = "[ItemQueue] Edit item queue";
            Place(openButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-150, -56), new Vector2(150, -8));
            setOpenLabel = text => label.text = text;
            openButton.SetActive(false);
        }

        private void UpdateInRun()
        {
            bool show = ItemQueuePlugin.ForesightOn && Queue.Version > 0 && hud.localUserViewer != null &&
                hud.localUserViewer == LocalUserManager.GetFirstLocalUser();
            if (openButton.activeSelf != show) openButton.SetActive(show);
            if (show && shownVersion != Queue.Version)
            {
                shownVersion = Queue.Version;
                queue = Queue.Mine;
                UpdateOpenLabel();
                if (root && root.activeSelf) Refresh();
            }
            if (root && root.activeSelf && (!show || !hud.scoreboardPanel.activeSelf)) Close();
        }

        private void Update()
        {
            if (!openButton) return;
            if (hud) { UpdateInRun(); return; }
            bool show = ArtifactSelected && !Run.instance;
            if (openButton.activeSelf != show) openButton.SetActive(show);
            if (show)
            {
                // The row above Back: ProperSave's Load, then RunKeeper's Saved runs for the host, then this.
                if (!savedRuns) savedRuns = template.transform.parent.Find("[RunKeeper] Saved runs");
                RectTransform rect = openButton.GetComponent<RectTransform>();
                int places = savedRuns && savedRuns.gameObject.activeSelf ? 2 : 1;
                rect.anchoredPosition = home + Vector2.left * ((rect.rect.width + 12f) * places);
            }
            if (!root || !root.activeSelf) return;
            if (!show || Input.GetKeyDown(KeyCode.Escape)) Close();
        }

        private void Open()
        {
            if (!root) BuildPanel();
            root.SetActive(true);
            root.transform.SetAsLastSibling();
            Show(current ?? tabs[0]);
        }

        private void Close()
        {
            if (root) root.SetActive(false);
            // The game treats a selected button as an open menu, even a hidden one, and would hold the player still.
            MPEventSystem events = hud && hud.localUserViewer != null ? hud.localUserViewer.eventSystem : null;
            if (events && events.currentSelectedGameObject && !events.currentSelectedGameObject.activeInHierarchy) events.SetSelectedGameObject(null);
        }

        // ---- contents ----

        private static IEnumerable<Tab> MakeTabs()
        {
            Tab Make(string name, ColorCatalog.ColorIndex color, params PickupIndex[][] groups) => new Tab
            {
                name = name,
                color = ColorCatalog.GetColor(color),
                items = groups.Where(g => g != null).SelectMany(g => g).Where(IsListed).ToArray(),
            };
            yield return Make("Common", ColorCatalog.ColorIndex.Tier1Item, PickupTransmutationManager.itemTier1Group);
            yield return Make("Uncommon", ColorCatalog.ColorIndex.Tier2Item, PickupTransmutationManager.itemTier2Group);
            yield return Make("Legendary", ColorCatalog.ColorIndex.Tier3Item, PickupTransmutationManager.itemTier3Group);
            yield return Make("Boss", ColorCatalog.ColorIndex.BossItem, PickupTransmutationManager.itemTierBossGroup, PickupTransmutationManager.equipmentBossGroup);
            yield return Make("Lunar", ColorCatalog.ColorIndex.LunarItem, PickupTransmutationManager.itemTierLunarGroup, PickupTransmutationManager.equipmentLunarGroup);
            yield return Make("Void", ColorCatalog.ColorIndex.VoidItem, PickupTransmutationManager.itemVoidTier1Group, PickupTransmutationManager.itemVoidTier2Group,
                PickupTransmutationManager.itemVoidTier3Group, PickupTransmutationManager.itemVoidBossGroup);
            yield return Make("Equipment", ColorCatalog.ColorIndex.Equipment, PickupTransmutationManager.equipmentNormalGroup);
        }

        private static bool IsListed(PickupIndex p)
        {
            ItemDef item = ItemCatalog.GetItemDef(PickupCatalog.GetPickupDef(p).itemIndex);
            return !item || !item.hidden;
        }

        private static bool ExpansionOn(PickupDef def)
        {
            if (Run.instance) return Run.instance.IsPickupAvailable(def.pickupIndex);
            ExpansionDef expansion = def.requiredExpansion;
            return !expansion || expansion.enabledChoice == null || !PreGameController.instance ||
                PreGameController.instance.readOnlyRuleBook.IsChoiceActive(expansion.enabledChoice);
        }

        private static bool Unlocked(PickupDef def) =>
            Run.instance || !def.unlockableDef || LocalUserManager.readOnlyLocalUsersList.Any(u => u.userProfile.HasUnlockable(def.unlockableDef));

        private void Show(Tab tab)
        {
            current = tab;
            foreach (Transform child in grid) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            counts.Clear();
            foreach (PickupIndex p in tab.items)
            {
                PickupDef def = PickupCatalog.GetPickupDef(p);
                if (!ExpansionOn(def)) continue;
                bool unlocked = Unlocked(def);
                MPButton cell = IconButton(grid, def, Cell, unlocked ? 1f : 0.25f, unlocked ? null : "You haven't unlocked this yet.");
                TextMeshProUGUI count = Text(cell.transform, "", 22f, Color.white);
                count.alignment = TextAlignmentOptions.BottomRight;
                Place(count.rectTransform, Vector2.zero, Vector2.one, new Vector2(4, 2), new Vector2(-6, -4));
                counts.Add(new KeyValuePair<PickupIndex, TextMeshProUGUI>(p, count));
                if (unlocked) cell.onClick.AddListener(() => Add(p, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 5 : 1));
                else cell.interactable = false;
            }
            grid.anchoredPosition = Vector2.zero;
            Refresh();
        }

        private List<int> SlotsOf(Tab tab) => Enumerable.Range(0, queue.Count).Where(i => Array.IndexOf(tab.items, queue[i]) >= 0).ToList();

        private void Add(PickupIndex p, int count)
        {
            for (int i = 0; i < count && queue.Count < Net.MaxQueue; i++) queue.Add(p);
            Changed();
        }

        private void Changed()
        {
            if (hud) Queue.ClientEdit(queue);
            else Queue.StoreSaved(queue);
            UpdateOpenLabel();
            Refresh();
        }

        private void UpdateOpenLabel()
        {
            string name = hud ? "Edit item queue" : "Item queue";
            setOpenLabel(queue.Count == 0 ? name : $"{name} ({queue.Count})");
        }

        private void Refresh()
        {
            foreach (Tab tab in tabs)
            {
                int n = SlotsOf(tab).Count;
                tab.label.text = n == 0 ? tab.name : $"{tab.name} ({n})";
                tab.label.color = tab == current ? Color.white : Muted;
                tab.underline.enabled = tab == current;
            }
            foreach (KeyValuePair<PickupIndex, TextMeshProUGUI> c in counts)
            {
                int n = queue.Count(p => p == c.Key);
                c.Value.text = n == 0 ? "" : "x" + n;
            }
            foreach (Transform child in chips) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            List<int> slots = SlotsOf(current);
            queueLabel.text = slots.Count == 0 ? $"{current.name} queue" : $"{current.name} queue: click to remove, drag to reorder";
            emptyLabel.gameObject.SetActive(slots.Count == 0);
            emptyLabel.text = hud && ItemQueuePlugin.IsOn(RoR2Content.Artifacts.commandArtifactDef)
                ? $"Nothing queued. You'll pick {current.name.ToLowerInvariant()} drops yourself."
                : $"Nothing queued. {current.name} drops will be random.";
            for (int i = 0; i < slots.Count; i++)
            {
                int slot = slots[i];
                PickupDef def = PickupCatalog.GetPickupDef(queue[slot]);
                MPButton button = IconButton(chips, def, Chip, ExpansionOn(def) ? 1f : 0.35f, null);
                QueueChip chip = button.gameObject.AddComponent<QueueChip>();
                chip.panel = this;
                chip.slot = slot;
                button.onClick.AddListener(() => { if (!chip.dragging) { queue.RemoveAt(slot); Changed(); } });
            }
        }

        /// Chips were dragged into a new order: put this tab's items back into the queue places they already had.
        internal void Reordered()
        {
            List<QueueChip> shown = chips.GetComponentsInChildren<QueueChip>().OrderBy(c => c.transform.GetSiblingIndex()).ToList();
            List<PickupIndex> items = shown.Select(c => queue[c.slot]).ToList();
            List<int> slots = shown.Select(c => c.slot).OrderBy(s => s).ToList();
            for (int i = 0; i < slots.Count; i++) queue[slots[i]] = items[i];
            Changed();
        }

        /// Where in the strip the pointer is, as a sibling index.
        internal int IndexAt(PointerEventData data)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(chips, data.position, data.pressEventCamera, out Vector2 at);
            at -= new Vector2(chips.rect.xMin + Gap, chips.rect.yMax - Gap);
            int columns = Mathf.Max(1, Mathf.FloorToInt((chips.rect.width - Gap) / (Chip + Gap)));
            int column = Mathf.Clamp(Mathf.FloorToInt(at.x / (Chip + Gap)), 0, columns - 1);
            int row = Mathf.Max(0, Mathf.FloorToInt(-at.y / (Chip + Gap)));
            // Chips replaced this frame are destroyed at the end of it and sit in front until then.
            int first = chips.GetComponentsInChildren<QueueChip>().Select(c => c.transform.GetSiblingIndex()).DefaultIfEmpty(0).Min();
            return Mathf.Clamp(first + row * columns + column, first, chips.childCount - 1);
        }

        // ---- layout ----

        private void BuildPanel()
        {
            root = Box("[ItemQueue] Panel", hud ? hud.mainContainer.transform : transform, Dim).gameObject;
            Stretch(root.GetComponent<RectTransform>());
            RectTransform box = Box("Box", root.transform, Back).rectTransform;
            box.anchorMin = new Vector2(0.13f, 0.07f);
            box.anchorMax = new Vector2(0.87f, 0.93f);
            box.offsetMin = box.offsetMax = Vector2.zero;

            TextMeshProUGUI title = Text(box, "Item queue", 36f, Color.white);
            Place(title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -72), new Vector2(-400, -16));
            Button close = MakeButton(box, "Close", Close);
            Place(close.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-188, -68), new Vector2(-28, -20));
            Button clear = MakeButton(box, "Clear all", () => { queue.Clear(); Changed(); });
            Place(clear.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-360, -68), new Vector2(-200, -20));
            TextMeshProUGUI help = Text(box, hud
                ? "Changes only affect this run. Your lobby queue stays as it was."
                : "A drop becomes the next item of its tier in your queue. Each item is used once.", 22f, Muted);
            Place(help.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -108), new Vector2(-28, -76));

            RectTransform row = new GameObject("Tabs", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(box, false);
            Place(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -168), new Vector2(-28, -120));
            HorizontalLayoutGroup layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = Gap;
            layout.childControlWidth = layout.childControlHeight = layout.childForceExpandWidth = true;
            foreach (Tab tab in MakeTabs())
            {
                if (tab.items.Length == 0) continue;
                MPButton button = FlatButton(row, new Color(1f, 1f, 1f, 0.06f));
                button.onClick.AddListener(() => Show(tab));
                tab.label = Text(button.transform, tab.name, 22f, Color.white);
                tab.label.alignment = TextAlignmentOptions.Center;
                Place(tab.label.rectTransform, Vector2.zero, Vector2.one, new Vector2(4, 4), new Vector2(-4, 0));
                tab.underline = Box("Selected", button.transform, tab.color);
                tab.underline.raycastTarget = false;
                Place(tab.underline.rectTransform, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 4));
                tabs.Add(tab);
            }

            queueLabel = Text(box, "", 22f, Color.white);
            Place(queueLabel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -216), new Vector2(-28, -180));
            RectTransform well = Scroller(box, out chips, Chip);
            Place(well, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -380), new Vector2(-28, -220));
            emptyLabel = Text(well, "", 22f, Muted);
            emptyLabel.alignment = TextAlignmentOptions.Center;
            Stretch(emptyLabel.rectTransform);

            TextMeshProUGUI add = Text(box, "Click an item to queue it. Shift-click adds 5.", 22f, Color.white);
            Place(add.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(28, -432), new Vector2(-28, -396));
            RectTransform items = Scroller(box, out grid, Cell);
            Place(items, Vector2.zero, Vector2.one, new Vector2(28, 24), new Vector2(-28, -436));
        }

        private static RectTransform Scroller(Transform parent, out RectTransform content, float cell)
        {
            RectTransform view = Box("View", parent, Well).rectTransform;
            view.gameObject.AddComponent<RectMask2D>();
            content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(view, false);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            GridLayoutGroup layout = content.gameObject.AddComponent<GridLayoutGroup>();
            layout.cellSize = new Vector2(cell, cell);
            layout.spacing = new Vector2(Gap, Gap);
            layout.padding = new RectOffset((int)Gap, (int)Gap, (int)Gap, (int)Gap);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.scrollSensitivity = 40;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return view;
        }

        private static MPButton FlatButton(Transform parent, Color color)
        {
            Image back = Box("Button", parent, Color.white);
            MPButton button = back.gameObject.AddComponent<MPButton>();
            button.targetGraphic = back;
            ColorBlock colors = button.colors;
            colors.normalColor = color;
            colors.highlightedColor = colors.selectedColor = new Color(1f, 1f, 1f, 0.22f);
            colors.pressedColor = new Color(1f, 1f, 1f, 0.35f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.03f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            return button;
        }

        private static MPButton IconButton(Transform parent, PickupDef def, float size, float alpha, string note)
        {
            MPButton button = FlatButton(parent, new Color(1f, 1f, 1f, 0.06f));
            RawImage icon = new GameObject("Icon", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            icon.transform.SetParent(button.transform, false);
            icon.raycastTarget = false;
            icon.color = new Color(1f, 1f, 1f, alpha);
            Place(icon.rectTransform, Vector2.zero, Vector2.one, new Vector2(4, 4), new Vector2(-4, -4));
            icon.gameObject.AddComponent<AsyncRawImage>().SetAssetOrDirectReference(def.iconSpriteReference, def.iconSprite);

            TooltipProvider tip = button.gameObject.AddComponent<TooltipProvider>();
            tip.titleColor = def.darkColor;
            tip.bodyColor = new Color(0.6f, 0.6f, 0.6f, 1f);
            tip.titleToken = def.nameToken;
            if (note != null) tip.overrideBodyText = note;
            else if (def.itemIndex != ItemIndex.None) tip.bodyToken = ItemCatalog.GetItemDef(def.itemIndex).descriptionToken;
            else if (def.equipmentIndex != EquipmentIndex.None) tip.bodyToken = EquipmentCatalog.GetEquipmentDef(def.equipmentIndex).descriptionToken;
            return button;
        }

        private static MPButton TextButton(Transform parent, string label, UnityAction action, out TextMeshProUGUI text)
        {
            MPButton button = FlatButton(parent, new Color(1f, 1f, 1f, 0.1f));
            button.onClick.AddListener(action);
            text = Text(button.transform, label, 22f, Color.white);
            text.alignment = TextAlignmentOptions.Center;
            Stretch(text.rectTransform);
            return button;
        }

        /// The lobby has a button to copy. The HUD doesn't, so a plain one is made there.
        private Button MakeButton(Transform parent, string label, UnityAction action)
        {
            if (!template) return TextButton(parent, label, action, out _);
            GameObject go = Instantiate(template, parent);
            go.name = label;
            go.SetActive(true);
            HGButton b = go.GetComponent<HGButton>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(action);
            b.hoverToken = "";
            b.updateTextOnHover = false;
            b.interactable = true;
            b.defaultFallbackButton = false;
            LanguageTextMeshController text = go.GetComponentInChildren<LanguageTextMeshController>(true);
            if (text) text.token = label;
            return b;
        }

        private static Image Box(string name, Transform parent, Color color)
        {
            Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.color = color;
            return image;
        }

        private static TextMeshProUGUI Text(Transform parent, string value, float size, Color color)
        {
            HGTextMeshProUGUI text = new GameObject("Text", typeof(RectTransform)).AddComponent<HGTextMeshProUGUI>();
            text.transform.SetParent(parent, false);
            text.richText = false;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform t) => Place(t, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        private static void Place(RectTransform t, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            t.anchorMin = anchorMin;
            t.anchorMax = anchorMax;
            t.pivot = new Vector2(0.5f, 0.5f);
            t.offsetMin = offsetMin;
            t.offsetMax = offsetMax;
        }
    }

    /// One queued item. Dragging slides it between the others.
    internal sealed class QueueChip : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        internal QueuePanel panel;
        internal int slot;
        internal bool dragging;

        public void OnBeginDrag(PointerEventData data) => dragging = true;

        public void OnDrag(PointerEventData data) => transform.SetSiblingIndex(panel.IndexAt(data));

        // The button's click fires before this, while dragging is still true, so a drag never removes the item.
        public void OnEndDrag(PointerEventData data)
        {
            dragging = false;
            panel.Reordered();
        }
    }
}
