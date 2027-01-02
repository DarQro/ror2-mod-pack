using System.Collections.Generic;
using System.Linq;

namespace ModCheck
{
    internal sealed class Change
    {
        public string Name;
        /// Empty when that side does not have the mod.
        public string Player = "";
        public string Host = "";
    }

    internal sealed class Changes
    {
        public readonly List<Change> Install = new List<Change>();
        public readonly List<Change> Version = new List<Change>();
        public readonly List<Change> TurnOff = new List<Change>();
        public int Count => Install.Count + Version.Count + TurnOff.Count;
    }

    /// What the joining player would have to change to match the host.
    internal sealed class Comparison
    {
        /// The host turns the player away over these.
        public readonly Changes Required = new Changes();
        /// The game does not check these, but they can still break a session.
        public readonly Changes Unchecked = new Changes();

        /// Any argument but the two checked lists may be null when it is not known.
        internal static Comparison Of(IEnumerable<string> playerChecked, IEnumerable<string> hostChecked, List<ModEntry> player, List<ModEntry> host)
        {
            var result = new Comparison();
            Dictionary<string, string> mine = Parse(playerChecked), theirs = Parse(hostChecked);
            Dictionary<string, ModEntry> mineAll = ByGuid(player), theirsAll = ByGuid(host);

            foreach (string guid in mine.Keys.Union(theirs.Keys))
            {
                bool inMine = mine.TryGetValue(guid, out string myVersion), inTheirs = theirs.TryGetValue(guid, out string hostVersion);
                if (inMine && inTheirs && myVersion == hostVersion) continue;
                mineAll.TryGetValue(guid, out ModEntry a);
                theirsAll.TryGetValue(guid, out ModEntry b);
                a = a ?? (inMine ? new ModEntry { Guid = guid, Version = myVersion } : null);
                b = b ?? (inTheirs ? new ModEntry { Guid = guid, Version = hostVersion } : null);
                Add(result.Required, a, b);
            }
            if (player != null && host != null)
                foreach (string guid in mineAll.Keys.Union(theirsAll.Keys))
                {
                    if (mine.ContainsKey(guid) || theirs.ContainsKey(guid)) continue;
                    mineAll.TryGetValue(guid, out ModEntry a);
                    theirsAll.TryGetValue(guid, out ModEntry b);
                    if (a != null && b != null && a.Version == b.Version && a.PackageVersion == b.PackageVersion) continue;
                    Add(result.Unchecked, a, b);
                }
            return result;
        }

        /// The checked part of a shared list, in the form the game uses.
        internal static IEnumerable<string> CheckedLines(List<ModEntry> mods) =>
            mods.Where(m => m.Rule != Rule.Undeclared).Select(m => m.Rule == Rule.SameVersion ? m.Guid + ";" + m.Version : m.Guid);

        private static void Add(Changes to, ModEntry player, ModEntry host)
        {
            ModEntry named = host != null && host.Package.Length > 0 ? host : player != null && player.Package.Length > 0 ? player : host ?? player;
            var change = new Change { Name = named.Name };
            if (player != null && host != null)
            {
                // The number r2modman shows is more use than the one in the code, if it tells them apart.
                bool packages = player.PackageVersion.Length > 0 && host.PackageVersion.Length > 0 && player.PackageVersion != host.PackageVersion;
                change.Player = packages ? player.PackageVersion : player.Version;
                change.Host = packages ? host.PackageVersion : host.Version;
            }
            else if (host != null) change.Host = host.PackageVersion.Length > 0 ? host.PackageVersion : host.Version;
            else change.Player = player.PackageVersion.Length > 0 ? player.PackageVersion : player.Version;

            List<Change> list = player == null ? to.Install : host == null ? to.TurnOff : to.Version;
            // One package can hold several plugins.
            if (list.Any(c => c.Name == change.Name && c.Player == change.Player && c.Host == change.Host)) return;
            int at = list.FindIndex(c => string.Compare(c.Name, change.Name, System.StringComparison.OrdinalIgnoreCase) > 0);
            list.Insert(at < 0 ? list.Count : at, change);
        }

        private static Dictionary<string, string> Parse(IEnumerable<string> lines)
        {
            var result = new Dictionary<string, string>();
            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line)) continue;
                ModList.Split(line, out string guid, out string version);
                if (guid.Length > 0) result[guid] = version;
            }
            return result;
        }

        private static Dictionary<string, ModEntry> ByGuid(List<ModEntry> mods)
        {
            var result = new Dictionary<string, ModEntry>();
            if (mods != null) foreach (ModEntry mod in mods) result[mod.Guid] = mod;
            return result;
        }
    }
}
