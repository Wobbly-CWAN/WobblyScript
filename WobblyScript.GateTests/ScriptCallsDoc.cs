// From WobblyScript 1.0.1 (WobblyScript.GateTests/ScriptCallsDoc.cs). A mod that offers modules to packs copies this file
// into its own offline test project: copy, don't edit. It reads docs/script-calls.md, compares it with the last release
// and checks it against a module's registered names. It needs nothing but System.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ScriptCalls
{
    internal enum CallKind { Call, Event, Field }

    internal sealed class CallsParam
    {
        public string Name;
        public bool Optional;
        public string Type;
    }

    internal sealed class CallsEntry
    {
        /// <summary>The name as a script writes it; "event &lt;name&gt;" for an event.</summary>
        public string Key;
        public CallKind Kind;
        public List<CallsParam> Args = new List<CallsParam>();
        /// <summary>Each a type, with "?" at the end when it may be nil. A field has exactly one.</summary>
        public List<string> Returns = new List<string>();
        public string Since;
        public string WorksFor;
        public string Needs;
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
        public static readonly string[] Marks = { "host", "modded-only", "everyone-less", "everyone" };      // lowest first

        public string ModName;
        public Version Version;
        public List<CallsSection> Sections = new List<CallsSection>();

        private const string Name = @"[a-z_][a-z0-9_]*([.:][a-z_][a-z0-9_]*)*";
        private static readonly Regex Key = new Regex("^" + Name + "$");
        private static readonly Regex Section = new Regex(@"^## ([a-z0-9_]+(\.[a-z0-9_]+)*) ([0-9]{1,6})\s*$");
        private static readonly Regex Title = new Regex(@"^# Script calls: (.*\S) (\S+)\s*$");
        private static readonly Regex Fence = new Regex(@"^ {0,3}(`{3,}|~{3,})");
        private static readonly Regex Param = new Regex(@"^(\.\.\.|[a-z_][a-z0-9_]*)(\?)?: (.+)$");

        /// <summary>Reads the file. Every rule broken adds "line N: rule: detail" to problems.</summary>
        public static CallsDoc Parse(string text, List<string> problems)
        {
            var doc = new CallsDoc();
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
                    entry = Heading(line.Substring(4).Trim(), i, Problem);
                    if (entry != null)
                    {
                        var bare = entry.Kind == CallKind.Event ? entry.Key.Substring("event ".Length) : entry.Key;
                        if (section.Module != CoreModule && !bare.StartsWith(section.Module + ".", StringComparison.Ordinal))
                            Problem(i, "prefix", entry.Key + " doesn't start with " + section.Module + ".");
                        if (section.Entries.Any(e => e.Key == entry.Key)) Problem(i, "duplicate", entry.Key + " is there twice");
                        section.Entries.Add(entry);
                    }
                    var kept = entry ?? new CallsEntry();
                    i = Head(lines, i, kept, Problem);
                    if (kept.Description != null) body.Add(kept.Description);
                }
                else body.Add(line);
            }
            Close();
            return doc;
        }

        private static bool ThreePart(string version) => Regex.IsMatch(version, @"^[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}$");

        // The list and the description under a heading. Returns the last line it took.
        private static int Head(string[] lines, int heading, CallsEntry entry, Action<int, string, string> problem)
        {
            string[] known = { "since", "works for", "needs" };
            var seen = new List<string>();
            bool unknown = false;
            int i = heading + 1;
            for (; i < lines.Length && lines[i].StartsWith("- ", StringComparison.Ordinal); i++)
            {
                var m = Regex.Match(lines[i], @"^- (since|works for|needs): (.*\S)\s*$");
                if (!m.Success)
                {
                    problem(i, "list-line", "only \"since\", \"works for\" and \"needs\" lines go here");
                    unknown = true;
                    continue;
                }
                var name = m.Groups[1].Value;
                var value = m.Groups[2].Value;
                seen.Add(name);
                if (name == "since") entry.Since = value;
                else if (name == "works for") entry.WorksFor = value;
                else entry.Needs = value;
            }
            if (!unknown)
            {
                if (entry.Since == null || !ThreePart(entry.Since)) problem(heading, "since", "\"- since: <major.minor.patch>\" is required");
                else if (entry.WorksFor == null || !Marks.Contains(entry.WorksFor))
                    problem(heading, "mark", "\"- works for:\" is one of " + string.Join(", ", Marks));
                else if (!seen.SequenceEqual(known.Where(seen.Contains)))
                    problem(heading, "list-order", "the order is since, works for, needs, each once");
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
            int before = Array.IndexOf(CallsDoc.Marks, was.WorksFor), after = Array.IndexOf(CallsDoc.Marks, now.WorksFor);
            if (after < before) add(DiffKind.Changed, "works for " + was.WorksFor + " became " + now.WorksFor);
            else if (after > before) add(DiffKind.Added, "works for " + now.WorksFor);
            if (was.Needs != now.Needs)
                add(now.Needs == null ? DiffKind.Added : DiffKind.Changed, "needs " + (now.Needs ?? "nothing any more"));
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

        /// <summary>The same rules for plain names, as Lua's own.</summary>
        public static CallsVerdict JudgeNames(Version old, Version now, IEnumerable<string> oldNames, IEnumerable<string> newNames,
            int freezeMajor, string changelog)
        {
            var was = new HashSet<string>(oldNames, StringComparer.Ordinal);
            var current = new HashSet<string>(newNames, StringComparer.Ordinal);
            var diffs = was.Where(n => !current.Contains(n)).Select(n => new CallsDiff { Kind = DiffKind.Removed, Key = n, What = "the name" })
                .Concat(current.Where(n => !was.Contains(n)).Select(n => new CallsDiff { Kind = DiffKind.Added, Key = n, What = "a new name" }))
                .ToList();
            return Judge(old, now, diffs, freezeMajor, changelog);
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
                if (entry.Needs != grantOrNull) wrong.Add(entry.Key + ": needs is " + (entry.Needs ?? "absent") + ", the module's is " + (grantOrNull ?? "none"));
            }
            return wrong;
        }
    }
}
