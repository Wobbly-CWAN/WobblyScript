using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WobblyScript.Core
{
    internal sealed class ModeDecl
    {
        public string Id;
        public string Name;
    }

    /// <summary>
    /// A setting of the host's, from the manifest. A toggle is held as the two values "false" and "true"; a number has a range
    /// instead of values.
    /// </summary>
    internal sealed class SettingDecl
    {
        public string Id;
        public string Name;
        public bool Toggle;
        public List<string> Values;
        /// <summary>What a player sees for each of <see cref="Values"/>.</summary>
        public List<string> Labels;
        public string Default;

        public bool Number;
        /// <summary>A number's range, its step from <see cref="Min"/>, and its default.</summary>
        public int Min, Max, Step, Whole;

        /// <summary>The number's step nearest to the value, within the range.</summary>
        public int Near(int value)
        {
            int near = Min + (Math.Max(Min, Math.Min(Max, value)) - Min + Step / 2) / Step * Step;
            return near > Max ? near - Step : near;
        }

        /// <summary>The stored number, or the default when there is none.</summary>
        public int NumberOf(string stored) =>
            int.TryParse(stored, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? Near(value) : Whole;

        /// <summary>The stored value, or the default when there is none or it's no longer one of the values.</summary>
        public string Effective(string stored) => stored != null && Values.Contains(stored) ? stored : Default;

        public string Label(string stored) => Labels[Values.IndexOf(Effective(stored))];
    }

    /// <summary>wobblyscript.json.</summary>
    internal sealed class PackManifest
    {
        public const string FileName = "wobblyscript.json";
        internal static readonly Regex IdRule = new Regex("^[a-z0-9][a-z0-9_.-]{0,63}\\z");
        /// <summary>A permission's name, in "permissions", on a module and in <c>player:has_permission</c>.</summary>
        internal static readonly Regex GrantRule = new Regex("^[a-z0-9_.-]{1,64}\\z");

        private static readonly Regex LuaName = new Regex("^[a-z][a-z0-9_]{0,63}\\z");
        internal static readonly HashSet<string> LuaKeywords = new HashSet<string>(StringComparer.Ordinal)
        {
            "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not", "or",
            "repeat", "return", "then", "true", "until", "while",
        };

        public string Id;
        public string Name;
        public Version Version;
        /// <summary>The oldest runtime that runs it ("wobblyscript").</summary>
        public Version MinRuntime;
        /// <summary>A pack that states this or a later version gets the 1.2 API.</summary>
        public static readonly Version Break = new Version(1, 2);
        /// <summary>How the reason of a pack older than <see cref="Break"/> starts.</summary>
        public const string TooOld = "made for WobblyScript ";
        /// <summary>Whether the pack keeps the API of 1.0 and 1.1.</summary>
        public bool Old => MinRuntime < Break;
        /// <summary>Module name to major version.</summary>
        public readonly Dictionary<string, int> Uses = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Modules the pack can do without ("optional"), by name, like <see cref="Uses"/>. Only from "wobblyscript" 1.1 on.</summary>
        public readonly Dictionary<string, int> Optional = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>What the pack asks the host for: "permissions", before 1.2 "grants".</summary>
        public readonly List<string> Permissions = new List<string>();
        /// <summary>The game modes the pack declares ("modes").</summary>
        public readonly List<ModeDecl> Modes = new List<ModeDecl>();
        public readonly List<SettingDecl> Settings = new List<SettingDecl>();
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
            if (!System.Version.TryParse(Str(o, "wobblyscript") ?? "", out MinRuntime)) return "\"wobblyscript\" must be a version like \"1.2\"";
            if (MinRuntime > Limits.RuntimeVersion) return "needs WobblyScript " + MinRuntime + " or newer";
            if (MinRuntime < Break) return TooOld + MinRuntime + ", and scripts changed in 1.2: look for a newer version of this pack";
            Name = Str(o, "name");
            if (!Plain(Name, 64)) return "name must be 1 to 64 characters" + NoControl;
            if (!System.Version.TryParse(Str(o, "version") ?? "", out Version)) return "version must have 2 to 4 numbers";

            var problem = ReadModules(o, "uses", Uses);
            if (problem != null) return problem;
            // A manifest for an older runtime may hold anything under this key: it was ignored, and still is.
            if (MinRuntime >= new Version(1, 1))
            {
                problem = ReadModules(o, "optional", Optional);
                if (problem != null) return problem;
                foreach (var name in Optional.Keys)
                    if (Uses.ContainsKey(name)) return name + " is in uses and in optional";
            }
            if (!Old)
            {
                if (o.ContainsKey("grants")) return "\"grants\" is called \"permissions\" since 1.2";
                if (o.ContainsKey("entry")) return "\"entry\" is gone since 1.2: the script is always server/main.lua";
            }
            var key = Old ? "grants" : "permissions";
            if (o.TryGetValue(key, out var grants))
            {
                if (!(grants is List<object> g)) return key + " must be a list";
                if (g.Count > Limits.MaxGrants) return "too many " + key + " (max " + Limits.MaxGrants + ")";
                foreach (var x in g)
                {
                    if (!(x is string grant) || !GrantRule.IsMatch(grant)) return key + ": each one must match [a-z0-9_.-]{1,64}";
                    if (!Old && grant == "spawn") return "the permission \"spawn\" is called \"world.spawn\" since 1.2";
                    var named = grant == "spawn" ? CorePermissions.Spawn : grant;
                    if (!Permissions.Contains(named)) Permissions.Add(named);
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
                    if (!Plain(name, 64)) return "modes: name must be 1 to 64 characters" + NoControl;
                    if (Modes.Exists(m => m.Id == id)) return "modes: '" + id + "' is declared twice";
                    Modes.Add(new ModeDecl { Id = id, Name = name });
                }
            }
            if (o.TryGetValue("settings", out var settings))
            {
                if (!(settings is List<object> list)) return "settings must be a list";
                if (list.Count > Limits.MaxPackSettings) return "too many settings (max " + Limits.MaxPackSettings + ")";
                foreach (var x in list)
                {
                    problem = ReadSetting(x);
                    if (problem != null) return "settings: " + problem;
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

        private static string ReadModules(Dictionary<string, object> o, string key, Dictionary<string, int> into)
        {
            if (!o.TryGetValue(key, out var value)) return null;
            if (!(value is Dictionary<string, object> u)) return key + " must be an object";
            foreach (var pair in u)
            {
                if (!(pair.Value is double major) || major < 0 || major > 1000 || major != Math.Floor(major))
                    return key + ": " + pair.Key + " needs a major version number";
                into[pair.Key] = (int)major;
            }
            return null;
        }

        /// <summary>Whether the pack names this module and major, under uses or optional.</summary>
        public bool Names(string module, int major) =>
            Uses.TryGetValue(module, out int used) && used == major || Optional.TryGetValue(module, out int optional) && optional == major;

        private string ReadSetting(object x)
        {
            if (!(x is Dictionary<string, object> o)) return "each one must be an object";
            var s = new SettingDecl { Id = Str(o, "id"), Name = Str(o, "name") };
            // 1.2 reads a setting as settings.<id>.
            if (!Old && s.Id != null && (!LuaName.IsMatch(s.Id) || LuaKeywords.Contains(s.Id)))
                return "'" + s.Id + "' can only have letters, digits and _, like round_time";
            if (s.Id == null || !IdRule.IsMatch(s.Id)) return "id must match [a-z0-9][a-z0-9_.-]{0,63}";
            if (Settings.Exists(other => other.Id == s.Id)) return "'" + s.Id + "' is declared twice";
            if (!Plain(s.Name, Limits.MaxSettingName)) return s.Id + ": name must be 1 to " + Limits.MaxSettingName + " characters" + NoControl;
            var type = Str(o, "type");
            s.Number = !Old && type == "number";
            if (!s.Number && type != "toggle" && type != "choice") return s.Id + ": type must be toggle" + (Old ? " or choice" : ", choice or number");
            o.TryGetValue("default", out var fallback);
            if (s.Number)
            {
                var problem = ReadRange(o, s);
                if (problem != null) return s.Id + ": " + problem;
            }
            else if (type == "toggle")
            {
                if (!(fallback is bool on)) return s.Id + ": default must be true or false";
                s.Toggle = true;
                s.Values = new List<string> { "false", "true" };
                s.Labels = new List<string> { "Off", "On" };
                s.Default = on ? "true" : "false";
            }
            else
            {
                if (!o.TryGetValue("values", out var values) || !(values is List<object> v) || v.Count < 2 || v.Count > Limits.MaxSettingValues)
                    return s.Id + ": values must be a list of 2 to " + Limits.MaxSettingValues;
                s.Values = new List<string>();
                foreach (var item in v)
                {
                    // The config file drops spaces at the ends, so such a value would be lost at the next start.
                    if (!(item is string value) || !Plain(value, Limits.MaxSettingValue) || value.Trim() != value)
                        return s.Id + ": each value must be a string of 1 to " + Limits.MaxSettingValue + " characters" + NoControl + " or spaces at the ends";
                    if (s.Values.Contains(value)) return s.Id + ": the value '" + value + "' is there twice";
                    s.Values.Add(value);
                }
                s.Labels = s.Values;
                if (o.TryGetValue("labels", out var labels))
                {
                    if (!(labels is List<object> l) || l.Count != s.Values.Count || !l.TrueForAll(item => Plain(item as string, Limits.MaxSettingValue)))
                        return s.Id + ": labels must be a list of strings of 1 to " + Limits.MaxSettingValue + " characters" + NoControl + ", one for each value";
                    s.Labels = l.ConvertAll(item => (string)item);
                }
                s.Default = fallback as string;
                if (s.Default == null || !s.Values.Contains(s.Default)) return s.Id + ": default must be one of the values";
            }
            Settings.Add(s);
            return null;
        }

        private static string ReadRange(Dictionary<string, object> o, SettingDecl s)
        {
            s.Step = 1;
            if (!Whole(o, "min", out s.Min) || !Whole(o, "max", out s.Max) || !Whole(o, "default", out s.Whole)
                || o.ContainsKey("step") && !Whole(o, "step", out s.Step))
                return "min, max, step and default must be whole numbers from -" + Limits.MaxSettingNumber + " to " + Limits.MaxSettingNumber;
            if (s.Max <= s.Min) return "max must be more than min";
            if (s.Step < 1 || s.Step > s.Max - s.Min) return "step must be from 1 to max - min";
            if (s.Whole < s.Min || s.Whole > s.Max || (s.Whole - s.Min) % s.Step != 0)
                return "default must be min plus a number of steps, and at most max";
            return null;
        }

        private static bool Whole(Dictionary<string, object> o, string key, out int number)
        {
            bool whole = o.TryGetValue(key, out var v) && v is double d && d == Math.Floor(d) && Math.Abs(d) <= Limits.MaxSettingNumber;
            number = whole ? (int)(double)v : 0;
            return whole;
        }

        private const string NoControl = ", without line breaks or other control characters";

        /// <summary>
        /// Text a player sees. No control characters: a setting's name goes into a comment in the config file, where a
        /// carriage return would start a new line, and with it the pack could approve its own permissions.
        /// </summary>
        private static bool Plain(string s, int max)
        {
            if (s == null || s.Length < 1 || s.Length > max) return false;
            foreach (char c in s)
                if (char.IsControl(c)) return false;
            return true;
        }

        private static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
    }
}
