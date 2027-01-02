using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ModCheck
{
    internal sealed class Notice
    {
        public string Title;
        public string Body;
        /// Plain text for the clipboard, or null when there is nothing worth copying.
        public string Copy;
    }

    internal enum Stage { NeverAnswered, Joining, Playing }

    internal static class Messages
    {
        private const int DialogLines = 12;
        private const int ChatNames = 5;

        internal static Notice Mismatch(string host, Comparison mods)
        {
            string who = host.Length > 0 ? host : "The host";
            if (mods.Required.Count == 0)
                return new Notice
                {
                    Title = "Your mods don't match",
                    Body = $"{who} has the same mods as you, but they loaded in a different order. Import the same r2modman profile on both sides, then restart the game."
                };
            return new Notice
            {
                Title = "Your mods don't match",
                Body = $"{who}'s game turned you away because your mods differ. Fix these in r2modman, then restart the game.\n" + Rows(DialogLines, mods.Required),
                Copy = CopyText(mods)
            };
        }

        /// reason is the game's own text, or empty if the host gave none.
        internal static Notice Kicked(string title, string reason) => new Notice
        {
            Title = title,
            Body = string.IsNullOrWhiteSpace(reason) ? "The host closed the connection without giving a reason." : reason
        };

        /// mods is null when the host shares no list.
        internal static Notice Dropped(Stage stage, string host, Comparison mods)
        {
            string whose = host.Length > 0 ? host + "'s game" : "the host";
            if (stage == Stage.NeverAnswered)
                return new Notice { Title = "Could not join", Body = Capital(whose) + " did not answer. It may be closed or full, or the connection may be blocked." };

            string body = stage == Stage.Joining
                ? $"The connection to {whose} dropped before you got in."
                : $"The connection to {whose} dropped.";
            string copy = null;
            if (mods == null) body += "\n\nThe host is not sharing a mod list, so your mods could not be compared.";
            else if (mods.Required.Count + mods.Unchecked.Count == 0) body += "\n\nYour mods match, so they are probably not the cause.";
            else
            {
                body += " Your mods differ, which may be the cause.\n" + Rows(DialogLines, mods.Required, mods.Unchecked);
                copy = CopyText(mods);
            }
            return new Notice { Title = stage == Stage.Joining ? "Could not join" : "Connection lost", Body = body, Copy = copy };
        }

        /// What the host reads in chat. mods is null when the player shares no list.
        internal static List<string> ForHost(string player, Comparison mods)
        {
            string who = player.Length > 0 ? player : "A player";
            var lines = new List<string> { $"<color=#FFB84D>{who} could not join: their mods don't match yours.</color>" };
            if (mods == null) { lines.Add("Their game lists what to change. To see it here, they need ModCheck too."); return lines; }
            if (mods.Required.Count == 0) { lines.Add("You have the same mods, loaded in a different order. Share one r2modman profile."); return lines; }
            Changes c = mods.Required;
            if (c.Install.Count > 0) lines.Add("They need to install: " + Names(c.Install, x => x.Name + Space(x.Host)));
            if (c.Version.Count > 0) lines.Add("They need another version: " + Names(c.Version, x => $"{x.Name} (theirs {Or(x.Player)}, yours {Or(x.Host)})"));
            if (c.TurnOff.Count > 0) lines.Add("They need to turn off: " + Names(c.TurnOff, x => x.Name));
            return lines;
        }

        internal static string HostVersion(string player, string theirs, string yours) =>
            $"<color=#FFB84D>{(player.Length > 0 ? player : "A player")} could not join: their game is version {theirs}, yours is {yours}.</color>";

        private static string Names(List<Change> list, Func<Change, string> show)
        {
            string text = string.Join(", ", list.Take(ChatNames).Select(show));
            return list.Count > ChatNames ? $"{text} and {list.Count - ChatNames} more" : text;
        }

        private static string Rows(int room, params Changes[] parts)
        {
            var groups = new[]
            {
                (Title: "Install or turn on", Rows: parts.SelectMany(p => p.Install).Select(c => c.Name + Space(c.Host)).ToList()),
                (Title: "Change version", Rows: parts.SelectMany(p => p.Version).Select(c => $"{c.Name}: you have {Or(c.Player)}, host has {Or(c.Host)}").ToList()),
                (Title: "Turn off", Rows: parts.SelectMany(p => p.TurnOff).Select(c => c.Name).ToList())
            }.Where(g => g.Rows.Count > 0).ToArray();

            // Share the room out a row at a time so a long group cannot hide the others.
            var shown = new int[groups.Length];
            for (bool any = true; any && room > 0;)
            {
                any = false;
                for (int i = 0; i < groups.Length && room > 0; i++)
                    if (shown[i] < groups[i].Rows.Count) { shown[i]++; room--; any = true; }
            }
            var sb = new StringBuilder();
            for (int i = 0; i < groups.Length; i++)
            {
                sb.Append("\n<b>").Append(groups[i].Title).Append("</b>\n");
                foreach (string row in groups[i].Rows.Take(shown[i])) sb.Append(row).Append('\n');
                int left = groups[i].Rows.Count - shown[i];
                if (left > 0) sb.Append("and ").Append(left).Append(" more (use Copy list)\n");
            }
            return sb.ToString().TrimEnd('\n');
        }

        private static string CopyText(Comparison mods)
        {
            var sb = new StringBuilder();
            void Part(string title, Changes c)
            {
                if (c.Count == 0) return;
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(title).Append("\r\n");
                foreach (Change x in c.Install) sb.Append("- Install or turn on: ").Append(x.Name).Append(Space(x.Host)).Append("\r\n");
                foreach (Change x in c.Version) sb.Append("- Change version: ").Append(x.Name).Append(" from ").Append(Or(x.Player)).Append(" to ").Append(Or(x.Host)).Append("\r\n");
                foreach (Change x in c.TurnOff) sb.Append("- Turn off: ").Append(x.Name).Append(Space(x.Player)).Append("\r\n");
            }
            Part("To match the host's mods:", mods.Required);
            Part("Also different, but the game does not check these:", mods.Unchecked);
            return sb.ToString();
        }

        private static string Space(string version) => version.Length > 0 ? " " + version : "";
        private static string Or(string version) => version.Length > 0 ? version : "unknown";
        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
