using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RoR2;
using RoR2.Networking;
using UnityEngine.Networking;

namespace ItemQueue
{
    internal static class Net
    {
        // Free numbers well above the game's own message types.
        private const short SubmitType = 7431;
        private const short StateType = 7432;
        private const short MarksType = 7433;
        private const short EditType = 7434;
        private const short PicksType = 7435;
        private const short ChoiceType = 7436;

        /// Keeps one message inside a single network packet.
        internal const int MaxQueue = 250;

        private static int Channel => QosChannelIndex.defaultReliable.intVal;

        /// Player to host: my queue for this run, or a changed one. Host to player: what is left of it.
        private sealed class QueueMessage : MessageBase
        {
            public byte controller;
            public int skipped;
            public int taken;
            public List<PickupIndex> items = new List<PickupIndex>();

            public override void Serialize(NetworkWriter writer)
            {
                writer.Write(controller);
                writer.WritePackedUInt32((uint)skipped);
                writer.WritePackedUInt32((uint)taken);
                writer.WritePackedUInt32((uint)items.Count);
                foreach (PickupIndex item in items) writer.WritePackedUInt32((uint)item.value);
            }

            public override void Deserialize(NetworkReader reader)
            {
                controller = reader.ReadByte();
                skipped = (int)reader.ReadPackedUInt32();
                taken = (int)reader.ReadPackedUInt32();
                items.Clear();
                uint count = reader.ReadPackedUInt32();
                for (uint i = 0; i < count && i < MaxQueue; i++) items.Add(new PickupIndex((int)reader.ReadPackedUInt32()));
            }
        }

        /// Host to players: these pickups on the ground will (or no longer will) follow your queue.
        private sealed class MarksMessage : MessageBase
        {
            public bool on;
            public List<NetworkInstanceId> ids = new List<NetworkInstanceId>();

            public override void Serialize(NetworkWriter writer)
            {
                writer.Write(on);
                writer.WritePackedUInt32((uint)ids.Count);
                foreach (NetworkInstanceId id in ids) writer.Write(id);
            }

            public override void Deserialize(NetworkReader reader)
            {
                on = reader.ReadBoolean();
                ids.Clear();
                uint count = reader.ReadPackedUInt32();
                for (uint i = 0; i < count && i < MaxQueue; i++) ids.Add(reader.ReadNetworkId());
            }
        }

        /// Host to player: how many delivered items wait for a choice, and the next one.
        /// Player to host: what I chose for it.
        private sealed class PickMessage : MessageBase
        {
            public byte controller;
            public int count;
            public int number;
            public PickupIndex pickup = PickupIndex.none;
            public float decay;

            public override void Serialize(NetworkWriter writer)
            {
                writer.Write(controller);
                writer.WritePackedUInt32((uint)count);
                writer.WritePackedUInt32((uint)number);
                writer.Write(pickup.value);
                writer.Write(decay);
            }

            public override void Deserialize(NetworkReader reader)
            {
                controller = reader.ReadByte();
                count = (int)reader.ReadPackedUInt32();
                number = (int)reader.ReadPackedUInt32();
                pickup = new PickupIndex(reader.ReadInt32());
                decay = reader.ReadSingle();
            }
        }

        internal static void EditQueue(NetworkUser user, List<PickupIndex> items, int taken) =>
            ClientScene.readyConnection?.SendByChannel(EditType,
                new QueueMessage { controller = (byte)user.playerControllerId, taken = taken, items = items.Take(MaxQueue).ToList() }, Channel);

        internal static void SendPicks(NetworkUser user, int count, int number, UniquePickup next) =>
            user.connectionToClient?.SendByChannel(PicksType,
                new PickMessage { controller = (byte)user.playerControllerId, count = count, number = number, pickup = next.pickupIndex, decay = next.decayValue }, Channel);

        internal static void SendChoice(NetworkUser user, int number, PickupIndex choice) =>
            ClientScene.readyConnection?.SendByChannel(ChoiceType,
                new PickMessage { controller = (byte)user.playerControllerId, number = number, pickup = choice }, Channel);

