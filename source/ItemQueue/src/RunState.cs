using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ItemQueue
{
    /// What the host remembers about one run: each player's remaining queue, how many delivered
    /// items they have had, and the ones they still have to choose. Plain data, so it can be saved and tested on its own.
    internal sealed class RunState
    {
        /// Player key to the internal names of the items still queued, in order.
        internal readonly Dictionary<string, List<string>> Queues = new Dictionary<string, List<string>>();

        /// Player key to turns taken by the delivery artifact.
        internal readonly Dictionary<string, int> Turns = new Dictionary<string, int>();

        /// Player key to the delivered items they haven't chosen yet, oldest first.
        internal readonly Dictionary<string, List<string>> Picks = new Dictionary<string, List<string>>();

        // Not saved: these only tell apart messages that crossed on the way.
        private readonly Dictionary<string, int> taken = new Dictionary<string, int>();
        private readonly Dictionary<string, int> picked = new Dictionary<string, int>();

        /// How many items have left this player's queue, so an edit made before that can be spotted.
        internal int Taken(string player) => taken.TryGetValue(player, out int n) ? n : 0;
        internal void TookOne(string player) => taken[player] = Taken(player) + 1;

        /// How many delivered items this player has chosen.
        internal int Picked(string player) => picked.TryGetValue(player, out int n) ? n : 0;
        internal void PickedOne(string player) => picked[player] = Picked(player) + 1;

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

        /// Players who are out lose the turns that pass, so they don't collect them all on returning.
        internal void Skip(IEnumerable<string> players, string taker)
        {
            int turn = Turns.TryGetValue(taker, out int t) ? t : 0;
            foreach (string p in players)
                if (!Turns.TryGetValue(p, out int n) || n < turn) Turns[p] = turn;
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
            foreach (KeyValuePair<string, List<string>> p in Picks)
                if (p.Value.Count > 0) text.Append("picks|").Append(p.Key).Append('|').Append(string.Join(",", p.Value)).Append('\n');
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
                else if (parts[0] == "picks") state.Picks[parts[1]] = SplitNames(parts[2]);
                else if (parts[0] == "turns" && int.TryParse(parts[2], out int n)) state.Turns[parts[1]] = n;
            }
            return state;
        }

        internal static List<string> SplitNames(string names) =>
            (names ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).ToList();
    }
}
