// From WobblyScript 1.2.0 (WobblyScript.GateTests/ScriptCallsDoc.cs). A mod that offers modules to packs copies this file
// into its own offline test project: copy, don't edit. It reads docs/script-calls.md, compares it with the last release
// and checks it against a module's registered names. It needs nothing but System.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ScriptCalls
{
    internal enum CallKind { Call, Event, Field, Class }

    internal sealed class CallsParam
    {
        public string Name;
        public bool Optional;
        public string Type;
    }

    internal sealed class CallsEntry
    {
        /// <summary>The name as a script writes it; "event &lt;name&gt;" for an event, the bare key for a class.</summary>
        public string Key;
        public CallKind Kind;
        public List<CallsParam> Args = new List<CallsParam>();
        /// <summary>Each a type, with "?" at the end when it may be nil. A field has exactly one.</summary>
        public List<string> Returns = new List<string>();
        public string Since;
        /// <summary>null for a class.</summary>
        public string WorksFor;
        /// <summary>Who setting a field works for, null when it is read-only.</summary>
        public string Set;
        /// <summary>The permissions it asks for, in alphabetical order.</summary>
        public List<string> Needs = new List<string>();
        public bool Cheats;
        /// <summary>The class, or in core the value's type (task, position, color), that a member stands on.</summary>
        public string Class;
        public int Line;
        public string Description;
        /// <summary>The description and everything after it.</summary>
        public string Text = "";
    }

    internal sealed class CallsSection
    {
        public string Module;
        public int Major;
        public List<CallsEntry> Entries = new List<CallsEntry>();
    }

    internal sealed class CallsDoc
    {
        public const string CoreModule = "core";
        public const int MaxDescription = 120;
        public static readonly string[] Marks = { "host", "modkit-only", "everyone-less", "everyone" };      // lowest first

        public static readonly string[] TypeWords =
            { "nil", "boolean", "number", "string", "table", "any", "function", "position", "color", "task", "part", "names" };
        /// <summary>Classes a file may name without declaring them: core's. Refreshed when a mod copies this file.</summary>
        private static readonly string[] OutsideClasses = { "player", "area", "object", "player_data", "event", "connection" };

        public string ModName;
        public Version Version;
        /// <summary>2 for a file with the line "Format: 2", 1 for one without.</summary>
        public int Format = 1;
        public List<CallsSection> Sections = new List<CallsSection>();

        private const string Name = @"[a-z_][a-z0-9_]*([.:][a-z_][a-z0-9_]*)*";
        private static readonly Regex Key = new Regex("^" + Name + "$");
        private static readonly Regex Section = new Regex(@"^## ([a-z0-9_]+(\.[a-z0-9_]+)*) ([0-9]{1,6})\s*$");
        private static readonly Regex Title = new Regex(@"^# Script calls: (.*\S) (\S+)\s*$");
        private static readonly Regex Fence = new Regex(@"^ {0,3}(`{3,}|~{3,})");
        private static readonly Regex ClassKey = new Regex(@"^class ([a-z_][a-z0-9_]*(\.[a-z_][a-z0-9_]*)*)$");
        private static readonly Regex LikeFormat = new Regex(@"^\s*format\b", RegexOptions.IgnoreCase);
        private static readonly Regex FormatLine = new Regex(@"^Format: ([0-9]{1,6})\s*$");
        private static readonly Regex Permission = new Regex(@"^[a-z0-9_]+(\.[a-z0-9_]+)*$");
        private static readonly Regex Param = new Regex(@"^(\.\.\.|[a-z_][a-z0-9_]*)(\?)?: (.+)$");

        /// <summary>Reads the file. Every rule broken adds "line N: rule: detail" to problems.</summary>
        /// <param name="current">The file of the release being made, which must be in format 2. Only the last release's
        /// may be without the "Format: 2" line.</param>
        public static CallsDoc Parse(string text, List<string> problems, bool current = false)
        {
            var doc = new CallsDoc { Format = current ? 2 : 1 };
            bool stated = false;        // a line that starts with the word Format
            var lines = text.TrimStart('\uFEFF').Replace("\r", "").Split('\n');
            void Problem(int index, string rule, string detail) => problems.Add("line " + (index + 1) + ": " + rule + ": " + detail);

            var title = Title.Match(lines[0]);
            if (title.Success && ThreePart(title.Groups[2].Value))
            {
                doc.ModName = title.Groups[1].Value;
                doc.Version = System.Version.Parse(title.Groups[2].Value);
            }
            else Problem(0, "title", "not \"# Script calls: <mod name> <major.minor.patch>\"");

            CallsSection section = null;
            CallsEntry entry = null;
            var body = new List<string>();
            string fence = null;
            bool skipping = false;      // under a section heading that was refused

            void Close()
            {
                if (entry != null) entry.Text = string.Join("\n", body);
                entry = null;
                body.Clear();
            }

            for (int i = 1; i < lines.Length; i++)
            {
                var line = lines[i];
                if (fence != null)
                {
                    var t = line.Trim();
                    if (t.Length >= fence.Length && t.All(c => c == fence[0])) fence = null;
                    body.Add(line);
                    continue;
                }
                var opening = Fence.Match(line);
                if (opening.Success)
                {
                    fence = opening.Groups[1].Value;
                    body.Add(line);
                }
                else if (doc.Sections.Count == 0 && !skipping && LikeFormat.IsMatch(line))
                {
                    var m = FormatLine.Match(line);
                    if (i != 2 || !m.Success || int.Parse(m.Groups[1].Value) != 2)
                        Problem(i, "format", "not \"Format: 2\" on line 3; a file of the older format has no such line");
                    stated = true;
                    doc.Format = 2;
                }
                else if (line.StartsWith("# ", StringComparison.Ordinal)) Problem(i, "second-title", "only line 1 starts with \"# \"");
                else if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    Close();
                    var m = Section.Match(line);
                    skipping = !m.Success;
                    section = null;
                    if (skipping)
                    {
                        Problem(i, "section-heading", "not \"## <module> <major>\"");
                        continue;
                    }
                    section = new CallsSection { Module = m.Groups[1].Value, Major = int.Parse(m.Groups[3].Value) };
                    if (doc.Sections.Any(s => s.Module == section.Module && s.Major == section.Major))
                        Problem(i, "duplicate", "section " + section.Module + " " + section.Major + " is there twice");
                    doc.Sections.Add(section);
                }
                else if (line.StartsWith("### ", StringComparison.Ordinal))
                {
                    Close();
                    if (skipping) continue;
                    if (section == null)
                    {
                        Problem(i, "section-heading", "an entry before any section");
                        continue;
                    }
                    var shown = line.Substring(4).Trim();
                    bool isClass = doc.Format == 2 && shown.StartsWith("class ", StringComparison.Ordinal);
                    entry = isClass ? ClassHeading(shown, i, Problem) : Heading(shown, i, Problem);
                    if (entry != null)
                    {
                        entry.Line = i;
                        var bare = entry.Kind == CallKind.Event ? entry.Key.Substring("event ".Length) : entry.Key;
                        if (section.Module != CoreModule && !bare.StartsWith(section.Module + ".", StringComparison.Ordinal))
                            Problem(i, "prefix", entry.Key + " doesn't start with " + section.Module + ".");
                        if (section.Entries.Any(e => e.Key == entry.Key && (e.Kind == CallKind.Class) == isClass))
                            Problem(i, "duplicate", entry.Key + " is there twice");
                        else section.Entries.Add(entry);
                    }
                    var kept = entry ?? new CallsEntry { Kind = isClass ? CallKind.Class : CallKind.Call };
                    i = Head(lines, i, kept, doc.Format, Problem);
                    if (kept.Description != null) body.Add(kept.Description);
                }
                else body.Add(line);
            }
            Close();
            if (current && !stated) Problem(2, "format", "the line \"Format: 2\" is missing");
            if (doc.Format == 2)
            {
                Members(doc, Problem);
                Types(doc, Problem);
            }
            return doc;
        }

        private static CallsEntry ClassHeading(string heading, int line, Action<int, string, string> problem)
        {
            var m = ClassKey.Match(heading);
            if (m.Success) return new CallsEntry { Kind = CallKind.Class, Key = m.Groups[1].Value };
            problem(line, "heading", "not \"class <key>\", with nothing after the key");
            return null;
        }

        // The rules on classes and what stands on them. Core's libraries aren't listed in its file.
        private static void Members(CallsDoc doc, Action<int, string, string> problem)
        {
            foreach (var section in doc.Sections)
            {
                bool core = section.Module == CoreModule;
                var classes = section.Entries.Where(e => e.Kind == CallKind.Class).ToDictionary(e => e.Key);
                var taken = new HashSet<string>(StringComparer.Ordinal);
                foreach (var e in section.Entries)
                {
                    var bare = e.Kind == CallKind.Event ? e.Key.Substring("event ".Length) : e.Key;
                    int at = bare.LastIndexOfAny(new[] { '.', ':' });
                    string belongs = at < 0 ? "" : bare.Substring(0, at), name = bare.Substring(at + 1);
                    bool method = at >= 0 && bare[at] == ':';
                    bool onClass = classes.ContainsKey(belongs), onValue = core && method && TypeWords.Contains(belongs);
                    string rule = "member", wrong = null;
                    if (e.Kind == CallKind.Class)
                    {
                        rule = "class";
                        if (belongs != (core ? "" : section.Module))
                            wrong = e.Key + ": a class is " + (core ? "one name" : "the module and one name");
                        else if (TypeWords.Contains(name)) wrong = name + " is a type's name";
                        else if (e.Key != CoreModule && doc.Sections.Any(s => s.Module == e.Key)) wrong = e.Key + " is a module too";
                    }
                    else if (e.Kind == CallKind.Call && method && !onClass && !onValue) wrong = "no class " + belongs + " for " + e.Key;
                    else if (e.Kind == CallKind.Call && !method && onClass) wrong = e.Key + ": a class's call is written with a colon";
                    else if (core && e.Kind == CallKind.Event && at < 0) wrong = e.Key + ": an event of core has a dot in its name";
                    else if (!core && belongs != section.Module && !onClass) wrong = belongs + " is no module and no class of this section";
                    else if (onClass || onValue) e.Class = belongs;
                    if (wrong != null) problem(e.Line, rule, wrong);
                    // One name once on a class and once in a mod's module. Core's libraries and values may share one.
                    else if ((onClass || belongs == section.Module) && !taken.Add(belongs + " " + name))
                        problem(e.Line, "member", belongs + " has " + name + " twice");
                }
                foreach (var c in classes.Values)
                {
                    var first = section.Entries.Where(e => e.Class == c.Key).Select(e => Release(e.Since)).Where(v => v != null).Min();
                    if (first != null && Release(c.Since) > first)
                        problem(c.Line, "since", "class " + c.Key + " is " + c.Since + ", and has a member of " + first);
                }
            }
        }

        private static Version Release(string since) =>
            since != null && ThreePart(since) ? System.Version.Parse(since) : null;

        private static void Types(CallsDoc doc, Action<int, string, string> problem)
        {
            var entries = doc.Sections.SelectMany(s => s.Entries).ToList();
            var classes = new HashSet<string>(entries.Where(e => e.Kind == CallKind.Class).Select(e => e.Key).Concat(OutsideClasses),
                StringComparer.Ordinal);
            foreach (var e in entries)
                foreach (var type in e.Args.Select(a => a.Type).Concat(e.Returns))
                    if (!IsType(type, classes)) problem(e.Line, "type", "\"" + type + "\" isn't a type");
        }

        // item (" | " item)*, and "<class> | nil" has one spelling: "<class>?".
        private static bool IsType(string text, HashSet<string> classes)
        {
            var items = new List<string>();
            int depth = 0, start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '(' || text[i] == '{') depth++;
                else if (text[i] == ')' || text[i] == '}') depth--;
                else if (depth == 0 && string.CompareOrdinal(text, i, " | ", 0, 3) == 0)
                {
                    items.Add(text.Substring(start, i - start));
                    start = i + 3;
                }
            }
            items.Add(text.Substring(start));
            if (items.Count == 2 && items.Contains("nil") && items.Any(classes.Contains)) return false;
            return items.All(item =>
            {
                if (item.EndsWith("?", StringComparison.Ordinal)) item = item.Substring(0, item.Length - 1);
                else while (item.EndsWith("[]", StringComparison.Ordinal)) item = item.Substring(0, item.Length - 2);
                return IsBase(item, classes);
            });
        }

        private static bool IsBase(string text, HashSet<string> classes)
        {
            if (classes.Contains(text) || (text != "part" && text != "names" && TypeWords.Contains(text))) return true;
            if (Regex.IsMatch(text, "^\"[A-Za-z0-9 _-]+\"$")) return true;
            var generic = Regex.Match(text, "^(part|names)<(.+)>$");
            if (generic.Success)
                return generic.Groups[1].Value == "part" ? classes.Contains(generic.Groups[2].Value) : Key.IsMatch(generic.Groups[2].Value);
            bool table = text.StartsWith("{", StringComparison.Ordinal) && text.EndsWith("}", StringComparison.Ordinal);
            bool function = text.StartsWith("function(", StringComparison.Ordinal) && text.EndsWith(")", StringComparison.Ordinal);
            if (!table && !function) return false;
            int open = table ? 1 : "function(".Length;
            var inside = text.Substring(open, text.Length - open - 1);
            var fields = Params(inside, out var wrong);
            // A table's keys have no order, so there an optional one may come first.
            bool read = function ? wrong == null : inside.Trim().Length == 0 || fields.Count == Split(inside).Count;
            return read && fields.All(f => (function || f.Name != "...") && IsType(f.Type, classes));
        }

        /// <summary>A mod's things say which parts they can have by a field that has the name of the part's class, with
        /// "?": test.thing.item.light -> test.thing.light? Any other field is an ordinary one. Core has no parts.</summary>
        public static List<string> Parts(CallsSection section)
        {
            var classes = new HashSet<string>(section.Entries.Where(e => e.Kind == CallKind.Class).Select(e => e.Key),
                StringComparer.Ordinal);
            return section.Entries.Where(e =>
            {
                if (e.Kind != CallKind.Field || e.Class == null) return false;
                var part = section.Module + e.Key.Substring(e.Class.Length);
                return classes.Contains(part) && e.Returns.SequenceEqual(new[] { part + "?" });
            }).Select(e => e.Key).ToList();
        }

        private static bool ThreePart(string version) => Regex.IsMatch(version, @"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}$");

        // The list and the description under a heading. Returns the last line it took.
        private static int Head(string[] lines, int heading, CallsEntry entry, int format, Action<int, string, string> problem)
        {
            string[] known = format == 2
                ? new[] { "since", "works for", "set", "needs", "cheats" }
                : new[] { "since", "works for", "needs" };
            var seen = new List<string>();
            bool unknown = false;
            string needs = null, cheats = null;
            int i = heading + 1;
            for (; i < lines.Length && lines[i].StartsWith("- ", StringComparison.Ordinal); i++)
            {
                var m = Regex.Match(lines[i], "^- (" + string.Join("|", known) + @"): (.*\S)\s*$");
                if (!m.Success)
                {
                    problem(i, "list-line", "only these lines go here: " + string.Join(", ", known));
                    unknown = true;
                    continue;
                }
                var name = m.Groups[1].Value;
                var value = m.Groups[2].Value;
                seen.Add(name);
                if (name == "since") entry.Since = value;
                // Pages of the older format call modkit-only by its earlier name.
                else if (name == "works for") entry.WorksFor = format == 1 && value == "modded-only" ? "modkit-only" : value;
                else if (name == "set") entry.Set = value;
                else if (name == "needs") needs = value;
                else cheats = value;
            }
            if (needs != null) entry.Needs = format == 2 ? needs.Split(new[] { ", " }, StringSplitOptions.None).ToList()
                : new List<string> { needs };
            entry.Cheats = cheats != null;
            if (!unknown)
            {
                if (entry.Since == null || !ThreePart(entry.Since)) problem(heading, "since", "\"- since: <major.minor.patch>\" is required");
                else if (entry.Kind == CallKind.Class)
                {
                    if (seen.Count != 1) problem(heading, "class", "a class has one \"since\" line and no other");
                }
                else if (entry.WorksFor == null || !Marks.Contains(entry.WorksFor))
                    problem(heading, "mark", "\"- works for:\" is one of " + string.Join(", ", Marks));
                else if (!seen.SequenceEqual(known.Where(seen.Contains)))
                    problem(heading, "list-order", "the order is " + string.Join(", ", known) + ", each once");
                else if (entry.Set != null && (entry.Kind != CallKind.Field || !Marks.Contains(entry.Set)))
                    problem(heading, "set", "\"- set:\" goes on a field and is one of " + string.Join(", ", Marks));
                else if (cheats != null && (cheats != "on" || (entry.Kind == CallKind.Field && entry.Set == null)))
                    problem(heading, "cheats", "\"- cheats:\" is on, and on a field it needs a \"- set:\" line");
                else if (format == 2 && (!entry.Needs.All(Permission.IsMatch) ||
                        entry.Needs.Zip(entry.Needs.Skip(1), string.CompareOrdinal).Any(order => order >= 0)))
                    problem(heading, "needs", "permissions in alphabetical order, each once, with a comma and one space between");
            }

            var description = i + 1 < lines.Length && lines[i].Trim().Length == 0 ? lines[i + 1].Trim() : "";
            if (description.Length == 0 || description.StartsWith("#", StringComparison.Ordinal) ||
                description.StartsWith("- ", StringComparison.Ordinal) || Fence.IsMatch(description))
            {
                problem(heading, "description", "a blank line and one line of text follow the list");
                return i - 1;
            }
            entry.Description = description;
            var prose = Regex.Replace(description, "`[^`]*`", "x");
            if (description.Length > MaxDescription)
                problem(i + 1, "description-long", description.Length + " characters, at most " + MaxDescription);
            else if (Regex.IsMatch(prose, @"[.!?]\s") || !Regex.IsMatch(prose, @"[.!?]$"))
                problem(i + 1, "description-sentence", "the first line is one whole sentence");
            return i + 1;
        }

        private static CallsEntry Heading(string heading, int line, Action<int, string, string> problem)
        {
            if (!Balanced(heading))
            {
                problem(line, "brackets", "unbalanced () or {}");
                return null;
            }
            var entry = new CallsEntry();
            bool isEvent = heading.StartsWith("event ", StringComparison.Ordinal);
            var rest = isEvent ? heading.Substring(6) : heading;
            int open = rest.IndexOf('('), arrow = rest.IndexOf(" -> ", StringComparison.Ordinal);
            string name, returns = null;

            if (open >= 0 && (arrow < 0 || open < arrow))
            {
                int close = Closing(rest, open);
                name = rest.Substring(0, open);
                var after = rest.Substring(close + 1);
                if (after.Length > 0)
                {
                    if (isEvent || !after.StartsWith(" -> ", StringComparison.Ordinal))
                    {
                        problem(line, "heading", "after the brackets comes \" -> <returns>\", and nothing for an event");
                        return null;
                    }
                    returns = after.Substring(4);
                }
                entry.Kind = isEvent ? CallKind.Event : CallKind.Call;
                var args = Params(rest.Substring(open + 1, close - open - 1), out var wrong);
                if (wrong != null) problem(line, wrong.Item1, wrong.Item2);
                entry.Args = args;
            }
            else
            {
                if (isEvent || arrow < 0)
                {
                    problem(line, "heading", "not a call, an event or a field");
                    return null;
                }
                name = rest.Substring(0, arrow);
                returns = rest.Substring(arrow + 4);
                entry.Kind = CallKind.Field;
            }

            if (!Key.IsMatch(name))
            {
                problem(line, "heading", "\"" + name + "\" isn't a name");
                return null;
            }
            entry.Key = isEvent ? "event " + name : name;
            if (returns != null)
            {
                entry.Returns = Split(returns).Select(Squeeze).ToList();
                if (entry.Returns.Any(r => r.Length == 0 || r == "?") || (entry.Kind == CallKind.Field && entry.Returns.Count != 1))
                    problem(line, "returns", "a list of types, one for a field");
            }
            return entry;
        }

        /// <summary>The arguments inside brackets, or the fields inside braces. wrong is the first rule broken, or null.</summary>
        internal static List<CallsParam> Params(string text, out Tuple<string, string> wrong)
        {
            var found = new List<CallsParam>();
            wrong = null;
            if (text.Trim().Length == 0) return found;
            foreach (var part in Split(text))
            {
                var m = Param.Match(Squeeze(part));
                if (!m.Success)
                {
                    wrong = wrong ?? Tuple.Create("argument", "\"" + part + "\" isn't \"name: type\"");
                    continue;
                }
                var p = new CallsParam
                {
                    Name = m.Groups[1].Value,
                    Optional = m.Groups[2].Success || m.Groups[1].Value == "...",
                    Type = m.Groups[3].Value,
                };
                if (found.Any(f => f.Name == "...")) wrong = wrong ?? Tuple.Create("argument-rest", "\"...\" comes last");
                else if (!p.Optional && found.Any(f => f.Optional))
                    wrong = wrong ?? Tuple.Create("argument-order", p.Name + " is required, after an optional one");
                found.Add(p);
            }
            return found;
        }

        private static string Squeeze(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

        // At commas outside () and {}.
        private static List<string> Split(string text)
        {
            var parts = new List<string>();
            int depth = 0, start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '(' || c == '{') depth++;
                else if (c == ')' || c == '}') depth--;
                else if (c == ',' && depth == 0)
                {
                    parts.Add(text.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            parts.Add(text.Substring(start).Trim());
            return parts;
        }

        private static bool Balanced(string text)
        {
            var open = new Stack<char>();
            foreach (char c in text)
            {
                if (c == '(' || c == '{') open.Push(c);
                else if (c == ')' && (open.Count == 0 || open.Pop() != '(')) return false;
                else if (c == '}' && (open.Count == 0 || open.Pop() != '{')) return false;
            }
            return open.Count == 0;
        }

        private static int Closing(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '(') depth++;
                else if (text[i] == ')' && --depth == 0) return i;
            }
            return text.Length - 1;
        }
    }

    internal enum DiffKind { Removed, Changed, Added }

    internal sealed class CallsDiff
    {
        public DiffKind Kind;
        /// <summary>The entry's key, or "&lt;module&gt; &lt;major&gt;" for a section without entries.</summary>
        public string Key;
        public string What;
    }

    internal sealed class CallsVerdict
    {
        public List<string> Failures = new List<string>();
        public string Report;
    }

    internal static class CallsCompare
    {
        public const string ChangelogHeading = "### Changed or removed script calls";

        public static List<CallsDiff> Diff(CallsDoc old, CallsDoc now)
        {
            var diffs = new List<CallsDiff>();
            void Add(DiffKind kind, string key, string what) => diffs.Add(new CallsDiff { Kind = kind, Key = key, What = what });
            CallsSection Match(CallsDoc doc, CallsSection like) =>
                doc.Sections.FirstOrDefault(s => s.Module == like.Module && s.Major == like.Major);

            foreach (var was in old.Sections)
            {
                var section = Match(now, was);
                if (section == null && was.Entries.Count == 0) Add(DiffKind.Removed, was.Module + " " + was.Major, "the section");
                foreach (var entry in was.Entries)
                {
                    var current = section?.Entries.FirstOrDefault(e => e.Key == entry.Key);
                    if (current == null) Add(DiffKind.Removed, entry.Key, "the entry");
                    else Entry(entry, current, (kind, what) => Add(kind, entry.Key, what));
                }
            }
            foreach (var section in now.Sections)
            {
                var was = Match(old, section);
                if (was == null && section.Entries.Count == 0) Add(DiffKind.Added, section.Module + " " + section.Major, "a section");
                foreach (var entry in section.Entries)
                    if (was == null || was.Entries.All(e => e.Key != entry.Key)) Add(DiffKind.Added, entry.Key, "a new entry");
            }
            return diffs;
        }

        private static void Entry(CallsEntry was, CallsEntry now, Action<DiffKind, string> add)
        {
            if (was.Kind != now.Kind)
            {
                add(DiffKind.Changed, "it was a " + was.Kind.ToString().ToLowerInvariant());
                return;
            }
            Params(was.Args, now.Args, "argument ", add);
            for (int i = 0; i < Math.Max(was.Returns.Count, now.Returns.Count); i++)
            {
                string at = "return " + (i + 1);
                if (i >= now.Returns.Count) add(DiffKind.Changed, at + " removed");
                else if (i >= was.Returns.Count)
                    add(now.Returns[i].EndsWith("?", StringComparison.Ordinal) ? DiffKind.Added : DiffKind.Changed, at + " is new");
                else
                {
                    string a = was.Returns[i], b = now.Returns[i];
                    if (a.EndsWith("?", StringComparison.Ordinal) != b.EndsWith("?", StringComparison.Ordinal))
                        add(DiffKind.Changed, at + " \"?\"");
                    Type(a.TrimEnd('?'), b.TrimEnd('?'), at, add);
                }
            }
            Mark("works for", was.WorksFor, now.WorksFor, add);
            if (was.Set == null && now.Set != null) add(DiffKind.Added, "it can be set");
            else if (was.Set != null && now.Set == null) add(DiffKind.Changed, "it can't be set any more");
            else Mark("set", was.Set, now.Set, add);
            if (was.Cheats != now.Cheats)
                add(now.Cheats ? DiffKind.Changed : DiffKind.Added, now.Cheats ? "needs cheats" : "works without cheats");
            if (!was.Needs.SequenceEqual(now.Needs))
                add(now.Needs.All(was.Needs.Contains) ? DiffKind.Added : DiffKind.Changed,
                    "needs " + (now.Needs.Count == 0 ? "nothing any more" : string.Join(", ", now.Needs)));
        }

        // A lower mark reaches fewer players.
        private static void Mark(string what, string was, string now, Action<DiffKind, string> add)
        {
            int before = Array.IndexOf(CallsDoc.Marks, was), after = Array.IndexOf(CallsDoc.Marks, now);
            if (after < before) add(DiffKind.Changed, what + " " + was + " became " + now);
            else if (after > before) add(DiffKind.Added, what + " " + now);
        }

        // A call's arguments, a callback's arguments or a table's fields, by position.
        private static void Params(List<CallsParam> was, List<CallsParam> now, string what, Action<DiffKind, string> add)
        {
            for (int i = 0; i < Math.Max(was.Count, now.Count); i++)
            {
                if (i >= now.Count) add(DiffKind.Changed, what + was[i].Name + " removed");
                else if (i >= was.Count) add(now[i].Optional ? DiffKind.Added : DiffKind.Changed, what + now[i].Name + " is new");
                else if (was[i].Name != now[i].Name) add(DiffKind.Changed, what + was[i].Name + " is now " + now[i].Name);
                else Param(was[i], now[i], what, add);
            }
        }

        private static void Param(CallsParam was, CallsParam now, string what, Action<DiffKind, string> add)
        {
            if (was.Optional != now.Optional)
                add(now.Optional ? DiffKind.Added : DiffKind.Changed, what + now.Name + (now.Optional ? " became optional" : " became required"));
            Type(was.Type, now.Type, what + now.Name, add);
        }

        private static void Type(string was, string now, string what, Action<DiffKind, string> add)
        {
            if (was == now) return;
            var oldFields = Shape(was, "{", "}");
            var newFields = Shape(now, "{", "}");
            if (oldFields != null && newFields != null)
            {
                foreach (var field in oldFields)
                {
                    var current = newFields.FirstOrDefault(f => f.Name == field.Name);
                    if (current == null) add(DiffKind.Changed, what + ": key " + field.Name + " removed");
                    else Param(field, current, what + ": key ", add);
                }
                foreach (var field in newFields.Where(f => oldFields.All(o => o.Name != f.Name)))
                    add(field.Optional ? DiffKind.Added : DiffKind.Changed, what + ": key " + field.Name + " is new");
                return;
            }
            var oldArgs = Shape(was, "function(", ")");
            var newArgs = Shape(now, "function(", ")");
            if (oldArgs != null && newArgs != null) Params(oldArgs, newArgs, what + ": argument ", add);
            else add(DiffKind.Changed, what + " was " + was + ", is " + now);
        }

        // null when the text isn't one shape from end to end.
        private static List<CallsParam> Shape(string type, string open, string close)
        {
            if (!type.StartsWith(open, StringComparison.Ordinal) || !type.EndsWith(close, StringComparison.Ordinal)) return null;
            var inside = type.Substring(open.Length, type.Length - open.Length - close.Length);
            int depth = 0;
            foreach (char c in inside)
            {
                if (c == '(' || c == '{') depth++;
                else if ((c == ')' || c == '}') && --depth < 0) return null;        // "{a: x} | {b: y}"
            }
            var found = CallsDoc.Params(inside, out var wrong);
            return wrong != null && wrong.Item1 == "argument" ? null : found;
        }

        /// <summary>old is null for the first release with script calls.</summary>
        public static CallsVerdict Judge(CallsDoc old, CallsDoc now, int freezeMajor, string changelog)
        {
            var diffs = old == null ? new List<CallsDiff>() : Diff(old, now);
            var verdict = Judge(old?.Version, now.Version, diffs, freezeMajor, changelog);
            foreach (var section in now.Sections)
                foreach (var entry in section.Entries)
                {
                    var was = old?.Sections.FirstOrDefault(s => s.Module == section.Module && s.Major == section.Major)?
                        .Entries.FirstOrDefault(e => e.Key == entry.Key);
                    if (was != null && entry.Since != was.Since)
                        verdict.Failures.Add(entry.Key + ": since was " + was.Since + " and is " + entry.Since);
                    else if (was == null && old != null && entry.Since != now.Version.ToString())
                        verdict.Failures.Add(entry.Key + ": new, so since is " + now.Version + ", not " + entry.Since);
                    else if (old == null && (!Version.TryParse(entry.Since, out var since) || since > now.Version))
                        verdict.Failures.Add(entry.Key + ": since " + entry.Since + " is after " + now.Version);
                }
            return verdict;
        }

        private static CallsVerdict Judge(Version old, Version now, List<CallsDiff> diffs, int freezeMajor, string changelog)
        {
            var verdict = new CallsVerdict();
            string[] Keys(DiffKind kind) => diffs.Where(d => d.Kind == kind).Select(d => d.Key).Distinct()
                .OrderBy(k => k, StringComparer.Ordinal).ToArray();
            string Count(DiffKind kind)
            {
                var keys = Keys(kind);
                return kind.ToString().ToLowerInvariant() + " " + keys.Length + (keys.Length == 0 ? "" : " (" + string.Join(", ", keys) + ")");
            }
            verdict.Report = Count(DiffKind.Added) + ", " + Count(DiffKind.Changed) + ", " + Count(DiffKind.Removed);
            if (old == null) return verdict;
            if (now < old)
            {
                verdict.Failures.Add("version " + now + " is older than " + old);
                return verdict;
            }

            bool patch = now.Major == old.Major && now.Minor == old.Minor;
            bool frozen = old.Major >= freezeMajor;
            var listed = Listed(changelog, now);
            foreach (var diff in diffs)
            {
                string said = diff.Key + " (" + diff.Kind.ToString().ToLowerInvariant() + ": " + diff.What + ")";
                if (patch) verdict.Failures.Add("a patch can't touch " + said);
                else if (diff.Kind == DiffKind.Added) continue;
                else if (frozen) verdict.Failures.Add("frozen since " + freezeMajor + ".0.0: " + said);
                else if (!listed.Any(l => l.Contains("`" + diff.Key + "`")))
                    verdict.Failures.Add("not in the changelog under \"" + ChangelogHeading + "\": " + said);
            }
            return verdict;
        }

        private static List<string> Listed(string changelog, Version version)
        {
            var found = new List<string>();
            bool release = false, heading = false;
            foreach (var line in changelog.Replace("\r", "").Split('\n'))
            {
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    release = Regex.IsMatch(line, "^## " + Regex.Escape(version.ToString()) + @"(\s|$)");
                    heading = false;
                }
                else if (line.StartsWith("###", StringComparison.Ordinal)) heading = release && line.Trim() == ChangelogHeading;
                else if (heading && line.StartsWith("- ", StringComparison.Ordinal)) found.Add(line);
            }
            return found;
        }
    }

    internal static class CallsCheck
    {
        /// <summary>What differs between a module's section and what the mod registers, both ways.</summary>
        public static List<string> Module(CallsDoc doc, string module, int major, string grantOrNull,
            IEnumerable<string> functions, IEnumerable<string> events)
        {
            var wrong = new List<string>();
            var section = doc.Sections.FirstOrDefault(s => s.Module == module && s.Major == major);
            if (section == null)
            {
                wrong.Add("no section " + module + " " + major);
                return wrong;
            }
            var expected = functions.Select(f => module + "." + f).Concat(events.Select(e => "event " + module + "." + e)).ToList();
            var written = section.Entries.Select(e => e.Key).ToList();
            wrong.AddRange(expected.Except(written).Select(k => "not in the file: " + k));
            wrong.AddRange(written.Except(expected).Select(k => "not in the code: " + k));
            foreach (var entry in section.Entries)
            {
                if (entry.Kind == CallKind.Field) wrong.Add("a module has no fields: " + entry.Key);
                var needs = entry.Needs.Count == 0 ? null : string.Join(", ", entry.Needs);
                if (needs != grantOrNull) wrong.Add(entry.Key + ": needs is " + (needs ?? "absent") + ", the module's is " + (grantOrNull ?? "none"));
            }
            return wrong;
        }
    }
}
