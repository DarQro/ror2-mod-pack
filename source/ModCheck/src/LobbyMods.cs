using System;
using System.Collections.Generic;
using Facepunch.Steamworks;
using RoR2;
using UnityEngine;
using PlatformID = RoR2.PlatformID;

namespace ModCheck
{
    /// Shares mod lists through the Steam lobby, so they are known before and after a connection.
    internal sealed class LobbyMods : MonoBehaviour
    {
        internal const string Key = "shmos_mods";

        private static List<ModEntry> mine;
        private static string payload;
        private static readonly Dictionary<ulong, string> members = new Dictionary<ulong, string>();

        private ulong sentTo;
        private float nextTick;
        private bool failed;

        internal static List<ModEntry> Mine
        {
            get
            {
                if (mine == null) { mine = ModList.Installed(); payload = ModList.Encode(mine); }
                return mine;
            }
        }

        private static string Payload => Mine != null ? payload : null;

        private void Awake()
        {
            SteamworksLobbyDataGenerator.getAdditionalKeyValues += AddToLobby;
            NetworkModCompatibilityHelper.onUpdated += () => { mine = null; sentTo = 0; };
        }

        // Called while the game rebuilds the lobby data, which must not fail because of us.
        private static void AddToLobby(List<KeyValuePair<string, string>> data)
        {
            try
            {
                if (ModCheckPlugin.ShareModList.Value && Payload != null) data.Add(new KeyValuePair<string, string>(Key, Payload));
            }
            catch (Exception e) { ModCheckPlugin.Log.LogWarning("Could not share the mod list: " + e.Message); }
        }

        private void Update()
        {
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 1f;
            try { Tick(); failed = false; }
            catch (Exception e)
            {
                if (!failed) ModCheckPlugin.Log.LogWarning("Could not read the lobby: " + e.Message);
                failed = true;
            }
        }

        private void Tick()
        {
            Lobby lobby = Client.Instance?.Lobby;
            if (lobby == null || !lobby.IsValid) { sentTo = 0; members.Clear(); return; }
            if (sentTo != lobby.CurrentLobby && ModCheckPlugin.ShareModList.Value)
            {
                sentTo = lobby.CurrentLobby;
                if (Payload != null) lobby.SetMemberData(Key, Payload);
            }
            if (!lobby.IsOwner) return;
            // Someone who is turned away leaves the lobby at once and takes their list with them.
            ulong[] present = lobby.GetMemberIDs();
            foreach (ulong id in new List<ulong>(members.Keys)) if (Array.IndexOf(present, id) < 0) members.Remove(id);
            foreach (ulong id in present) if (id != Client.Instance.SteamId && !members.ContainsKey(id)) Remember(lobby, id);
        }

        private static string Remember(Lobby lobby, ulong id)
        {
            string data = lobby.GetMemberData(id, Key);
            if (ModList.Decode(data) == null) return null;
            return members[id] = data;
        }

        /// Null when that player shares no list.
        internal static List<ModEntry> OfMember(ulong id)
        {
            if (members.TryGetValue(id, out string data)) return ModList.Decode(data);
            Lobby lobby = Client.Instance?.Lobby;
            return lobby != null && lobby.IsValid ? ModList.Decode(Remember(lobby, id)) : null;
        }

        /// Null when this is not the lobby of that host, or they share no list.
        internal static List<ModEntry> OfHost(PlatformID host)
        {
            Lobby lobby = Client.Instance?.Lobby;
            if (lobby == null || !lobby.IsValid || lobby.CurrentLobbyData == null) return null;
            if (PlatformSystems.lobbyManager.newestLobbyData.serverId != host) return null;
            return ModList.Decode(lobby.CurrentLobbyData.GetData(Key));
        }

        internal static string NameOf(ulong id)
        {
            try
            {
                string name = ModList.Clean(Client.Instance?.Friends.GetName(id));
                return name == "[unknown]" ? "" : name;
            }
            catch { return ""; }
        }
    }
}
