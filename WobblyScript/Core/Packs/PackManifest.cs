using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WobblyScript.Core
{
    internal sealed class ModeDecl
    {
        public string Id;
        public string Name;
    }

    /// <summary>wobblyscript.json.</summary>
    internal sealed class PackManifest
    {
        public const string FileName = "wobblyscript.json";
        internal static readonly Regex IdRule = new Regex("^[a-z0-9][a-z0-9_.-]{0,63}\\z");
        /// <summary>A permission's name, in "grants", on a module and in <c>player:has_perm</c>.</summary>
        internal static readonly Regex GrantRule = new Regex("^[a-z0-9_.-]{1,64}\\z");

        public string Id;
        public string Name;
        public Version Version;
        /// <summary>The oldest runtime that runs it ("wobblyscript").</summary>
        public Version MinRuntime;
        /// <summary>Module name to major version.</summary>
        public readonly Dictionary<string, int> Uses = new Dictionary<string, int>(StringComparer.Ordinal);
        public readonly List<string> Grants = new List<string>();
        /// <summary>The game modes the pack declares ("modes").</summary>
        public readonly List<ModeDecl> Modes = new List<ModeDecl>();
        public string EntryServer = "server/main.lua";
        public string EntryClient = "client/main.lua";

        /// <summary>Parses and checks a manifest; <c>folder</c> is the pack folder's name, which the id must equal.</summary>
        public static PackManifest Parse(string json, string folder, out string error)
        {
            var m = new PackManifest();
            try { error = m.Read(json, folder); }
            catch (System.IO.InvalidDataException e) { error = e.Message; }
            catch (Exception e) { error = "the manifest can't be read: " + e.GetType().Name; }
            return error == null ? m : null;
        }

        private string Read(string json, string folder)
        {
            if (!(MiniJson.Parse(json.TrimStart('\uFEFF')) is Dictionary<string, object> o)) return "the manifest isn't a JSON object";

            Id = Str(o, "id");
            if (Id == null || !IdRule.IsMatch(Id)) return "id must match [a-z0-9][a-z0-9_.-]{0,63}";
            if (Id != folder) return "id '" + Id + "' isn't the folder's name '" + folder + "'";
            Name = Str(o, "name");
            if (Name == null || Name.Length < 1 || Name.Length > 64) return "name must be 1 to 64 characters";
            if (!System.Version.TryParse(Str(o, "version") ?? "", out Version)) return "version must have 2 to 4 numbers";
            if (!System.Version.TryParse(Str(o, "wobblyscript") ?? "", out MinRuntime)) return "wobblyscript must be a version";
            if (MinRuntime > Limits.RuntimeVersion) return "needs WobblyScript " + MinRuntime + " or newer";

            if (o.TryGetValue("uses", out var uses))
            {
                if (!(uses is Dictionary<string, object> u)) return "uses must be an object";
                foreach (var pair in u)
                {
                    if (!(pair.Value is double major) || major < 0 || major > 1000 || major != Math.Floor(major))
                        return "uses: " + pair.Key + " needs a major version number";
                    Uses[pair.Key] = (int)major;
                }
            }
            if (o.TryGetValue("grants", out var grants))
            {
                if (!(grants is List<object> g)) return "grants must be a list";
                if (g.Count > Limits.MaxGrants) return "too many grants (max " + Limits.MaxGrants + ")";
                foreach (var x in g)
                {
                    if (!(x is string grant) || !GrantRule.IsMatch(grant)) return "grants: each one must match [a-z0-9_.-]{1,64}";
                    if (!Grants.Contains(grant)) Grants.Add(grant);
                }
            }
            if (o.TryGetValue("modes", out var modes))
            {
                if (!(modes is List<object> list)) return "modes must be a list";
                if (list.Count > Limits.MaxModes) return "too many modes (max " + Limits.MaxModes + ")";
                foreach (var x in list)
                {
                    if (!(x is Dictionary<string, object> mode)) return "modes: each one needs an id and a name";
                    var id = Str(mode, "id");
                    if (id == null || !IdRule.IsMatch(id)) return "modes: id must match [a-z0-9][a-z0-9_.-]{0,63}";
                    var name = Str(mode, "name");
                    if (name == null || name.Length < 1 || name.Length > 64) return "modes: name must be 1 to 64 characters";
                    if (Modes.Exists(m => m.Id == id)) return "modes: '" + id + "' is declared twice";
                    Modes.Add(new ModeDecl { Id = id, Name = name });
                }
            }
            if (o.TryGetValue("entry", out var entry))
            {
                if (!(entry is Dictionary<string, object> e)) return "entry must be an object";
                if (e.ContainsKey("server") && (EntryServer = Str(e, "server")) == null) return "entry.server must be a path";
                if (e.ContainsKey("client") && (EntryClient = Str(e, "client")) == null) return "entry.client must be a path";
            }
            return null;
        }

        private static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
    }
}