        internal static void SubmitQueue(NetworkUser user, List<PickupIndex> items) =>
            ClientScene.readyConnection.SendByChannel(SubmitType,
                new QueueMessage { controller = (byte)user.playerControllerId, items = items.Take(MaxQueue).ToList() }, Channel);

        internal static void SendState(NetworkUser user, List<PickupIndex> items, int skipped, int taken) =>
            user.connectionToClient?.SendByChannel(StateType,
                new QueueMessage { controller = (byte)user.playerControllerId, skipped = skipped, taken = taken, items = items }, Channel);

        internal static void BroadcastMark(NetworkInstanceId id, bool on) =>
            NetworkServer.SendByChannelToAll(MarksType, new MarksMessage { on = on, ids = { id } }, Channel);

        internal static void SendMarks(NetworkUser user, List<NetworkInstanceId> ids)
        {
            for (int i = 0; i < ids.Count; i += MaxQueue)
                user.connectionToClient?.SendByChannel(MarksType,
                    new MarksMessage { on = true, ids = ids.Skip(i).Take(MaxQueue).ToList() }, Channel);
        }

        private static void OnSubmit(NetworkMessage message)
        {
            QueueMessage m = message.ReadMessage<QueueMessage>();
            NetworkUser user = Sender(message, m.controller);
            if (user) Queue.ServerSubmit(user, m.items);
        }

        private static void OnEdit(NetworkMessage message)
        {
            QueueMessage m = message.ReadMessage<QueueMessage>();
            NetworkUser user = Sender(message, m.controller);
            if (user) Queue.ServerEdit(user, m.items, m.taken);
        }

        private static void OnChoice(NetworkMessage message)
        {
            PickMessage m = message.ReadMessage<PickMessage>();
            NetworkUser user = Sender(message, m.controller);
            if (user && Run.instance) Picks.ServerChoose(user, m.number, m.pickup);
        }

        private static NetworkUser Sender(NetworkMessage message, byte controller) =>
            NetworkUser.readOnlyInstancesList.FirstOrDefault(u => u.connectionToClient == message.conn && u.playerControllerId == controller);

        // The editor, previews and prompt belong to the first player on this computer.
        private static bool IsForFirst(byte controller)
        {
            NetworkUser first = LocalUserManager.GetFirstLocalUser()?.currentNetworkUser;
            return first && first.playerControllerId == controller;
        }

        private static void OnPicks(NetworkMessage message)
        {
            PickMessage m = message.ReadMessage<PickMessage>();
            if (IsForFirst(m.controller)) Picks.ClientState(m.count, m.number, new UniquePickup(m.pickup) { decayValue = m.decay });
        }

        private static void OnState(NetworkMessage message)
        {
            QueueMessage m = message.ReadMessage<QueueMessage>();
            if (IsForFirst(m.controller)) Queue.ClientState(m.items, m.skipped, m.taken);
        }

        private static void OnMarks(NetworkMessage message)
        {
            MarksMessage m = message.ReadMessage<MarksMessage>();
            Queue.ClientMarks(m.ids, m.on);
        }

        /// Adds our messages wherever the game adds its own.
        [HarmonyPatch]
        internal static class Patches
        {
            [HarmonyPostfix, HarmonyPatch(typeof(NetworkMessageHandlerAttribute), nameof(NetworkMessageHandlerAttribute.RegisterServerMessages))]
            private static void Server()
            {
                NetworkServer.RegisterHandler(SubmitType, OnSubmit);
                NetworkServer.RegisterHandler(EditType, OnEdit);
                NetworkServer.RegisterHandler(ChoiceType, OnChoice);
            }

            [HarmonyPostfix, HarmonyPatch(typeof(NetworkMessageHandlerAttribute), nameof(NetworkMessageHandlerAttribute.RegisterClientMessages))]
            private static void Client(NetworkClient client)
            {
                client.RegisterHandler(StateType, OnState);
                client.RegisterHandler(MarksType, OnMarks);
                client.RegisterHandler(PicksType, OnPicks);
            }
        }
    }
}
