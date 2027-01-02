using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RoR2;
using RoR2.Artifacts;
using UnityEngine;
using UnityEngine.Networking;

namespace ItemQueue
{
    /// Artifact of Tribute. Uses Artifact of Sacrifice's own rules for when a monster drops something and
    /// which chests are removed, then puts the item in the next player's inventory. With Sacrifice
    /// also on, there is still only one roll per monster.
    internal static class Delivery
    {
        private const int MaxRerolls = 25;

        private static bool SacrificeOn => ItemQueuePlugin.IsOn(RoR2Content.Artifacts.sacrificeArtifactDef);

        internal static void Init()
        {
            RunArtifactManager.onArtifactEnabledGlobal += (_, artifact) =>
            {
                if (artifact != ItemQueuePlugin.Tribute || !NetworkServer.active) return;
                GlobalEventManager.onDeathProcServer += OnDeath;
                SceneDirector.onPrePopulateSceneServer += OnPrePopulate;
                SceneDirector.onGenerateInteractableCardSelection += OnGenerateCards;
                DirectorCardCategorySelection.calcCardWeight += OnCardWeight;
            };
            RunArtifactManager.onArtifactDisabledGlobal += (_, artifact) =>
            {
                if (artifact != ItemQueuePlugin.Tribute) return;
                GlobalEventManager.onDeathProcServer -= OnDeath;
                SceneDirector.onPrePopulateSceneServer -= OnPrePopulate;
                SceneDirector.onGenerateInteractableCardSelection -= OnGenerateCards;
                DirectorCardCategorySelection.calcCardWeight -= OnCardWeight;
            };
        }

        // When Sacrifice is on it already does all of this itself.
        private static void OnDeath(DamageReport report) { if (!SacrificeOn) SacrificeArtifactManager.OnServerCharacterDeath(report); }

        private static void OnPrePopulate(SceneDirector director) { if (!SacrificeOn) SacrificeArtifactManager.OnPrePopulateSceneServer(director); }

        private static void OnGenerateCards(SceneDirector director, DirectorCardCategorySelection cards) { if (!SacrificeOn) SacrificeArtifactManager.OnGenerateInteractableCardSelection(director, cards); }

        private static void OnCardWeight(DirectorCard card, ref float weight) { if (!SacrificeOn) SacrificeArtifactManager.CalcCardWeight(card, ref weight); }

        /// Gives a monster's drop to the player whose turn it is. Dead players are passed over and get
        /// nothing for the turns they miss. Returns false when nobody could take it.
        private static bool Deliver(UniquePickup rolled)
        {
            Dictionary<string, CharacterMaster> masters = new Dictionary<string, CharacterMaster>();
            List<string> order = new List<string>();
            List<string> dead = new List<string>();
            foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
            {
                if (!player.isConnected || !player.networkUser || !player.master || !player.master.inventory) continue;
                string key = Queue.Key(player.networkUser);
                if (masters.ContainsKey(key)) continue;
                masters[key] = player.master;
                (player.master.IsDeadAndOutOfLivesServer() ? dead : order).Add(key);
            }
            string next = Queue.State.NextTurn(order);
            if (next == null) return false;
            CharacterMaster master = masters[next];

            for (int i = 0; i < MaxRerolls && rolled.isValid; i++)
            {
                bool queued = ItemQueuePlugin.ForesightOn && Queue.TryTake(master, ref rolled, true);
                if (queued || FitsInventory(master.inventory, rolled.pickupIndex))
                {
                    Queue.State.Skip(dead, next);
                    Queue.State.TookTurn(next);
                    // With Artifact of Command on, anything the queue didn't decide is the player's choice.
                    if (queued || !Picks.TryAdd(master, next, rolled)) Give(master, rolled);
                    return true;
                }
                // For example equipment for someone whose slot is full. Roll again so they still get something.
                rolled = SacrificeArtifactManager.dropTable.GeneratePickup(SacrificeArtifactManager.treasureRng);
            }
            return false;
        }

        /// False if the pickup would push something the player already has out of their inventory.
        internal static bool FitsInventory(Inventory inventory, PickupIndex pickup)
        {
            PickupDef def = PickupCatalog.GetPickupDef(pickup);
            if (def == null) return false;
            if (def.equipmentIndex != EquipmentIndex.None) return !inventory.EquipmentSetFull();
            return def.itemIndex != ItemIndex.None && !WouldReplaceItem(inventory, pickup);
        }

        /// Some items can't be held together, and taking one removes the other.
        internal static bool WouldReplaceItem(Inventory inventory, PickupIndex pickup)
        {
            ItemDef item = ItemCatalog.GetItemDef(PickupCatalog.GetPickupDef(pickup)?.itemIndex ?? ItemIndex.None);
            return item && ItemCatalog.IsPartOfGroup(item, DLC4Content.ItemGroupTypes.MutualExclusivity, out ItemDef.Group group) &&
                group.IsCarryingItemInGroup(inventory, out ItemDef _, item);
        }

        internal static void Give(CharacterMaster master, UniquePickup pickup)
        {
            PickupDef def = PickupCatalog.GetPickupDef(pickup.pickupIndex);
            CharacterBody body = master.GetBody();
            if (body)
            {
                PickupDef.GrantContext context = new PickupDef.GrantContext
                {
                    body = body,
                    uniquePickup = pickup,
                    position = body.corePosition,
                    rotation = Quaternion.identity,
                };
                def.attemptGrant(ref context);
                body.OnPickup(pickup.isTempItem ? CharacterBody.PickupClass.TempItem : CharacterBody.PickupClass.Item);
                GenericPickupController.SendPickupMessage(master, pickup);
                return;
            }

            Inventory inventory = master.inventory;
            if (def.equipmentIndex != EquipmentIndex.None)
                inventory.SetEquipmentIndex(def.equipmentIndex, inventory.FindBestEquipmentLocationOrCurrent(in Inventory.EquipmentLocationQueryArgs.defaultPickup));
            else if (pickup.isTempItem) inventory.GiveItemTemp(def.itemIndex, pickup.decayValue);
            else inventory.GiveItemPermanent(def.itemIndex);
            // The game's own pickup message names the body, and there isn't one.
            Chat.SendBroadcastChat(new Chat.PlayerPickupChatMessage
            {
                subjectAsNetworkUser = master.playerCharacterMasterController.networkUser,
                baseToken = "PLAYER_PICKUP",
                pickupToken = def.nameToken,
                pickupColor = def.baseColor,
                pickupQuantity = def.itemIndex != ItemIndex.None ? (uint)inventory.GetItemCountTotal(def.itemIndex) : 1u,
            });
        }

        [HarmonyPatch]
        internal static class Patches
        {
            private static bool rolling;

            [HarmonyPrefix, HarmonyPatch(typeof(SacrificeArtifactManager), nameof(SacrificeArtifactManager.OnServerCharacterDeath))]
            private static void RollStart() => rolling = true;

            [HarmonyFinalizer, HarmonyPatch(typeof(SacrificeArtifactManager), nameof(SacrificeArtifactManager.OnServerCharacterDeath))]
            private static void RollEnd() => rolling = false;

            [HarmonyPrefix, HarmonyPatch(typeof(PickupDropletController), nameof(PickupDropletController.CreatePickupDroplet),
                typeof(GenericPickupController.CreatePickupInfo), typeof(Vector3), typeof(Vector3))]
            private static bool DropletCreated(ref GenericPickupController.CreatePickupInfo pickupInfo) =>
                !rolling || !NetworkServer.active || !ItemQueuePlugin.TributeOn || !Deliver(pickupInfo.pickup);
        }
    }
}
