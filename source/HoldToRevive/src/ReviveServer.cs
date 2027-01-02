using System;
using System.Collections.Generic;
using RoR2;
using RoR2.Navigation;
using UnityEngine;
using UnityEngine.Networking;

namespace HoldToRevive
{
    /// <summary>Host only: tracks downed players, times the holds, and performs the revive.</summary>
    internal sealed class ReviveServer : MonoBehaviour
    {
        private const float ScanInterval = 0.25f;
        private const float ActiveBroadcastInterval = 0.2f;
        private const float IdleBroadcastInterval = 1f;

        /// <summary>Slack on the range check, since the host sees clients slightly behind where they are.</summary>
        private const float RangeTolerance = 1.5f;

        private sealed class Downed
        {
            public CharacterMaster Master;
            public Vector3 Position;
            public float Remaining;
        }

        private readonly HoldTracker tracker = new HoldTracker();
        private readonly Dictionary<uint, Downed> downed = new Dictionary<uint, Downed>();

        /// <summary>
        /// Players seen alive on this stage. Someone who died last stage still reads as dead until their
        /// game finishes loading the new one, and must not be given a marker there.
        /// </summary>
        private readonly HashSet<CharacterMaster> aliveThisStage = new HashSet<CharacterMaster>();

        private readonly List<uint> completed = new List<uint>();
        private readonly List<uint> stale = new List<uint>();
        private Func<uint, uint, bool> canRevive;
        private Func<uint, bool> expired;

        /// <summary>Players nobody reached in time. They stay dead until the next stage.</summary>
        private readonly HashSet<CharacterMaster> givenUp = new HashSet<CharacterMaster>();

        private bool xpDirty;
        private float xpTimer;
        private Stage stage;
        private float scanTimer;
        private float broadcastTimer;

        private void Awake()
        {
            canRevive = CanRevive;
            expired = id => downed.TryGetValue(id, out Downed player) && player.Remaining <= 0f;
            XpPenalty.TeamGainedExperience += CountMissedXp;
        }

        internal void OnHoldMessage(NetworkMessage netMessage)
        {
            HoldMessage message = netMessage.ReadMessage<HoldMessage>();
            CharacterMaster reviver = FindMaster(message.Reviver);
            PlayerCharacterMasterController player = reviver ? reviver.playerCharacterMasterController : null;
            NetworkUser user = player ? player.networkUser : null;
            if (!user || user.connectionToClient == null
                || user.connectionToClient.connectionId != netMessage.conn.connectionId)
            {
                return;
            }
            tracker.SetHold(message.Reviver, message.Target);
            broadcastTimer = 0f;
        }

        private void FixedUpdate()
        {
            if (!NetworkServer.active || !Run.instance || !Stage.instance || Run.instance.isGameOverServer)
            {
                Reset();
                return;
            }
            if (stage != Stage.instance)
            {
                Reset();
                stage = Stage.instance;
            }

            scanTimer -= Time.fixedDeltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = ScanInterval;
                ScanPlayers();
            }

            SendMissedXp();

            if (downed.Count == 0)
            {
                return;
            }

            completed.Clear();
            tracker.Tick(Time.fixedDeltaTime, HoldToRevivePlugin.HoldSeconds.Value, canRevive, expired,
                completed);
            foreach (uint id in completed)
            {
                if (downed.TryGetValue(id, out Downed player))
                {
                    Revive(player);
                    downed.Remove(id);
                    Broadcast();
                }
            }

            ExpireDowned();

            broadcastTimer -= Time.fixedDeltaTime;
            if (broadcastTimer <= 0f && downed.Count > 0)
            {
                Broadcast();
            }
        }

        private void Reset()
        {
            tracker.Clear();
            aliveThisStage.Clear();
            givenUp.Clear();
            scanTimer = 0f;
            stage = null;
            if (downed.Count > 0)
            {
                downed.Clear();
                if (NetworkServer.active)
                {
                    Broadcast();
                }
            }
        }

        private void ScanPlayers()
        {
            bool changed = false;

            givenUp.RemoveWhere(master => !IsDowned(master));

            stale.Clear();
            foreach (KeyValuePair<uint, Downed> pair in downed)
            {
                if (!IsDowned(pair.Value.Master))
                {
                    stale.Add(pair.Key);
                }
            }
            foreach (uint id in stale)
            {
                downed.Remove(id);
                tracker.RemoveTarget(id);
                changed = true;
            }

            foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
            {
                CharacterMaster master = player.master;
                if (!master)
                {
                    continue;
                }
                uint id = master.netId.Value;
                if (downed.ContainsKey(id) || givenUp.Contains(master))
                {
                    continue;
                }
                if (!IsDowned(master))
                {
                    CharacterBody body = master.GetBody();
                    if (body && body.healthComponent && body.healthComponent.alive)
                    {
                        aliveThisStage.Add(master);
                        givenUp.Remove(master);
                    }
                }
                else if (aliveThisStage.Contains(master))
                {
                    downed.Add(id, new Downed
                    {
                        Master = master,
                        Position = FindReachablePosition(master),
                        Remaining = HoldToRevivePlugin.ReviveWindow.Value
                    });
                    changed = true;
                }
            }

            if (changed)
            {
                Broadcast();
            }
        }

        /// <summary>Counts down each window and drops the bodies nobody started on in time.</summary>
        private void ExpireDowned()
        {
            stale.Clear();
            foreach (KeyValuePair<uint, Downed> pair in downed)
            {
                pair.Value.Remaining = Mathf.Max(0f, pair.Value.Remaining - Time.fixedDeltaTime);
                if (pair.Value.Remaining <= 0f && tracker.GetElapsed(pair.Key) <= 0f)
                {
                    stale.Add(pair.Key);
                }
            }
            if (stale.Count == 0)
            {
                return;
            }
            foreach (uint id in stale)
            {
                givenUp.Add(downed[id].Master);
                downed.Remove(id);
                tracker.RemoveTarget(id);
            }
            Broadcast();
        }

