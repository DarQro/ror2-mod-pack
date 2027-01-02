using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RoR2;
using UnityEngine;

namespace ItemQueue
{
    /// With Artifact of Command on, items delivered by Artifact of Tribute wait here until their player
    /// picks one. The host keeps the list; each player's game only knows how many wait and what is next.
    internal static class Picks
    {
        // ---- host ----

        private static PickupPickerController.Option[] OptionsFor(UniquePickup rolled) => PickupPickerController.GetOptionsFromPickupState(rolled);

        /// Saves the roll for the player to choose from. False when there is nothing to choose between.
        internal static bool TryAdd(CharacterMaster master, string key, UniquePickup rolled)
        {
            if (!ItemQueuePlugin.IsOn(RoR2Content.Artifacts.commandArtifactDef) || rolled.ignoreArtifactBasedPickupReplacements) return false;
            if (OptionsFor(rolled).Count(o => o.available) < 2) return false;
            if (!Queue.State.Picks.TryGetValue(key, out List<string> waiting)) Queue.State.Picks[key] = waiting = new List<string>();
            waiting.Add(Write(rolled));
            Send(master.playerCharacterMasterController.networkUser);
            return true;
        }

        internal static void Send(NetworkUser user)
        {
            string key = Queue.Key(user);
            List<string> waiting = Waiting(key);
            Net.SendPicks(user, waiting.Count, Queue.State.Picked(key), waiting.Count > 0 ? Read(waiting[0]) : UniquePickup.none);
        }

        /// The number has to match the pick the player was looking at, so a double click can't use up two.
        internal static void ServerChoose(NetworkUser user, int number, PickupIndex choice)
        {
            string key = Queue.Key(user);
            List<string> waiting = Waiting(key);
            CharacterBody body = user.master ? user.master.GetBody() : null;
            if (body && waiting.Count > 0 && number == Queue.State.Picked(key))
            {
                PickupPickerController.Option option = OptionsFor(Read(waiting[0])).FirstOrDefault(o => o.available && o.pickup.pickupIndex == choice);
                if (option.available)
                {
                    waiting.RemoveAt(0);
                    Queue.State.PickedOne(key);
                    Hand(body, option.pickup);
                }
            }
            Send(user);
        }

        /// Straight into the inventory, or at the player's feet if it would push something else out.
        private static void Hand(CharacterBody body, UniquePickup pickup)
        {
            if (Delivery.FitsInventory(body.inventory, pickup.pickupIndex)) Delivery.Give(body.master, pickup);
            else GenericPickupController.CreatePickup(new GenericPickupController.CreatePickupInfo
            {
                pickup = pickup,
                position = body.corePosition,
                rotation = Quaternion.identity,
            });
        }

        private static List<string> Waiting(string key) =>
            Queue.State.Picks.TryGetValue(key, out List<string> waiting) ? waiting : new List<string>();

        // Saved as the item's name, plus how long it lasts if it is temporary.
        private static string Write(UniquePickup p)
        {
            string name = PickupCatalog.GetPickupDef(p.pickupIndex).internalName;
            return p.isTempItem ? name + "*" + p.decayValue.ToString("R", CultureInfo.InvariantCulture) : name;
        }

        private static UniquePickup Read(string text)
        {
            string[] parts = text.Split('*');
            UniquePickup p = new UniquePickup(PickupCatalog.FindPickupIndex(parts[0]));
            if (parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float decay)) p.decayValue = decay;
            return p;
        }

        // ---- each player's own view ----

        /// How many picks are waiting for the local player.
        internal static int Count { get; private set; }

        /// Which pick of the run is next.
        internal static int Number { get; private set; }

        /// True from choosing until the host answers.
        internal static bool Busy { get; private set; }

        private static UniquePickup next;

        internal static void ClientState(int count, int number, UniquePickup pickup)
        {
            Count = count;
            Number = number;
            next = pickup;
            Busy = false;
        }

        internal static void ClientReset() => ClientState(0, 0, UniquePickup.none);

        internal static PickupPickerController.Option[] NextOptions() => OptionsFor(next);

        internal static void Choose(NetworkUser user, PickupIndex choice)
        {
            Busy = true;
            Net.SendChoice(user, Number, choice);
        }
    }
}
