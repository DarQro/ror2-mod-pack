using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ItemQueue
{
    /// What the host remembers about one run: each player's remaining queue and how many
    /// delivered items they have had. Plain data, so it can be saved and tested on its own.
    internal sealed class RunState
    {
        /// Player key to the internal names of the items still queued, in order.
        internal readonly Dictionary<string, List<string>> Queues = new Dictionary<string, List<string>>();

        /// Player key to turns taken by the delivery artifact.
        internal readonly Dictionary<string, int> Turns = new Dictionary<string, int>();

        /// The player whose turn it is: whoever has had the fewest, and the earliest in the list on a tie.
        /// Someone who joins late starts level with the lowest count, so they don't get a long catch-up streak.
        internal string NextTurn(IReadOnlyList<string> players)
        {
            if (players.Count == 0) return null;
            int lowest = players.Where(Turns.ContainsKey).Select(p => Turns[p]).DefaultIfEmpty(0).Min();
            foreach (string p in players)
                if (!Turns.ContainsKey(p)) Turns[p] = lowest;
            return players.First(p => Turns[p] == lowest);
        }

        internal void TookTurn(string player) => Turns[player] = (Turns.TryGetValue(player, out int n) ? n : 0) + 1;

        /// Position of the first queued item that fits, or -1.
        internal static int FirstMatch<T>(IReadOnlyList<T> queue, Func<T, bool> fits)
        {
            for (int i = 0; i < queue.Count; i++)
                if (fits(queue[i])) return i;
            return -1;
        }

        internal string Save()
        {
            StringBuilder text = new StringBuilder();
            foreach (KeyValuePair<string, List<string>> q in Queues)
                text.Append("queue|").Append(q.Key).Append('|').Append(string.Join(",", q.Value)).Append('\n');
            foreach (KeyValuePair<string, int> t in Turns)
                text.Append("turns|").Append(t.Key).Append('|').Append(t.Value).Append('\n');
            return text.ToString();
        }

        internal static RunState Load(string text)
        {
            RunState state = new RunState();
            foreach (string line in (text ?? "").Split('\n'))
            {
                string[] parts = line.Split('|');
                if (parts.Length != 3) continue;
                if (parts[0] == "queue") state.Queues[parts[1]] = SplitNames(parts[2]);
                else if (parts[0] == "turns" && int.TryParse(parts[2], out int n)) state.Turns[parts[1]] = n;
            }
            return state;
        }

        internal static List<string> SplitNames(string names) =>
            (names ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).ToList();
    }
}
