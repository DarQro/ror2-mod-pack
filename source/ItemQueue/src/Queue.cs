using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RoR2;
using RoR2.Orbs;
using RoR2.Projectile;
using RoR2.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ItemQueue
{
    /// Artifact of Foresight. The host keeps every player's queue. A drop on the ground stays a normal
    /// item until someone takes it, then turns into the next item of its tier in that player's queue.
    /// Each player's game shows what they personally would get.
    internal static class Queue
    {
        /// Travels with a droplet until it lands. The game only looks at the two lowest bits.
        private const GenericPickupController.PickupArtifactFlag FollowsQueue = (GenericPickupController.PickupArtifactFlag)(1 << 20);

        /// On the host, marks a pickup on the ground that follows the queue of whoever takes it.
        private sealed class Marked : MonoBehaviour { }

        // ---- the saved queue, edited in the lobby ----

        internal static List<PickupIndex> LoadSaved() =>
            RunState.SplitNames(ItemQueuePlugin.SavedQueue.Value).Select(PickupCatalog.FindPickupIndex)
                .Where(p => p.isValid).Take(Net.MaxQueue).ToList();

        internal static void StoreSaved(IEnumerable<PickupIndex> items) =>
            ItemQueuePlugin.SavedQueue.Value = string.Join(",", items.Select(p => PickupCatalog.GetPickupDef(p).internalName));

        // ---- rules shared by host and players ----

        /// Same swaps Artifact of Command would offer. Temporary and rented items stay as they are.
        private static bool CanFollowQueue(UniquePickup rolled) =>
            rolled.isValid && !rolled.isTempItem && !rolled.isRental && !rolled.ignoreArtifactBasedPickupReplacements &&
            PickupTransmutationManager.GetGroupFromPickupIndex(rolled.pickupIndex) != null;

        private static int Match(List<PickupIndex> queue, UniquePickup rolled, Inventory inventory, bool delivery)
        {
            if (queue.Count == 0 || !inventory || !CanFollowQueue(rolled)) return -1;
            PickupIndex[] group = PickupTransmutationManager.GetGroupFromPickupIndex(rolled.pickupIndex);
            return RunState.FirstMatch(queue, p => Array.IndexOf(group, p) >= 0 &&
                (delivery ? Delivery.FitsInventory(inventory, p) : !Delivery.WouldReplaceItem(inventory, p)));
        }

        // ---- host ----

        private static Run stateRun;
        private static RunState state = new RunState();

        internal static RunState State
        {
            get
            {
                if (stateRun != Run.instance) { stateRun = Run.instance; state = new RunState(); }
                return state;
            }
            set { stateRun = Run.instance; state = value; }
        }

        internal static string Key(NetworkUser user) =>
            (user.id.value != 0 ? user.id.value.ToString() : user.id.strValue ?? "") + ":" + user.id.subId;

        /// Sent once by every player who enters the run. Only the first one counts, so rejoining can't refill a queue.
        internal static void ServerSubmit(NetworkUser user, List<PickupIndex> items)
        {
            if (!Run.instance) return;
            Picks.Send(user);
            if (!ItemQueuePlugin.ForesightOn) return;
            int skipped = State.Queues.ContainsKey(Key(user)) ? 0 : Store(user, items);
            SendState(user, skipped);
            Net.SendMarks(user, InstanceTracker.GetInstancesList<GenericPickupController>()
                .Where(p => p.GetComponent<Marked>()).Select(p => p.netId).ToList());
        }

        /// A queue changed during the run. If an item was used in the meantime the edit is out of date,
        /// and accepting it would bring that item back, so the player gets the current queue instead.
        internal static void ServerEdit(NetworkUser user, List<PickupIndex> items, int taken)
        {
            if (!Run.instance || !ItemQueuePlugin.ForesightOn || !State.Queues.ContainsKey(Key(user))) return;
            int skipped = 0;
            if (taken == State.Taken(Key(user)) && (skipped = Store(user, items)) == 0) return;
            SendState(user, skipped);
        }

        /// Returns how many items were left out because this run doesn't have them.
        private static int Store(NetworkUser user, List<PickupIndex> items)
        {
            List<string> usable = items.Where(p => PickupCatalog.GetPickupDef(p) != null &&
                    PickupTransmutationManager.GetGroupFromPickupIndex(p) != null && Run.instance.IsPickupAvailable(p))
                .Select(p => PickupCatalog.GetPickupDef(p).internalName).ToList();
            State.Queues[Key(user)] = usable;
            return items.Count - usable.Count;
        }

        private static void SendState(NetworkUser user, int skipped) =>
            Net.SendState(user, Remaining(user), skipped, State.Taken(Key(user)));

        /// After a save is loaded, for players who were told about the run before that.
        internal static void SendAll()
        {
            foreach (NetworkUser user in NetworkUser.readOnlyInstancesList)
            {
                if (State.Queues.ContainsKey(Key(user))) SendState(user, 0);
                Picks.Send(user);
            }
        }

        private static List<PickupIndex> Remaining(NetworkUser user) =>
            State.Queues.TryGetValue(Key(user), out List<string> names)
                ? names.Select(PickupCatalog.FindPickupIndex).ToList() : new List<PickupIndex>();

        /// Swaps a rolled item for the next one this player queued and removes it from their queue.
        internal static bool TryTake(CharacterMaster master, ref UniquePickup pickup, bool delivery)
        {
            NetworkUser user = UserOf(master);
            if (!user) return false;
            List<PickupIndex> queue = Remaining(user);
            int i = Match(queue, pickup, master.inventory, delivery);
            if (i < 0) return false;
            pickup = pickup.WithPickupIndex(queue[i]);
            State.Queues[Key(user)].RemoveAt(i);
            State.TookOne(Key(user));
            SendState(user, 0);
            return true;
        }

        private static NetworkUser UserOf(CharacterMaster master) =>
            master && master.playerCharacterMasterController ? master.playerCharacterMasterController.networkUser : null;

        // ---- each player's own view ----

        private static Run sentFor;
        private static List<PickupIndex> mine = new List<PickupIndex>();
        private static int mineTaken;

        /// Goes up whenever the host sends a new queue. 0 until the first one arrives.
        internal static int Version { get; private set; }

        internal static List<PickupIndex> Mine => mine.ToList();
        private static readonly HashSet<NetworkInstanceId> marks = new HashSet<NetworkInstanceId>();

        internal static void ClientUpdate()
        {
            if (!Run.instance)
            {
                if (sentFor is null) return;
                sentFor = null;
                mine.Clear();
                Version = 0;
                Picks.ClientReset();
                marks.Clear();
                return;
            }
            if (sentFor == Run.instance || !(ItemQueuePlugin.ForesightOn || ItemQueuePlugin.TributeOn) || !Stage.instance || ClientScene.readyConnection == null) return;
            List<NetworkUser> users = LocalUserManager.readOnlyLocalUsersList.Select(u => u.currentNetworkUser).ToList();
            if (users.Count == 0 || users.Any(u => !u)) return;
            sentFor = Run.instance;
            List<PickupIndex> saved = LoadSaved();
            foreach (NetworkUser user in users) Net.SubmitQueue(user, saved);
        }

        /// The local player changed their queue during the run.
        internal static void ClientEdit(List<PickupIndex> items)
        {
            NetworkUser user = LocalUserManager.GetFirstLocalUser()?.currentNetworkUser;
            if (!user) return;
            mine = items.ToList();
            Net.EditQueue(user, mine, mineTaken);
            UpdatePreviews();
        }

        internal static void ClientState(List<PickupIndex> items, int skipped, int taken)
        {
            mine = items;
            mineTaken = taken;
            Version++;
            if (skipped > 0)
                Chat.AddMessage(skipped == 1
                    ? "<style=cEvent>1 queued item isn't available in this run and was skipped.</style>"
                    : $"<style=cEvent>{skipped} queued items aren't available in this run and were skipped.</style>");
            UpdatePreviews();
        }

        private static void UpdatePreviews()
        {
            foreach (GenericPickupController pickup in InstanceTracker.GetInstancesList<GenericPickupController>())
                if (marks.Contains(pickup.netId)) pickup.ForcePickupDisplayUpdate();
        }

        internal static void ClientMarks(List<NetworkInstanceId> ids, bool on)
        {
            foreach (NetworkInstanceId id in ids)
            {
                if (on) marks.Add(id); else marks.Remove(id);
                GameObject found = ClientScene.FindLocalObject(id);
                if (found && found.TryGetComponent(out GenericPickupController pickup)) pickup.ForcePickupDisplayUpdate();
            }
        }

        /// What this pickup would give the local player.
        private static UniquePickup Preview(GenericPickupController controller)
        {
            UniquePickup real = controller.pickup;
            if (!marks.Contains(controller.netId) || !ItemQueuePlugin.ForesightOn) return real;
            CharacterMaster master = LocalUserManager.GetFirstLocalUser()?.cachedMaster;
            int i = master ? Match(mine, real, master.inventory, false) : -1;
            return i < 0 ? real : real.WithPickupIndex(mine[i]);
        }

        [HarmonyPatch]
        internal static class Patches
        {
            [HarmonyPrefix, HarmonyPatch(typeof(PickupDropletController), nameof(PickupDropletController.CreatePickupDroplet),
                typeof(GenericPickupController.CreatePickupInfo), typeof(Vector3), typeof(Vector3))]
            private static void DropletCreated(ref GenericPickupController.CreatePickupInfo pickupInfo)
            {
                if (!NetworkServer.active || !ItemQueuePlugin.ForesightOn || ChosenItemPatches.Active) return;
                if (pickupInfo.duplicated || pickupInfo.recycled || pickupInfo.pickerOptions != null || pickupInfo.prefabOverride) return;
                // Everything in the bazaar is bought on purpose.
                if (SceneCatalog.mostRecentSceneDef && SceneCatalog.mostRecentSceneDef.baseSceneName == "bazaar") return;
                if (CanFollowQueue(pickupInfo.pickup)) pickupInfo.artifactFlag |= FollowsQueue;
            }

            [HarmonyPostfix, HarmonyPatch(typeof(GenericPickupController), nameof(GenericPickupController.CreatePickup))]
            private static void Landed(GenericPickupController.CreatePickupInfo createPickupInfo, GenericPickupController __result)
            {
                if ((createPickupInfo.artifactFlag & FollowsQueue) == 0 || !__result) return;
                __result.gameObject.AddComponent<Marked>();
                Net.BroadcastMark(__result.netId, true);
            }

            [HarmonyPrefix, HarmonyPatch(typeof(GenericPickupController), nameof(GenericPickupController.AttemptGrant))]
            private static void Taken(GenericPickupController __instance, CharacterBody body)
            {
                if (!NetworkServer.active || !ItemQueuePlugin.ForesightOn) return;
                if (!body || !body.inventory || !body.teamComponent || body.teamComponent.teamIndex != TeamIndex.Player) return;
                if (!__instance.TryGetComponent(out Marked mark)) return;
                // Taking equipment leaves your old one behind, and that one must stay what it is.
                UnityEngine.Object.DestroyImmediate(mark);
                Net.BroadcastMark(__instance.netId, false);
                UniquePickup pickup = __instance.pickup;
                if (TryTake(body.master, ref pickup, false)) __instance.pickup = pickup;
            }

            /// With Artifact of Command on too, a cube hands over your queued item and only asks when you have none.
            [HarmonyPrefix, HarmonyPatch(typeof(PickupPickerController), nameof(PickupPickerController.OnInteractionBegin))]
            private static bool CubeOpened(PickupPickerController __instance, Interactor activator)
            {
                if (!NetworkServer.active || !ItemQueuePlugin.ForesightOn) return true;
                if (!__instance.enabled || !__instance.available || __instance.multiOptionsAvailable || !__instance.pickupThatGeneratedOptions.HasValue) return true;
                CharacterBody body = activator.GetComponent<CharacterBody>();
                if (!body || !body.inventory) return true;
                UniquePickup pickup = __instance.pickupThatGeneratedOptions.Value;
                if (!TryTake(body.master, ref pickup, false)) return true;
                __instance.SetAvailable(false);
                if (Delivery.FitsInventory(body.inventory, pickup.pickupIndex)) Delivery.Give(body.master, pickup);
                else __instance.CreatePickup(pickup);
                NetworkServer.Destroy(__instance.gameObject);
                return false;
            }

            [HarmonyPrefix, HarmonyPatch(typeof(GenericPickupController), nameof(GenericPickupController.UpdatePickupDisplay))]
            private static bool ShowPreview(GenericPickupController __instance)
            {
                if (!__instance.pickupDisplay) return false;
                __instance.pickupDisplay.SetPickup(Preview(__instance));
                return false;
            }

            [HarmonyPostfix, HarmonyPatch(typeof(GenericPickupController), nameof(GenericPickupController.GetDisplayName))]
            private static void NamePreview(GenericPickupController __instance, ref string __result)
            {
                UniquePickup shown = Preview(__instance);
                if (shown.pickupIndex != __instance.pickup.pickupIndex)
                    __result = Language.GetString(PickupCatalog.GetPickupDef(shown.pickupIndex).nameToken);
            }

            [HarmonyPostfix, HarmonyPatch(typeof(GenericPickupController), nameof(GenericPickupController.GetInfo))]
            private static void InspectPreview(GenericPickupController __instance, ref InspectInfo __result)
            {
                UniquePickup shown = Preview(__instance);
                if (shown.pickupIndex != __instance.pickup.pickupIndex) __result = PickupCatalog.GetPickupDef(shown.pickupIndex);
            }
        }

        /// Items a player picked out or already owned are not random drops, so they stay what they are.
        [HarmonyPatch]
        internal static class ChosenItemPatches
        {
            private static int depth;
            internal static bool Active => depth > 0;

            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(ShopTerminalBehavior), nameof(ShopTerminalBehavior.DropPickup), new[] { typeof(bool) }); // shops, printers, cauldrons
                yield return AccessTools.Method(typeof(PickupDistributorBehavior), nameof(PickupDistributorBehavior.Drop));
                yield return AccessTools.Method(typeof(EntityStates.MealPrep.CookingToIdle), nameof(EntityStates.MealPrep.CookingToIdle.DropItem));
                yield return AccessTools.Method(typeof(CharacterMaster), nameof(CharacterMaster.OnEquipmentLost));
                yield return AccessTools.Method(typeof(EquipmentDef), nameof(EquipmentDef.AttemptGrant));
                yield return AccessTools.Method(typeof(DevotionInventoryController), nameof(DevotionInventoryController.DropScrapOnDeath));
                yield return AccessTools.Method(typeof(TinkerProjectile), nameof(TinkerProjectile.TransmuteTargetObject));
                yield return AccessTools.Method(typeof(ProjectileTransferItem), nameof(ProjectileTransferItem.DropItem));
                yield return AccessTools.Method(typeof(ItemTransferOrbDroppable), nameof(ItemTransferOrbDroppable.OnArrival));
            }

            private static void Prefix(out bool __state) { __state = true; depth++; }

            private static void Finalizer(bool __state) { if (__state) depth--; }
        }
    }
}
