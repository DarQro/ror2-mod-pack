using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Bootstrap;
using RoR2;
using Path = System.IO.Path;

namespace ModCheck
{
    internal enum Rule
    {
        SameVersion = 'S', // the host turns you away unless the version matches
        AnyVersion = 'A',  // the host turns you away unless you have it
        Undeclared = 'U'   // the mod never said, so the game does not check it
    }

    internal sealed class ModEntry
    {
        public Rule Rule;
        public string Guid = "";
        public string Version = "";
        /// What r2modman calls it. Empty when the mod is a loose file.
        public string Package = "";
        public string PackageVersion = "";

        public string Name
        {
            get
            {
                if (Package.Length > 0) return Package;
                string last = Guid.Substring(Guid.LastIndexOf('.') + 1);
                return last.Length > 0 ? last : Guid;
            }
        }
    }

    internal static class ModList
    {
        // Steam refuses lobby values longer than this.
        private const int MaxPayload = 8000;
        private const int MaxText = 128 * 1024;
        private const int MaxEntries = 1000;
        private const string Prefix = "1:";

        internal static List<ModEntry> Installed()
        {
            var checkedMods = new Dictionary<string, bool>();
            foreach (string line in NetworkModCompatibilityHelper.networkModList)
            {
                Split(line, out string guid, out string version);
                checkedMods[guid] = version.Length > 0;
            }
            var mods = new List<ModEntry>();
            foreach (PluginInfo info in Chainloader.PluginInfos.Values)
            {
                string guid = info.Metadata.GUID;
                Rule rule;
                if (checkedMods.TryGetValue(guid, out bool sameVersion)) rule = sameVersion ? Rule.SameVersion : Rule.AnyVersion;
                else if (guid == ModCheckPlugin.Guid || guid.StartsWith("com.bepis.r2api") || SaysItCanDiffer(info)) continue;
                else rule = Rule.Undeclared;
                var mod = new ModEntry { Rule = rule, Guid = guid, Version = info.Metadata.Version.ToString() };
                FindPackage(info.Location, Paths.PluginPath, mod);
                mods.Add(mod);
            }
            return mods;
        }

        // R2API leaves these out of the checked list, so having the attribute at all settles it.
        private static bool SaysItCanDiffer(PluginInfo info)
        {
            try
            {
                if (!info.Instance) return false;
                Type type = info.Instance.GetType();
                return type.Assembly.CustomAttributes.Concat(type.CustomAttributes).Any(IsCompatibility);
            }
            catch { return false; }
        }

        private static bool IsCompatibility(CustomAttributeData data) => data.AttributeType.FullName == "R2API.Utils.NetworkCompatibility";

        /// r2modman keeps each mod in plugins\Author-Mod, with the version it shows in manifest.json.
        internal static void FindPackage(string dll, string plugins, ModEntry mod)
        {
            try
            {
                if (string.IsNullOrEmpty(dll) || string.IsNullOrEmpty(plugins)) return;
                string root = Path.GetFullPath(plugins).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(dll);
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
                int end = full.IndexOf(Path.DirectorySeparatorChar, root.Length);
                if (end < 0) return;
                string folder = full.Substring(root.Length, end - root.Length);
                int dash = folder.IndexOf('-');
                if (dash < 0 || dash == folder.Length - 1) return;
                mod.Package = folder.Substring(dash + 1);
                string manifest = Path.Combine(root, folder, "manifest.json");
                if (!File.Exists(manifest)) return;
                Match match = Regex.Match(File.ReadAllText(manifest), "\"version_number\"\\s*:\\s*\"([^\"]+)\"");
                if (match.Success) mod.PackageVersion = match.Groups[1].Value;
            }
            catch (Exception e) { ModCheckPlugin.Log?.LogDebug("No package details for " + mod.Guid + ": " + e.Message); }
        }

        internal static void Split(string line, out string guid, out string version)
        {
            int at = line.IndexOf(';');
            guid = Clean(at < 0 ? line : line.Substring(0, at));
            version = at < 0 ? "" : Clean(line.Substring(at + 1));
        }

        /// Names and versions come from other players and end up in rich text.
        internal static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder();
            foreach (char c in text)
            {
                if (c == '<' || c == '>' || c == '|' || char.IsControl(c)) continue;
                sb.Append(c);
                if (sb.Length == 80) break;
            }
            return sb.ToString().Trim();
        }

        /// Returns null if the list cannot be made small enough to share.
        internal static string Encode(List<ModEntry> mods)
        {
            string payload = Pack(mods);
            if (payload.Length > MaxPayload) payload = Pack(mods.Where(m => m.Rule != Rule.Undeclared));
            return payload.Length > MaxPayload ? null : payload;
        }

        private static string Pack(IEnumerable<ModEntry> mods)
        {
            string text = string.Join("\n", mods.Select(m => string.Join("|",
                ((char)m.Rule).ToString(), Clean(m.Guid), Clean(m.Version), Clean(m.Package), Clean(m.PackageVersion))));
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            using (var output = new MemoryStream())
            {
                using (var zip = new DeflateStream(output, CompressionLevel.Optimal, true)) zip.Write(bytes, 0, bytes.Length);
                return Prefix + Convert.ToBase64String(output.ToArray());
            }
        }

        /// Returns null for anything that is not a list written by Encode.
        internal static List<ModEntry> Decode(string payload)
        {
            if (string.IsNullOrEmpty(payload) || payload.Length > MaxPayload || !payload.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            try
            {
                string text;
                using (var input = new MemoryStream(Convert.FromBase64String(payload.Substring(Prefix.Length))))
                using (var zip = new DeflateStream(input, CompressionMode.Decompress))
                using (var output = new MemoryStream())
                {
                    var buffer = new byte[4096];
                    int read;
                    while ((read = zip.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (output.Length + read > MaxText) return null;
                        output.Write(buffer, 0, read);
                    }
                    text = Encoding.UTF8.GetString(output.ToArray());
                }
                var mods = new List<ModEntry>();
                foreach (string line in text.Split('\n'))
                {
                    string[] p = line.Split('|');
                    if (p.Length < 5 || p[0].Length != 1 || p[1].Length == 0) continue;
                    if (p[0] != "S" && p[0] != "A" && p[0] != "U") continue;
                    mods.Add(new ModEntry
                    {
                        Rule = (Rule)p[0][0], Guid = Clean(p[1]), Version = Clean(p[2]), Package = Clean(p[3]), PackageVersion = Clean(p[4])
                    });
                    if (mods.Count == MaxEntries) break;
                }
                return mods;
            }
            catch { return null; }
        }
    }
}
