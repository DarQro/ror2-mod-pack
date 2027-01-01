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

        /// Keeps one message inside a single network packet.
        internal const int MaxQueue = 250;

        private static int Channel => QosChannelIndex.defaultReliable.intVal;

        /// Player to host: my queue for this run. Host to player: what is left of it.
        private sealed class QueueMessage : MessageBase
        {
            public byte controller;
            public int skipped;
            public List<PickupIndex> items = new List<PickupIndex>();

            public override void Serialize(NetworkWriter writer)
            {
                writer.Write(controller);
                writer.WritePackedUInt32((uint)skipped);
                writer.WritePackedUInt32((uint)items.Count);
                foreach (PickupIndex item in items) writer.WritePackedUInt32((uint)item.value);
            }

            public override void Deserialize(NetworkReader reader)
            {
                controller = reader.ReadByte();
                skipped = (int)reader.ReadPackedUInt32();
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

        internal static void SubmitQueue(NetworkUser user, List<PickupIndex> items) =>
            ClientScene.readyConnection.SendByChannel(SubmitType,
                new QueueMessage { controller = (byte)user.playerControllerId, items = items.Take(MaxQueue).ToList() }, Channel);

        internal static void SendState(NetworkUser user, List<PickupIndex> items, int skipped) =>
            user.connectionToClient?.SendByChannel(StateType,
                new QueueMessage { controller = (byte)user.playerControllerId, skipped = skipped, items = items }, Channel);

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
            NetworkUser user = NetworkUser.readOnlyInstancesList.FirstOrDefault(
                u => u.connectionToClient == message.conn && u.playerControllerId == m.controller);
            if (user) Queue.ServerSubmit(user, m.items);
        }

        private static void OnState(NetworkMessage message)
        {
            QueueMessage m = message.ReadMessage<QueueMessage>();
            NetworkUser first = LocalUserManager.GetFirstLocalUser()?.currentNetworkUser;
            if (first && first.playerControllerId == m.controller) Queue.ClientState(m.items, m.skipped);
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
            private static void Server() => NetworkServer.RegisterHandler(SubmitType, OnSubmit);

            [HarmonyPostfix, HarmonyPatch(typeof(NetworkMessageHandlerAttribute), nameof(NetworkMessageHandlerAttribute.RegisterClientMessages))]
            private static void Client(NetworkClient client)
            {
                client.RegisterHandler(StateType, OnState);
                client.RegisterHandler(MarksType, OnMarks);
            }
        }
    }
}
