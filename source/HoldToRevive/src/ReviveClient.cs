using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace HoldToRevive
{
    /// <summary>Every player: reports held Interact to the host and shows the downed markers.</summary>
    internal sealed class ReviveClient : MonoBehaviour
    {
        private const float HeartbeatInterval = 0.5f;

        /// <summary>The host repeats the state every second while anyone is down.</summary>
        private const float StateTimeout = 5f;

        private sealed class LocalHold
        {
            /// <summary>Body being revived from; stays set until Interact is released.</summary>
            public GameObject Body;
            public uint Reviver;
            public uint Target;
            public float HeartbeatTimer;
        }

        private static readonly List<LocalHold> Holds = new List<LocalHold>();

        private readonly Dictionary<uint, DownedMarker> markers = new Dictionary<uint, DownedMarker>();
        private readonly List<uint> stale = new List<uint>();
        private List<DownedPlayer> downed = new List<DownedPlayer>();
        private float holdSeconds = 6f;
        private float radius = 4f;
        private float stateAge;

        internal static bool IsReviving(GameObject body)
        {
            foreach (LocalHold hold in Holds)
            {
                if (hold.Body && hold.Body == body)
                {
                    return true;
                }
            }
            return false;
        }

        internal void OnDownedState(NetworkMessage netMessage)
        {
            DownedStateMessage message = netMessage.ReadMessage<DownedStateMessage>();
            holdSeconds = message.HoldSeconds;
            radius = message.Radius;
            downed = message.Downed;
            stateAge = 0f;

            foreach (DownedPlayer player in downed)
            {
                if (!markers.TryGetValue(player.Master, out DownedMarker marker))
                {
                    marker = new DownedMarker(transform, player.Master, player.Position, radius);
                    markers.Add(player.Master, marker);
                }
                marker.SetElapsed(player.Elapsed);
                marker.SetRemaining(player.Remaining);
            }

            stale.Clear();
            foreach (uint id in markers.Keys)
            {
                if (!TryGetDowned(id, out _))
                {
                    stale.Add(id);
                }
            }
            foreach (uint id in stale)
            {
                markers[id].Destroy();
                markers.Remove(id);
            }
        }

        internal void OnMissedXp(NetworkMessage netMessage)
        {
            foreach (KeyValuePair<uint, ulong> pair in netMessage.ReadMessage<MissedXpMessage>().Missed)
            {
                XpPenalty.Set(pair.Key, pair.Value);
            }
        }

        private void Update()
        {
            stateAge += Time.unscaledDeltaTime;
            bool paused = Time.timeScale == 0f;
            if (downed.Count > 0 && (!NetworkClient.active || !Run.instance || (stateAge > StateTimeout && !paused)))
            {
                ClearMarkers();
            }

            for (int i = 0; i < LocalUserManager.readOnlyLocalUsersList.Count; i++)
            {
                if (Holds.Count <= i)
                {
                    Holds.Add(new LocalHold());
                }
                UpdateHold(LocalUserManager.readOnlyLocalUsersList[i], Holds[i]);
            }
        }

        private void LateUpdate()
        {
            if (markers.Count == 0)
            {
                return;
            }
            LocalUser user = LocalUserManager.GetFirstLocalUser();
            CameraRigController rig = user?.cameraRigController;
            Camera camera = rig ? rig.sceneCam : null;
            CharacterBody body = user?.cachedBody;
            bool canRevive = user != null && IsAbleToRevive(user)
                && (IsReviving(body.gameObject) || !IsLookingAtUsable(body));
            uint nearest = canRevive ? FindNearest(body.footPosition) : 0;
            foreach (KeyValuePair<uint, DownedMarker> pair in markers)
            {
                pair.Value.Update(camera, user, holdSeconds, pair.Key == nearest);
            }
        }

        private void ClearMarkers()
        {
            downed.Clear();
            foreach (DownedMarker marker in markers.Values)
            {
                marker.Destroy();
            }
            markers.Clear();
        }

        private void UpdateHold(LocalUser user, LocalHold hold)
        {
            CharacterBody body = user.cachedBody;
            bool interactDown = body && body.inputBank && body.inputBank.interact.down;
            uint target = 0;

            if (!interactDown || hold.Body != body.gameObject)
            {
                hold.Body = null;
            }
            if (interactDown && downed.Count > 0 && IsAbleToRevive(user))
            {
                target = FindNearest(body.footPosition);
                if (target != 0 && !hold.Body)
                {
                    if (IsLookingAtUsable(body))
                    {
                        target = 0;
                    }
                    else
                    {
                        hold.Body = body.gameObject;
                    }
                }
            }

            uint reviver = user.cachedMaster ? user.cachedMaster.netId.Value : hold.Reviver;
            hold.HeartbeatTimer -= Time.unscaledDeltaTime;
            if (target != hold.Target || (target != 0 && hold.HeartbeatTimer <= 0f))
            {
                hold.Target = target;
                hold.Reviver = reviver;
                hold.HeartbeatTimer = HeartbeatInterval;
                NetworkConnection connection = ClientScene.readyConnection;
                if (connection != null)
                {
                    connection.Send(HoldMessage.MsgType, new HoldMessage { Reviver = reviver, Target = target });
                }
            }
        }

        private bool IsAbleToRevive(LocalUser user)
        {
            CharacterBody body = user.cachedBody;
            // A dead player can still have a living body, e.g. while piloting a drone.
            return body && body.healthComponent && body.healthComponent.alive
                && user.cachedMaster && !TryGetDowned(user.cachedMaster.netId.Value, out _);
        }

        private static bool IsLookingAtUsable(CharacterBody body)
        {
            InteractionDriver driver = body.GetComponent<InteractionDriver>();
            if (!driver || !driver.currentInteractable)
            {
                return false;
            }
            IInteractable interactable = driver.currentInteractable.GetComponent<IInteractable>();
            return interactable != null
                && interactable.GetInteractability(driver.interactor) == Interactability.Available;
        }

        private uint FindNearest(Vector3 position)
        {
            uint nearest = 0;
            float nearestSqr = radius * radius;
            foreach (DownedPlayer player in downed)
            {
                float sqr = (player.Position - position).sqrMagnitude;
                if (sqr <= nearestSqr)
                {
                    nearestSqr = sqr;
                    nearest = player.Master;
                }
            }
            return nearest;
        }

        private bool TryGetDowned(uint master, out DownedPlayer result)
        {
            foreach (DownedPlayer player in downed)
            {
                if (player.Master == master)
                {
                    result = player;
                    return true;
                }
            }
            result = default;
            return false;
        }
    }
}
