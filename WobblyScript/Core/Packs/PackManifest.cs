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
        public string ShortName;
        public int? From, To;
        public bool WithoutMap;
        /// <summary>Toolkit features that stay on during the mode.</summary>
        public List<string> LeaveOn = new List<string>();
        /// <summary>null: the manifest has none.</summary>
        public List<NeedDecl> Needs;
        /// <summary>The maps the pack brings along; null: the manifest has none.</summary>
        public List<MapDecl> Maps;

        /// <summary>What <see cref="LeaveOn"/> says, for the host; null when it's empty.</summary>
        public string LeavesOn()
        {
            if (LeaveOn.Count == 0) return null;
            var names = LeaveOn.ConvertAll(n => n == "vehicle-handling" ? "Vehicle Handling"
                : n == "building" ? "Build Mode and the Map Editor" : n);
            var last = names[names.Count - 1];
            names.RemoveAt(names.Count - 1);
            return Name + " leaves " + (names.Count == 0 ? last : string.Join(", ", names) + " and " + last) + " on.";
        }
    }

    /// <summary>What a mode's map has to have. One of <see cref="Tag"/> and <see cref="Name"/> is set.</summary>
    internal sealed class NeedDecl
    {
        public string Tag, Name, Part, Kind, About, Inside;
        public int Least = 1;
        public int? Most;
        public bool Numbered;
        public List<ValueDecl> Values;
    }

    internal sealed class ValueDecl
    {
        public string Name, Type, About;
        /// <summary>A string, a double or a bool, as <see cref="Type"/> says; null without one.</summary>
        public object Default;
    }

    /// <summary>A map that a pack brings along for a mode.</summary>
    internal sealed class MapDecl
    {
        public string Id, Name, ShortName, World;
        public int? From, To;
        /// <summary>Starts of the game versions it was checked on; null: any.</summary>
        public List<string> Game;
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
        private static readonly Regex FeatureRule = new Regex("^[A-Za-z0-9_.:-]{1," + Limits.MaxFeatureName + "}\\z");
        private static readonly Regex KindRule = new Regex("^[a-z0-9_]{1," + Limits.MaxNeedText + "}\\z");
        private static readonly Regex MapIdRule = new Regex("^[a-z0-9_]{1," + Limits.MaxMapIdText + "}\\z");
        private const int MaxMapNameText = 32, MaxMapFitText = 64;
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
        /// <summary>A pack that states an older version is refused: scripts changed here.</summary>
        public static readonly Version Break = new Version(1, 2);
        /// <summary>How the reason of a pack older than <see cref="Break"/> starts.</summary>
        public const string TooOld = "made for WobblyScript ";
        /// <summary>From this version on, on_start can refuse also after a wait.</summary>
        public static readonly Version LateRefusal = new Version(1, 3);
        /// <summary>Module name to major version.</summary>
        public readonly Dictionary<string, int> Uses = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Modules the pack can do without ("optional"), by name, like <see cref="Uses"/>.</summary>
        public readonly Dictionary<string, int> Optional = new Dictionary<string, int>(StringComparer.Ordinal);
        /// <summary>What the pack asks the host for ("permissions").</summary>
        public readonly List<string> Permissions = new List<string>();
        /// <summary>The game modes the pack declares ("modes").</summary>
        public readonly List<ModeDecl> Modes = new List<ModeDecl>();
        public readonly List<SettingDecl> Settings = new List<SettingDecl>();
        public const string EntryServer = "server/main.lua";
        public const string EntryClient = "client/main.lua";

        /// <summary>Parses and checks a manifest; <c>folder</c> is the pack folder's name, which the id must equal.</summary>
        public static PackManifest Parse(string json, string folder, out string error)
        {
            var m = new PackManifest();
            try { error = m.Read(json, folder); }
            catch (System.IO.InvalidDataException e) { error = e.Message; }
            catch (Exception e) { error = "the manifest can't be read: " + e.GetType().Name; }
            return error == null ? m : null;
        }

        // Version counts a missing part as less than 0, so "1.2.0.0" would be newer than 1.2.0.
        internal static Version Full(Version v) => new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));

        private string Read(string json, string folder)
        {
            if (!(MiniJson.Parse(json.TrimStart('\uFEFF')) is Dictionary<string, object> o)) return "the manifest isn't a JSON object";

            Id = Str(o, "id");
            if (Id == null || !IdRule.IsMatch(Id)) return "id must match [a-z0-9][a-z0-9_.-]{0,63}";
            if (Id != folder) return "id '" + Id + "' isn't the folder's name '" + folder + "'";
            if (!System.Version.TryParse(Str(o, "wobblyscript") ?? "", out MinRuntime)) return "\"wobblyscript\" must be a version like \"1.2\"";
            if (Full(MinRuntime) > Full(Limits.RuntimeVersion)) return "needs WobblyScript " + MinRuntime + " or newer";
            if (MinRuntime < Break) return TooOld + MinRuntime + ", and scripts changed in 1.2: look for a newer version of this pack";
            Name = Str(o, "name");
            if (!Plain(Name, 64)) return "name must be 1 to 64 characters" + NoControl;
            if (!System.Version.TryParse(Str(o, "version") ?? "", out Version)) return "version must have 2 to 4 numbers";

            var problem = ReadModules(o, "uses", Uses);
            if (problem != null) return problem;
            problem = ReadModules(o, "optional", Optional);
            if (problem != null) return problem;
            foreach (var name in Optional.Keys)
                if (Uses.ContainsKey(name)) return name + " is in uses and in optional";
            if (o.ContainsKey("grants")) return "\"grants\" is called \"permissions\" since 1.2";
            if (o.ContainsKey("entry")) return "\"entry\" is gone since 1.2: the script is always server/main.lua";
            if (o.TryGetValue("permissions", out var permissions))
            {
                if (!(permissions is List<object> asked)) return "permissions must be a list";
                if (asked.Count > Limits.MaxGrants) return "too many permissions (max " + Limits.MaxGrants + ")";
                foreach (var x in asked)
                {
                    if (!(x is string name) || !GrantRule.IsMatch(name)) return "permissions: each one must match [a-z0-9_.-]{1,64}";
                    if (name == "spawn") return "the permission \"spawn\" is called \"world.spawn\" since 1.2";
                    if (!Permissions.Contains(name)) Permissions.Add(name);
                }
            }
            if (o.TryGetValue("modes", out var modes))
            {
                if (!(modes is List<object> list)) return "modes must be a list";
                if (list.Count > Limits.MaxModes) return "too many modes (max " + Limits.MaxModes + ")";
                foreach (var x in list)
                {
                    problem = ReadMode(x);
                    if (problem != null) return problem;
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

        private string ReadMode(object x)
        {
            if (!(x is Dictionary<string, object> o)) return "modes: each one needs an id and a name";
            var id = Str(o, "id");
            if (id == null || !IdRule.IsMatch(id)) return "modes: id must match [a-z0-9][a-z0-9_.-]{0,63}";
            var name = Str(o, "name");
            if (!Plain(name, 64)) return "modes: name must be 1 to 64 characters" + NoControl;
            if (Modes.Exists(other => other.Id == id)) return "modes: '" + id + "' is declared twice";
            var mode = new ModeDecl { Id = id, Name = name };
            var problem = ReadModeFields(o, mode);
            if (problem != null) return "modes: " + id + ": " + problem;
            Modes.Add(mode);
            return null;
        }

        // All optional.
        private static string ReadModeFields(Dictionary<string, object> o, ModeDecl mode)
        {
            var problem = ReadText(o, "short_name", Limits.MaxShortName, out mode.ShortName)
                ?? ReadPlayers(o, out mode.From, out mode.To);
            if (problem != null) return problem;
            if (o.TryGetValue("without_map", out var without))
            {
                if (!(without is bool on)) return "without_map must be true or false";
                mode.WithoutMap = on;
            }
            if (o.TryGetValue("leave_on", out var leave))
            {
                if (!(leave is List<object> names) || names.Count > Limits.MaxLeaveOn
                    || !names.TrueForAll(n => n is string s && FeatureRule.IsMatch(s)))
                    return "leave_on must be a list of at most " + Limits.MaxLeaveOn + " names of 1 to " + Limits.MaxFeatureName +
                        " characters (letters, digits and _ . : -)";
                if (names.Contains("cheats")) return "leave_on can't have cheats";
                mode.LeaveOn = names.ConvertAll(n => (string)n);
            }
            if (o.TryGetValue("needs", out var needs))
            {
                if (!(needs is List<object> list) || list.Count > Limits.MaxNeeds) return "needs must be a list of at most " + Limits.MaxNeeds;
                mode.Needs = new List<NeedDecl>();
                for (int i = 0; i < list.Count; i++)
                {
                    problem = ReadNeed(list[i], out var need);
                    if (problem != null) return "needs " + (i + 1) + ": " + problem;
                    mode.Needs.Add(need);
                }
            }
            if (o.TryGetValue("maps", out var maps))
            {
                if (!(maps is List<object> list) || list.Count > Limits.MaxModeMaps) return "maps must be a list of at most " + Limits.MaxModeMaps;
                mode.Maps = new List<MapDecl>();
                for (int i = 0; i < list.Count; i++)
                {
                    problem = ReadMap(list[i], out var map);
                    if (problem == null && mode.Maps.Exists(other => other.Id == map.Id)) problem = "'" + map.Id + "' is declared twice";
                    if (problem != null) return "maps " + (i + 1) + ": " + problem;
                    mode.Maps.Add(map);
                }
            }
            return null;
        }

        private static string ReadNeed(object x, out NeedDecl need)
        {
            need = new NeedDecl();
            if (!(x is Dictionary<string, object> o) || o.ContainsKey("tag") == o.ContainsKey("name"))
                return "give a tag or a name, and not both";
            var which = o.ContainsKey("tag") ? "tag" : "name";
            var problem = ReadText(o, which, Limits.MaxNeedText, out var text);
            if (which == "tag") need.Tag = text;
            else need.Name = text;
            problem = problem ?? ReadText(o, "part", Limits.MaxNeedPart, out need.Part);
            if (problem != null) return problem;
            if (o.ContainsKey("least"))
            {
                if (!Whole(o, "least", out need.Least) || need.Least < 0 || need.Least > Limits.MaxNeedLeast)
                    return "least must be a whole number from 0 to " + Limits.MaxNeedLeast;
            }
            if (o.ContainsKey("most"))
            {
                if (!Whole(o, "most", out int most) || most < 1 || most > Limits.MaxNeedLeast)
                    return "most must be a whole number from 1 to " + Limits.MaxNeedLeast;
                if (most < need.Least) return "most is less than least";
                need.Most = most;
            }
            if (o.TryGetValue("numbered", out var numbered))
            {
                if (!(numbered is bool yes)) return "numbered must be true or false";
                need.Numbered = yes;
            }
            problem = ReadText(o, "inside", Limits.MaxNeedText, out need.Inside);
            if (problem != null) return problem;
            if (o.TryGetValue("kind", out var kind))
            {
                need.Kind = kind as string;
                if (need.Kind == null || !KindRule.IsMatch(need.Kind))
                    return "kind can only have a-z, 0-9 and _, 1 to " + Limits.MaxNeedText + " characters";
            }
            problem = ReadText(o, "about", Limits.MaxAbout, out need.About);
            if (problem != null) return problem;
            if (!o.TryGetValue("values", out var values)) return null;
            if (!(values is List<object> list) || list.Count > Limits.MaxNeedValues) return "values must be a list of at most " + Limits.MaxNeedValues;
            need.Values = new List<ValueDecl>();
            for (int i = 0; i < list.Count; i++)
            {
                problem = ReadValue(list[i], out var value);
                if (problem == null && need.Values.Exists(other => other.Name == value.Name)) problem = "'" + value.Name + "' is declared twice";
                if (problem != null) return "values " + (i + 1) + ": " + problem;
                need.Values.Add(value);
            }
            return null;
        }

        private static string ReadValue(object x, out ValueDecl value)
        {
            value = new ValueDecl();
            var o = x as Dictionary<string, object>;
            value.Name = o == null ? null : Str(o, "name");
            if (value.Name == null || !LuaName.IsMatch(value.Name) || LuaKeywords.Contains(value.Name))
                return "name can only have letters, digits and _, like laps";
            value.Type = Str(o, "type");
            if (value.Type != "text" && value.Type != "number" && value.Type != "toggle") return "type must be text, number or toggle";
            if (o.TryGetValue("default", out var fallback))
            {
                if (value.Type == "number" && !(fallback is double)) return "default must be a number";
                if (value.Type == "toggle" && !(fallback is bool)) return "default must be true or false";
                if (value.Type == "text" && !(fallback is string s && (s.Length == 0 || Plain(s, Limits.MaxNeedText))))
                    return "default must be a text of at most " + Limits.MaxNeedText + " characters";
                value.Default = fallback;
            }
            return ReadText(o, "about", Limits.MaxAbout, out value.About);
        }

        private static string ReadMap(object x, out MapDecl map)
        {
            map = new MapDecl();
            var o = x as Dictionary<string, object>;
            map.Id = o == null ? null : Str(o, "id");
            if (map.Id == null || !MapIdRule.IsMatch(map.Id))
                return "id can only have a-z, 0-9 and _, 1 to " + Limits.MaxMapIdText + " characters";
            map.Name = Str(o, "name");
            if (!Plain(map.Name, MaxMapNameText)) return "name must be 1 to " + MaxMapNameText + " characters" + NoControl;
            var problem = ReadText(o, "short_name", Limits.MaxShortName, out map.ShortName)
                ?? ReadPlayers(o, out map.From, out map.To)
                ?? ReadText(o, "world", MaxMapFitText, out map.World);
            if (problem != null) return problem;
            if (o.TryGetValue("game", out var game))
            {
                if (!(game is List<object> list) || !list.TrueForAll(v => Plain(v as string, MaxMapFitText)))
                    return "game must be a list of texts of 1 to " + MaxMapFitText + " characters" + NoControl;
                map.Game = list.ConvertAll(v => (string)v);
            }
            return null;
        }

        // An optional text: null when the key isn't there.
        private static string ReadText(Dictionary<string, object> o, string key, int max, out string text)
        {
            text = null;
            if (!o.TryGetValue(key, out var v)) return null;
            text = v as string;
            return Plain(text, max) ? null : key + " must be 1 to " + max + " characters" + NoControl;
        }

        private static string ReadPlayers(Dictionary<string, object> o, out int? from, out int? to)
        {
            from = to = null;
            if (!o.TryGetValue("players", out var v)) return null;
            var wrong = "players must have from, to or both, whole numbers from 1 to " + Limits.MaxModePlayers;
            if (!(v is Dictionary<string, object> players) || !players.ContainsKey("from") && !players.ContainsKey("to")) return wrong;
            if (players.ContainsKey("from"))
            {
                if (!Whole(players, "from", out int low) || low < 1 || low > Limits.MaxModePlayers) return wrong;
                from = low;
            }
            if (players.ContainsKey("to"))
            {
                if (!Whole(players, "to", out int high) || high < 1 || high > Limits.MaxModePlayers) return wrong;
                to = high;
            }
            return from > to ? "players: from is more than to" : null;
        }

        private string ReadSetting(object x)
        {
            if (!(x is Dictionary<string, object> o)) return "each one must be an object";
            var s = new SettingDecl { Id = Str(o, "id"), Name = Str(o, "name") };
            // A script reads a setting as settings.<id>.
            if (s.Id != null && (!LuaName.IsMatch(s.Id) || LuaKeywords.Contains(s.Id)))
                return "'" + s.Id + "' can only have letters, digits and _, like round_time";
            if (s.Id == null || !IdRule.IsMatch(s.Id)) return "id must match [a-z0-9][a-z0-9_.-]{0,63}";
            if (Settings.Exists(other => other.Id == s.Id)) return "'" + s.Id + "' is declared twice";
            if (!Plain(s.Name, Limits.MaxSettingName)) return s.Id + ": name must be 1 to " + Limits.MaxSettingName + " characters" + NoControl;
            var type = Str(o, "type");
            s.Number = type == "number";
            if (!s.Number && type != "toggle" && type != "choice") return s.Id + ": type must be toggle, choice or number";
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

        internal const string NoControl = ", without line breaks or other control characters";

        /// <summary>
        /// Text a player sees. No control characters: a setting's name goes into a comment in the config file, where a
        /// carriage return would start a new line, and with it the pack could approve its own permissions.
        /// </summary>
        internal static bool Plain(string s, int max)
        {
            if (s == null || s.Length < 1 || s.Length > max) return false;
            foreach (char c in s)
                if (char.IsControl(c)) return false;
            return true;
        }

        private static string Str(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string : null;
    }
}
