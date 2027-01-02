using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace HoldToRevive
{
    /// <summary>Client to host: this player started, kept, or stopped holding Interact on a body.</summary>
    public sealed class HoldMessage : MessageBase
    {
        public const short MsgType = 26061;

        public uint Reviver;
        public uint Target;

        public override void Serialize(NetworkWriter writer)
        {
            writer.WritePackedUInt32(Reviver);
            writer.WritePackedUInt32(Target);
        }

        public override void Deserialize(NetworkReader reader)
        {
            Reviver = reader.ReadPackedUInt32();
            Target = reader.ReadPackedUInt32();
        }
    }

    public struct DownedPlayer
    {
        public uint Master;
        public Vector3 Position;
        public float Elapsed;

        /// <summary>Seconds left to start a revive.</summary>
        public float Remaining;
    }

    /// <summary>Host to everyone: the full list of downed players plus the host's settings.</summary>
    public sealed class DownedStateMessage : MessageBase
    {
        public const short MsgType = 26062;

        public float HoldSeconds;
        public float Radius;
        public List<DownedPlayer> Downed = new List<DownedPlayer>();

        public override void Serialize(NetworkWriter writer)
        {
            writer.Write(HoldSeconds);
            writer.Write(Radius);
            writer.WritePackedUInt32((uint)Downed.Count);
            foreach (DownedPlayer player in Downed)
            {
                writer.WritePackedUInt32(player.Master);
                writer.Write(player.Position);
                writer.Write(player.Elapsed);
                writer.Write(player.Remaining);
            }
        }

        public override void Deserialize(NetworkReader reader)
        {
            HoldSeconds = reader.ReadSingle();
            Radius = reader.ReadSingle();
            uint count = reader.ReadPackedUInt32();
            Downed = new List<DownedPlayer>();
            for (uint i = 0; i < count; i++)
            {
                Downed.Add(new DownedPlayer
                {
                    Master = reader.ReadPackedUInt32(),
                    Position = reader.ReadVector3(),
                    Elapsed = reader.ReadSingle(),
                    Remaining = reader.ReadSingle()
                });
            }
        }
    }

    /// <summary>Host to everyone: the XP each player has missed by being down.</summary>
    public sealed class MissedXpMessage : MessageBase
    {
        public const short MsgType = 26063;

        public Dictionary<uint, ulong> Missed = new Dictionary<uint, ulong>();

        public override void Serialize(NetworkWriter writer)
        {
            writer.WritePackedUInt32((uint)Missed.Count);
            foreach (KeyValuePair<uint, ulong> pair in Missed)
            {
                writer.WritePackedUInt32(pair.Key);
                writer.WritePackedUInt64(pair.Value);
            }
        }

        public override void Deserialize(NetworkReader reader)
        {
            uint count = reader.ReadPackedUInt32();
            Missed = new Dictionary<uint, ulong>();
            for (uint i = 0; i < count; i++)
            {
                uint master = reader.ReadPackedUInt32();
                Missed[master] = reader.ReadPackedUInt64();
            }
        }
    }
}
