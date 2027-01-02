using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using RoR2;
using RoR2.Networking;
using RoR2.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ModCheck
{
    /// Joining side: says why a connection ended.
    internal sealed class Explainer : MonoBehaviour
    {
        internal static Explainer Instance;

        // The connection we are in, or were in last.
        private HostDescription host = HostDescription.none;
        private string hostName = "";
        private List<ModEntry> hostMods;
        private bool connected;

        private bool handlingKick;
        private bool droppedByItself;
        private Stage stage;

        private static NetworkManagerSystem Net => NetworkManagerSystem.singleton;

        internal static void Init(Harmony harmony, GameObject owner)
        {
            Instance = owner.AddComponent<Explainer>();
            harmony.CreateClassProcessor(typeof(Patches)).Patch();
            NetworkManagerSystem.onStartClientGlobal += _ => Guard(Instance.Started);
            NetworkManagerSystem.onClientConnectGlobal += _ => Guard(Instance.Connected);
            NetworkManagerSystem.onStopClientGlobal += () => Guard(Instance.Stopping);
            NetworkManagerSystem.onClientDisconnectGlobal += _ => Guard(Instance.Disconnected);
        }

        // These run inside the game's own connection code.
        private static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e) { ModCheckPlugin.Log.LogError(e); }
        }

        private void Started()
        {
            droppedByItself = connected = false;
            if (!Net.desiredHost.isRemote) { host = HostDescription.none; return; }
            // A rejoin after a drop has no lobby to read, so keep what we know about the same host.
            if (!host.Equals(Net.desiredHost)) { hostMods = null; hostName = ""; }
            host = Net.desiredHost;
            ReadLobby();
        }

        private void Connected()
        {
            if (!host.isRemote) return;
            connected = true;
            ReadLobby();
        }

        private void ReadLobby()
        {
            if (host.hostType != HostDescription.HostType.Steam) return;
            hostMods = LobbyMods.OfHost(host.userID) ?? hostMods;
            if (hostName.Length == 0) hostName = LobbyMods.NameOf(host.userID.ID);
        }

        /// Leaving on purpose clears or changes the target first. If it is still set, the connection broke.
        private void Stopping()
        {
            if (handlingKick || !Net.desiredHost.isRemote || !Net.actedUponDesiredHost) return;
            droppedByItself = true;
            stage = !connected ? Stage.NeverAnswered : Run.instance || PreGameController.instance ? Stage.Playing : Stage.Joining;
        }

        private void Disconnected()
        {
            if (handlingKick || !droppedByItself) return;
            droppedByItself = false;
            // RunKeeper reports on its own attempts.
            if (RunKeeper.Working) return;
            Comparison mods = hostMods == null ? null : Comparison.Of(
                NetworkModCompatibilityHelper.networkModList, Comparison.CheckedLines(hostMods), LobbyMods.Mine, hostMods);
            StartCoroutine(AfterDrop(Messages.Dropped(stage, hostName, mods), mods != null && mods.Required.Count + mods.Unchecked.Count > 0));
        }

        private IEnumerator AfterDrop(Notice notice, bool modsDiffer)
        {
            yield return new WaitForSecondsRealtime(1f);
            bool retried = RunKeeper.Working;
            while (RunKeeper.Working) yield return null;
            // Back in, or RunKeeper has already said that it could not get back.
            if (retried && (NetworkClient.active || !modsDiffer)) yield break;
            yield return Show(notice);
        }

        internal void Kicked(NetworkManagerSystem.BaseKickReason reason)
        {
            Notice notice = Describe(reason);
            handlingKick = true;
            try { if (Net) Net.StopClient(); }
            catch (Exception e) { ModCheckPlugin.Log.LogError(e); }
            finally { handlingKick = droppedByItself = false; }
            if (notice != null) Open(notice);
        }

        /// Null when nothing should be shown.
        internal Notice Describe(NetworkManagerSystem.BaseKickReason reason)
        {
            try
            {
                if (reason is NetworkManagerSystem.ModMismatchKickReason mismatch)
                    return Messages.Mismatch(hostName, Comparison.Of(
                        NetworkModCompatibilityHelper.networkModList, mismatch.serverModList ?? Array.Empty<string>(), LobbyMods.Mine, hostMods));
                // RunKeeper tries again after these two.
                if (reason is NetworkManagerSystem.SimpleLocalizedKickReason simple && RunKeeper.Working &&
                    (simple.baseToken == "KICK_REASON_SERVERFULL" || simple.baseToken == "KICK_REASON_ACCOUNT_ALREADY_ON_SERVER")) return null;
            }
            catch (Exception e) { ModCheckPlugin.Log.LogError(e); }
            return Messages.Kicked(Text("DISCONNECTED", null), GameText(reason));
        }

        private static string GameText(NetworkManagerSystem.BaseKickReason reason)
        {
            if (reason == null) return "";
            try
            {
                reason.GetDisplayTokenAndFormatParams(out string token, out object[] args);
                return Text(token, args);
            }
            catch (Exception e) { ModCheckPlugin.Log.LogError(e); return ""; }
        }

        internal static Func<string, string> Translate = Language.GetString;

        private static string Text(string token, object[] args)
        {
            if (string.IsNullOrEmpty(token)) return "";
            string text = Translate(token);
            if (args == null || args.Length == 0) return text;
            try { return string.Format(text, args); }
            catch (FormatException) { return text; }
        }

        internal static Action<Notice> Open = notice => Instance.StartCoroutine(Instance.Show(notice));

        private IEnumerator Show(Notice notice)
        {
            ModCheckPlugin.Log.LogInfo(notice.Title + ": " + (notice.Copy ?? notice.Body));
            float deadline = Time.unscaledTime + 20f;
            yield return null;
            while (NetworkManagerSystem.isLoadingScene && Time.unscaledTime < deadline) yield return null;

            // Not DialogBoxManager: it drops the message when another dialog is already open.
            SimpleDialogBox box = SimpleDialogBox.Create();
            box.headerLabel.text = notice.Title;
            box.descriptionLabel.text = notice.Body;
            box.AddCancelButton(CommonLanguageTokens.ok);
            if (notice.Copy != null) box.AddActionButton(() => GUIUtility.systemCopyBuffer = notice.Copy, "Copy list", false);
            box.rootObject.transform.SetParent(RoR2Application.instance.mainCanvas.transform);
            DialogBoxManager.SelectButton(box);
        }

        /// RunKeeper rejoins dropped runs and has its own messages for that.
        private static class RunKeeper
        {
            private static bool looked;
            private static FieldInfo instance;
            private static PropertyInfo working;

            internal static bool Working
            {
                get
                {
                    if (!looked)
                    {
                        looked = true;
                        if (Chainloader.PluginInfos.TryGetValue("com.shmos.runkeeper", out BepInEx.PluginInfo info) && info.Instance)
                        {
                            Type type = info.Instance.GetType().Assembly.GetType("RunKeeper.Reconnect");
                            instance = type?.GetField("Instance", AccessTools.all);
                            working = type?.GetProperty("Working", AccessTools.all);
                        }
                    }
                    object target = working != null ? instance?.GetValue(null) : null;
                    return target != null && (bool)working.GetValue(target);
                }
            }
        }

        [HarmonyPatch]
        private static class Patches
        {
            [HarmonyPrefix, HarmonyPatch(typeof(NetworkManagerSystem), nameof(NetworkManagerSystem.HandleKick), typeof(NetworkMessage))]
            private static bool Kick(NetworkMessage netMsg)
            {
                NetworkManagerSystem.BaseKickReason reason = null;
                try { reason = netMsg.ReadMessage<NetworkManagerSystem.KickMessage>().kickReason; }
                catch (Exception e) { ModCheckPlugin.Log.LogError(e); }
                ModCheckPlugin.Log.LogInfo("The host ended the connection: " + (reason == null ? "no reason" : reason.GetType().Name));
                Instance.Kicked(reason);
                return false;
            }
        }
    }
}