        /// <summary>Called for every XP award to the player team.</summary>
        private void CountMissedXp(ulong experience)
        {
            foreach (PlayerCharacterMasterController player in PlayerCharacterMasterController.instances)
            {
                CharacterMaster master = player.master;
                if (master && aliveThisStage.Contains(master) && IsDowned(master))
                {
                    uint id = master.netId.Value;
                    XpPenalty.Missed.TryGetValue(id, out ulong missed);
                    XpPenalty.Set(id, missed + experience);
                    xpDirty = true;
                }
            }
        }

        /// <summary>A few times a second while it grows, and now and then for anyone who joined late.</summary>
        private void SendMissedXp()
        {
            xpTimer -= Time.fixedDeltaTime;
            if (xpTimer > 0f || XpPenalty.Missed.Count == 0)
            {
                return;
            }
            NetworkServer.SendToAll(MissedXpMessage.MsgType, new MissedXpMessage { Missed = XpPenalty.Missed });
            xpTimer = xpDirty ? 0.25f : 3f;
            xpDirty = false;
        }

        /// <summary>Dead with no Dio's Best Friend or other self-revive left to trigger.</summary>
        private static bool IsDowned(CharacterMaster master)
        {
            return master
                && !master.cannotRevive
                && master.lostBodyToDeath
                && master.playerCharacterMasterController
                && master.playerCharacterMasterController.isConnected
                && master.IsDeadAndOutOfLivesServer();
        }

        private bool CanRevive(uint reviverId, uint targetId)
        {
            if (downed.ContainsKey(reviverId) || !downed.TryGetValue(targetId, out Downed target))
            {
                return false;
            }
            CharacterMaster reviver = FindMaster(reviverId);
            CharacterBody body = reviver ? reviver.GetBody() : null;
            if (!body || !body.healthComponent || !body.healthComponent.alive)
            {
                return false;
            }
            float range = HoldToRevivePlugin.Radius.Value + RangeTolerance;
            return (body.footPosition - target.Position).sqrMagnitude <= range * range;
        }

        private static CharacterMaster FindMaster(uint id)
        {
            GameObject masterObject = NetworkServer.FindLocalObject(new NetworkInstanceId(id));
            return masterObject ? masterObject.GetComponent<CharacterMaster>() : null;
        }

        /// <summary>
        /// Where the player died, moved to ground a teammate can stand on if they died in mid-air,
        /// off a ledge, or in a pit.
        /// </summary>
        private static Vector3 FindReachablePosition(CharacterMaster master)
        {
            Vector3 position = master.CalculateSafeRespawnPosition();
            bool hasGround = Physics.Raycast(position + Vector3.up, Vector3.down, out RaycastHit hit, 1000f,
                LayerIndex.world.mask, QueryTriggerInteraction.Ignore);
            Vector3 ground = hasGround ? hit.point : position;

            NodeGraph nodes = SceneInfo.instance ? SceneInfo.instance.groundNodes : null;
            if (nodes)
            {
                NodeGraph.NodeIndex nearest = nodes.FindClosestNode(ground, HullClassification.Human);
                if (nodes.GetNodePosition(nearest, out Vector3 nodePosition)
                    && (!hasGround || (nodePosition - ground).sqrMagnitude > 25f * 25f))
                {
                    return nodePosition;
                }
            }
            return ground;
        }

        private static void Revive(Downed player)
        {
            try
            {
                // Same sequence the game uses for the Shrine of Shaping.
                CharacterBody body = player.Master.Respawn(player.Position,
                    Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), wasRevivedMidStage: true);
                if (!body)
                {
                    HoldToRevivePlugin.Log.LogError($"Reviving {player.Master.name} produced no body.");
                    return;
                }
                body.AddTimedBuff(RoR2Content.Buffs.Immune, 3f);
                foreach (EntityStateMachine machine in body.GetComponents<EntityStateMachine>())
                {
                    machine.initialStateType = machine.mainStateType;
                }

                GameObject effect = LegacyResourcesAPI.Load<GameObject>("Prefabs/Effects/HippoRezEffect");
                if (effect)
                {
                    EffectManager.SpawnEffect(effect, new EffectData
                    {
                        origin = player.Position,
                        rotation = body.transform.rotation
                    }, transmit: true);
                }
            }
            catch (Exception e)
            {
                HoldToRevivePlugin.Log.LogError($"Revive failed: {e}");
            }
        }

        private void Broadcast()
        {
            DownedStateMessage message = new DownedStateMessage
            {
                HoldSeconds = HoldToRevivePlugin.HoldSeconds.Value,
                Radius = HoldToRevivePlugin.Radius.Value
            };
            bool anyActive = false;
            foreach (KeyValuePair<uint, Downed> pair in downed)
            {
                float elapsed = tracker.GetElapsed(pair.Key);
                anyActive |= elapsed > 0f;
                message.Downed.Add(new DownedPlayer
                {
                    Master = pair.Key,
                    Position = pair.Value.Position,
                    Elapsed = elapsed,
                    Remaining = pair.Value.Remaining
                });
            }
            NetworkServer.SendToAll(DownedStateMessage.MsgType, message);
            broadcastTimer = anyActive ? ActiveBroadcastInterval : IdleBroadcastInterval;
        }
    }
}
