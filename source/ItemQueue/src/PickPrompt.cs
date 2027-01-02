using System;
using System.Collections.ObjectModel;
using HarmonyLib;
using RoR2;
using RoR2.Artifacts;
using RoR2.UI;
using TMPro;
using UnityEngine;

namespace ItemQueue
{
    /// The hint next to the inventory and sprint ones while delivered items wait for a choice.
    /// Pressing Interact opens the same window as a Command cube.
    internal sealed class PickPrompt : MonoBehaviour
    {
        private const string InventoryHint = "SpringCanvas/BottomRightCluster/Scaler/ExtraButtonPanels/InventoryCluster";

        private HUD hud;
        private GameObject hint;
        private TextMeshProUGUI count;
        private GameObject window;
        private int windowNumber;

        [HarmonyPatch]
        internal static class Patches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(HUD), nameof(HUD.Awake))]
            private static void HudCreated(HUD __instance)
            {
                try { __instance.gameObject.AddComponent<PickPrompt>().Build(__instance); }
                catch (Exception e) { ItemQueuePlugin.Log.LogError($"Could not add the pick prompt: {e}"); }
            }
        }

        private void Build(HUD owner)
        {
            hud = owner;
            Transform inventory = hud.mainUIPanel.transform.Find(InventoryHint);
            if (!inventory)
            {
                // Interact still works, there is just nothing on screen to say so.
                ItemQueuePlugin.Log.LogWarning("The inventory hint has moved, so the pick prompt can't be shown.");
                return;
            }
            hint = Instantiate(inventory.gameObject, inventory.parent);
            hint.name = "[ItemQueue] Pick";
            hint.transform.SetAsFirstSibling();
            hint.transform.Find("SprintIcon").GetComponent<UnityEngine.UI.Image>().sprite = ItemQueuePlugin.PickIcon;
            hint.GetComponentInChildren<InputBindingDisplayController>(true).actionName = "Interact";

            count = new GameObject("Count", typeof(RectTransform)).AddComponent<HGTextMeshProUGUI>();
            count.transform.SetParent(hint.transform, false);
            count.rectTransform.anchorMin = new Vector2(0f, 1f);
            count.rectTransform.anchorMax = Vector2.one;
            count.rectTransform.offsetMin = new Vector2(-10f, 0f);
            count.rectTransform.offsetMax = new Vector2(10f, 20f);
            count.alignment = TextAlignmentOptions.Center;
            count.fontSize = 16f;
            count.raycastTarget = false;
            hint.SetActive(false);
        }

        private void Update()
        {
            LocalUser user = LocalUserManager.GetFirstLocalUser();
            CharacterBody body = user?.cachedBody;
            bool can = Picks.Count > 0 && hud.localUserViewer == user && body && body.healthComponent && body.healthComponent.alive &&
                hud.targetMaster == user.cachedMaster;
            if (hint)
            {
                if (hint.activeSelf != can) hint.SetActive(can);
                if (can) count.text = Picks.Count > 1 ? Picks.Count.ToString() : "";
            }
            if (window && (!can || windowNumber != Picks.Number)) Destroy(window);
            if (!can || Picks.Busy || user.inputPlayer == null || !user.inputPlayer.GetButtonDown("Interact")) return;
            if (window) Destroy(window);
            else if (IsFree(user, body)) Open(user);
        }

        /// False while typing, in a menu, or when Interact would use something in the world.
        private bool IsFree(LocalUser user, CharacterBody body)
        {
            if (hud.scoreboardPanel && hud.scoreboardPanel.activeSelf) return false;
            if (!PlayerCharacterMasterController.CanSendBodyInput(user.currentNetworkUser, out _, out _, out _, out bool onlyMovement) || onlyMovement) return false;
            return !body.TryGetComponent(out InteractionDriver driver) || !driver.currentInteractable;
        }

        private void Open(LocalUser user)
        {
            PickupPickerController cube = CommandArtifactManager.commandCubePrefab.GetComponent<PickupPickerController>();
            window = Instantiate(cube.panelPrefab, hud.mainContainer.transform);
            windowNumber = Picks.Number;
            PickupPickerPanel panel = window.GetComponent<PickupPickerPanel>();
            // Other mods look at this to recognise a Command window. The prefab itself is never submitted to.
            panel.pickerController = cube;
            panel.SetPickupOptions(Picks.NextOptions());

            ReadOnlyCollection<MPButton> buttons = panel.buttonAllocator.elements;
            for (int i = 0; i < buttons.Count; i++)
            {
                int index = i;
                buttons[i].onClick.RemoveAllListeners();
                buttons[i].onClick.AddListener(() =>
                {
                    if (Picks.Busy || !window) return;
                    // Read it from the panel, because LookingGlass sorts the options before they are shown.
                    Picks.Choose(user.currentNetworkUser, panel.pickupOptions[index].pickup.pickupIndex);
                    Destroy(window);
                });
            }
        }
    }
}
