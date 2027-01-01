using System;
using System.Collections.Generic;

namespace WobblyScript.Core
{
    /// <summary>
    /// Looks through a 1.2 pack for calls of 1.1, so that it hears the new names as it loads and not as each line first
    /// runs. It reads words and signs only, and stops a pack for a name only if the pack can't have made it itself.
    /// </summary>
    internal static class OldNameScan
    {
        internal sealed class Find
        {
            public string At, Text;
            public bool Stops;

            public override string ToString() => At + ": " + Text;
        }

        // What 1.1 had and 1.2 has only as a word about what to use.
        private static readonly string[] Libraries = { "log", "timer", "events", "notify", "addons" };

        // Libraries that stayed, and their members that went or can't be called any more.
        private static readonly Dictionary<string, string[]> Members = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "time", new[] { "real", "game" } },
            { "settings", new[] { "get" } },
            { "world", new[] { "spawnables", "hour", "weather" } },
        };

        // Methods that went. The object before the ':' may be the script's own, so these only warn.
        private static readonly Dictionary<string, string> Methods = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "valid", "valid() is gone since 1.2, use .is_valid" },
            { "position", "position is a field since 1.2, no brackets" },
            { "outfit", OldNames.Text("player", "outfit") },
            { "has_perm", OldNames.Text("player", "has_perm") },
            { "move", OldNames.Text("object", "move") },
            { "yaw", OldNames.Text("object", "yaw") },
            { "fix", OldNames.Text("object", "fix") },
            { "loosen", OldNames.Text("object", "loosen") },
        };

        private sealed class Source
        {
            public string Path, Code;
            public readonly List<LuaToken> Tokens = new List<LuaToken>();

            public bool Is(int i, string text) => i >= 0 && i < Tokens.Count && Tokens[i].Is(Code, text);

            public string Word(int i) =>
                i < Tokens.Count && Tokens[i].Kind == LuaTokenKind.Word ? Code.Substring(Tokens[i].Start, Tokens[i].Length) : null;

            // What a string in quotes holds, as written; null for anything else.
            public string Quoted(int i) =>
                i < Tokens.Count && Tokens[i].Kind == LuaTokenKind.Text && Tokens[i].Length >= 2 && Code[Tokens[i].Start] != '['
                    ? Code.Substring(Tokens[i].Start + 1, Tokens[i].Length - 2) : null;
        }

        /// <returns>Every old name, in the order of the files and their lines.</returns>
        public static List<Find> Run(IEnumerable<PackFile> files)
        {
            var sources = new List<Source>();
            foreach (var file in files)
            {
                var source = new Source { Path = file.Path, Code = file.Source };
                var tokens = new LuaTokens(file.Source);
                while (tokens.Next(out var token)) source.Tokens.Add(token);
                sources.Add(source);
            }

            var own = OwnNames(sources);
            var finds = new List<Find>();
            foreach (var source in sources)
                for (int i = 0; i < source.Tokens.Count; i++)
                {
                    var word = source.Word(i);
                    if (word == null) continue;
                    var text = Method(source, i, word);
                    bool stops = false;
                    if (text == null)
                    {
                        text = Global(source, i, word);
                        stops = text != null && !own.Contains(word);
                    }
                    if (text != null)
                        finds.Add(new Find { At = source.Path + ":" + source.Tokens[i].Line, Text = text, Stops = stops });
                }
            return finds;
        }

        // The old names the pack uses as its own, in any file: one that stands without '.', ':' or '(' behind it or after
        // "function", and one it sets in _G by name.
        private static HashSet<string> OwnNames(List<Source> sources)
        {
            var own = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in sources)
                for (int i = 0; i < source.Tokens.Count; i++)
                {
                    var named = source.Quoted(i);
                    if (named != null && SetByName(source, i)) own.Add(named);
                    var word = source.Word(i);
                    if (word == null) continue;
                    bool defined = source.Is(i - 1, "function") ||
                        source.Is(i - 1, ".") && source.Is(i - 2, "_G") && source.Is(i - 3, "function");
                    if (defined || !source.Is(i + 1, ".") && !source.Is(i + 1, ":") && !source.Is(i + 1, "("))
                        own.Add(word);
                }
            return own;
        }

        // The string at i, as the name in _G["x"] = ... or rawset(_G, "x", ...).
        private static bool SetByName(Source s, int i) =>
            s.Is(i - 1, "[") && s.Is(i - 2, "_G") && s.Is(i + 1, "]") && s.Is(i + 2, "=") && !s.Is(i + 3, "=") ||
            s.Is(i - 1, ",") && s.Is(i - 2, "_G") && s.Is(i - 3, "(") && s.Is(i - 4, "rawset");

        // x:valid( and the like, and x.is_local: what to say, or null.
        private static string Method(Source s, int i, string word)
        {
            if (s.Is(i - 1, ".") && word == "is_local") return OldNames.Text("player", word);
            return s.Is(i - 1, ":") && s.Is(i + 1, "(") && Methods.TryGetValue(word, out var text) ? text : null;
        }

        // A global of 1.1 as it was used: what to say, or null.
        private static string Global(Source s, int i, string word)
        {
            // Behind '.' or ':' it's a member of something else, behind "function" the script's own.
            if (s.Is(i - 1, ".") || s.Is(i - 1, ":") || s.Is(i - 1, "function")) return null;
            if (word == "wait") return s.Is(i + 1, "(") ? OldNames.Text("", word) : null;
            if (!s.Is(i + 1, ".")) return null;
            var member = s.Word(i + 2);
            if (member == null) return null;
            if (Array.IndexOf(Libraries, word) >= 0)
            {
                // events.on says which event took the place of the one named.
                if (word == "events" && member == "on" && s.Is(i + 3, "("))
                {
                    var named = OldNames.Text("events.on", s.Quoted(i + 4));
                    if (named != null) return named;
                }
                return OldNames.Text(word, member) ?? word + "." + member + " is gone since 1.2";
            }
            return Members.TryGetValue(word, out var gone) && Array.IndexOf(gone, member) >= 0 && s.Is(i + 3, "(")
                ? OldNames.Text(word, member) : null;
        }
    }
}
