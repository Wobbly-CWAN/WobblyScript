using MoonSharp.Interpreter;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ScriptCalls;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Groups CALLS, LUA and FMT: the docs' script calls against the code and the last release. Not named GateCases*, so
    // that the in-game self-test, which has no docs, doesn't compile it.
    internal static partial class GateCases
    {
        /// <summary>D151: WobblyScript's calls are frozen from 2.0.0.</summary>
        private const int FreezeMajor = 2;

        // The page is 1.1.0's until part 6, and calls the permission what it was called then.
        private static string Renamed(string permission) => permission == "spawn" ? CorePermissions.Spawn : permission;

        // As bytes, so that a byte order mark reaches the parser.
        private static string Embedded(string name)
        {
            using (var stream = typeof(Rig).Assembly.GetManifestResourceStream(name))
            {
                Check.That(stream != null, "not embedded: " + name);
                var copy = new MemoryStream();
                stream.CopyTo(copy);
                return Encoding.UTF8.GetString(copy.ToArray());
            }
        }

        private static CallsDoc Calls(string resource)
        {
            var problems = new List<string>();
            var doc = CallsDoc.Parse(Embedded(resource), problems);
            Check.That(problems.Count == 0, resource + ": " + string.Join(" | ", problems));
            return doc;
        }

        private static Version ProductVersion() =>
            Version.Parse(Regex.Match(Embedded("WobblyScript.csproj"), "<Version>([^<]+)</Version>").Groups[1].Value);

        private static List<ModuleDef> CoreModules(Rig rig) =>
            rig.S.Modules.All.Where(m => m.Owner == ModuleRegistry.CoreOwner).ToList();

        // A function with its module's name is a global: use, require, wait.
        private static string CoreKey(string module, string function) => function == module ? module : module + "." + function;

        /// <summary>A handle's members as its descriptor's Index has them: name, and whether it is a method.</summary>
        private static List<(string Name, bool Method)> Members(string file)
        {
            var source = Embedded(file);
            int from = source.IndexOf("public DynValue Index(", StringComparison.Ordinal);
            Check.That(from >= 0, file + " has no Index");
            int to = source.IndexOf("default: ", from, StringComparison.Ordinal);
            Check.That(to >= 0, file + ": Index has no default");
            var body = source.Substring(from, to - from);
            var labels = Regex.Matches(body, "case \"([a-z_]+)\":").Cast<Match>().ToList();
            return labels.Select((label, i) =>
            {
                int start = label.Index + label.Length;
                var text = body.Substring(start, (i + 1 < labels.Count ? labels[i + 1].Index : body.Length) - start);
                return (label.Groups[1].Value, text.Contains("NewCallback") || text.Contains("Method("));
            }).ToList();
        }

        private static SortedSet<string> LuaNames() => new SortedSet<string>(Allowlist.Lua, StringComparer.Ordinal);

        static partial void CallsDocs(List<GateCase> list)
        {
            Add(list, "CALLS1", () =>
            {
                var doc = Calls("docs/script-calls.md");
                Check.That(doc.Sections.Count == 1 && doc.Sections[0].Module == CallsDoc.CoreModule && doc.Sections[0].Major == 1,
                    "the file has one section, core 1");
                var entries = doc.Sections[0].Entries;
                var rig = new Rig();
                var modules = CoreModules(rig);
                Check.That(modules.All(m => m.Major == 1), "a core module isn't major 1");

                var code = new List<string>();
                foreach (var m in modules)
                {
                    code.AddRange(m.Functions.Keys.Select(f => "call " + CoreKey(m.Name, f)));
                    code.AddRange(m.Events.Select(e => "event event " + e));
                }
                var members = Members("Player.cs");
                Check.That(members.Count >= 17 && members.Any(m => m.Name == "teleport"), "only " + members.Count + " player members read");
                var areaMembers = Members("Area.cs");
                Check.That(areaMembers.Count >= 4 && areaMembers.Any(m => m.Name == "contains"), "only " + areaMembers.Count + " area members read");
                var objectMembers = Members("Object.cs");
                Check.That(objectMembers.Count >= 9 && objectMembers.Any(m => m.Name == "move"), "only " + objectMembers.Count + " object members read");
                code.AddRange(members.Select(m => m.Method ? "call player:" + m.Name : "field player." + m.Name));
                code.AddRange(areaMembers.Select(m => m.Method ? "call area:" + m.Name : "field area." + m.Name));
                code.AddRange(objectMembers.Select(m => m.Method ? "call object:" + m.Name : "field object." + m.Name));
                var written = entries.Select(e => e.Kind.ToString().ToLowerInvariant() + " " + e.Key).ToList();
                var absent = code.Except(written).ToList();
                var extra = written.Except(code).ToList();
                Check.That(absent.Count == 0 && extra.Count == 0,
                    "not in the file: " + string.Join(", ", absent) + "; not in the code: " + string.Join(", ", extra));

                var lua = new StringBuilder("local p = players.all()[1]\n");
                foreach (var m in members) lua.Append("log.info('kind " + m.Name + " ' .. type(p['" + m.Name + "']))\n");
                lua.Append("local a = areas.circle(0, 0, 5)\n");
                foreach (var m in areaMembers) lua.Append("log.info('area " + m.Name + " ' .. type(a['" + m.Name + "']))\n");
                lua.Append("local o = world.spawn('flag', 0, 0, 0)\n");
                foreach (var m in objectMembers) lua.Append("log.info('object " + m.Name + " ' .. type(o['" + m.Name + "']))\n");
                rig.Approved.Add("case/world.spawn");
                rig.Load("case", lua.ToString(), Asks("world.spawn"));
                foreach (var m in objectMembers)
                    Check.That(rig.Host.Logged("object " + m.Name + " " + (m.Method ? "function" : "")), "object " + m.Name + " isn't what the file says");
                foreach (var m in areaMembers)
                    Check.That(rig.Host.Logged("area " + m.Name + " " + (m.Method ? "function" : "")), "area " + m.Name + " isn't what the file says");
                foreach (var m in members)
                {
                    Check.That(rig.Host.Logged("kind " + m.Name + " "), "no kind read for " + m.Name);
                    Check.Equal(m.Method, rig.Host.Logged("kind " + m.Name + " function"), m.Name + " is a function");
                }

                int functions = 0;
                foreach (var m in modules)
                    foreach (var f in m.Functions)
                    {
                        functions++;
                        var key = CoreKey(m.Name, f.Key);
                        bool says = entries.First(e => e.Key == key).Text.Contains("while the pack loads");
                        Check.Equal(f.Value.LoadSafe, says, key + " says it can be called while the pack loads");
                    }
                return written.Count + " entries, " + functions + " functions, " + members.Count + " player members, " + areaMembers.Count + " area members, " + objectMembers.Count + " object members";
            });

            Add(list, "CALLS2", () =>
            {
                var doc = Calls("docs/script-calls.md");
                Check.Equal("WobblyScript", doc.ModName, "the title's name");
                Check.Equal(ProductVersion(), doc.Version, "the title's version");
                var unknown = doc.Sections.SelectMany(s => s.Entries)
                    .SelectMany(e => e.Needs.Where(n => !CorePermissions.IsCore(Renamed(n))).Select(n => e.Key + " needs " + n)).ToList();
                Check.That(unknown.Count == 0, "not one of core's permissions: " + string.Join(", ", unknown));
                return doc.Sections.Sum(s => s.Entries.Count) + " entries parsed";
            });

            Add(list, "CALLS4", () =>
            {
                var entries = Calls("docs/script-calls.md").Sections.SelectMany(s => s.Entries)
                    .Where(e => e.Kind != CallKind.Class).ToList();
                var rows = new Dictionary<string, bool>(StringComparer.Ordinal);
                var wrong = new List<string>();
                bool inside = false;
                foreach (var line in Embedded("docs/players-without-mods.md").Replace("\r", "").Split('\n'))
                {
                    if (line.StartsWith("## ", StringComparison.Ordinal)) inside = line.Trim() == "## Call by call";
                    if (!inside || !line.StartsWith("|", StringComparison.Ordinal)) continue;
                    var cells = line.Split('|');
                    if (cells.Length < 4) continue;
                    foreach (Match key in Regex.Matches(cells[1], "`([^`]+)`"))
                    {
                        var name = key.Groups[1].Value;
                        if (rows.ContainsKey(name)) wrong.Add(name + " is in two rows");
                        rows[name] = cells[2].Trim().StartsWith("**modkit-only:**", StringComparison.Ordinal);
                    }
                }
                foreach (var entry in entries)
                    if (!rows.TryGetValue(entry.Key, out var modkitOnly))
                    {
                        if (entry.WorksFor != "host") wrong.Add(entry.Key + " has no row");
                    }
                    else if (modkitOnly != (entry.WorksFor == "modded-only"))
                        wrong.Add(entry.Key + ": the row says " + (modkitOnly ? "" : "not ") + "modkit-only, the file " + entry.WorksFor);
                wrong.AddRange(rows.Keys.Where(k => entries.All(e => e.Key != k)).Select(k => k + " is no call"));
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return rows.Count + " keys, modkit-only: " + string.Join(", ", rows.Where(r => r.Value).Select(r => r.Key));
            });

            Add(list, "LUA1", Builtins);

            // Nothing of 1.1.0 goes without a word about it: every name of its page is still there, or OldNames has it.
            Add(list, "OLD1", () =>
            {
                var named = new HashSet<string>(NameList().Select(n => n.Name.Substring(n.Name.IndexOf(' ') + 1)), StringComparer.Ordinal);
                var entries = Calls("baseline/script-calls.md").Sections.SelectMany(s => s.Entries).ToList();
                var wrong = new List<string>();
                foreach (var entry in entries)
                {
                    bool isEvent = entry.Kind == CallKind.Event;
                    var name = isEvent ? entry.Key.Substring("event ".Length) : entry.Key.Replace(':', '.');
                    int dot = name.IndexOf('.');
                    var (where, old) = isEvent ? ("events.on", name) : (name.Substring(0, Math.Max(0, dot)), name.Substring(dot + 1));
                    var rows = OldNames.Rows.Where(r => r.Where == where && r.Old == old).ToList();
                    bool there = !isEvent && named.Contains(name);
                    if (!there && rows.Count == 0) wrong.Add(entry.Key + ": gone, and no row");
                    else if (there && rows.Any(r => r.Kind != OldNames.Kind.Form)) wrong.Add(entry.Key + ": still there, and its row says gone");
                }
                Check.That(wrong.Count == 0, string.Join(" | ", wrong));
                return entries.Count + " entries of 1.1.0";
            });

            Add(list, "OLD2", () =>
            {
                // The two that are still there only to say what took their place.
                var stubs = new[] { "wait", "events.on" };
                var there = Allowlist.Names.Concat(NameList().Select(n => n.Name.Substring(n.Name.IndexOf(' ') + 1))).ToList();
                var back = OldNames.Rows.Where(r => r.Kind == OldNames.Kind.Gone)
                    .Select(r => r.Where.Length == 0 ? r.Old : r.Where + "." + r.Old)
                    .Where(n => !stubs.Contains(n) && there.Contains(n)).ToList();
                Check.That(back.Count == 0, "gone, and still a name: " + string.Join(", ", back));
                return OldNames.Rows.Length + " rows";
            });

            Add(list, "NM1", () =>
            {
                var named = NameList().Select(n => n.Name).ToList();
                var found = ApiNames();
                var absent = found.Except(named).ToList();
                var extra = named.Except(found).ToList();
                Check.That(absent.Count == 0 && extra.Count == 0,
                    "not in names-1.2.txt: " + string.Join(", ", absent) + "; not in a 1.2 pack: " + string.Join(", ", extra));
                return found.Count + " names";
            });

            Add(list, "NM2", () =>
            {
                var cases = new HashSet<string>(All().Select(c => c.Name), StringComparer.Ordinal);
                var wrong = NameList().Where(n => !cases.Contains(n.Case)).Select(n => n.Name + ": " + n.Case).ToList();
                Check.That(wrong.Count == 0, "no such case: " + string.Join(", ", wrong));
                return "each name has a case";
            });

            Add(list, "FMT1", Format);
            Add(list, "FMT2", Format2);
        }

        // "<kind> <name>" and the case that covers it.
        private static IEnumerable<(string Name, string Case)> NameList() =>
            Embedded("baseline/names-1.2.txt").Replace("\r", "").Split('\n').Where(l => l.Length > 0 && l[0] != '#')
                .Select(l => (l.Substring(0, l.LastIndexOf(' ')), l.Substring(l.LastIndexOf(' ') + 1)));

        // What a running pack can name, as "<kind> <name>". The stubs of gone names are left out.
        private static List<string> ApiNames()
        {
            var rig = new Rig();
            BoardThings(rig);
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Load("case", "", SpawnGrant.Replace("grants", "permissions"));
            var builtins = LuaNames();
            var found = new List<string>();
            string KindOf(DynValue v) => v.UserData?.Object is EventRef ? "event" : v.Type == DataType.ClrFunction ? "method" : "fact";

            foreach (var key in pack.Script.Globals.Keys.Select(k => k.String))
            {
                if (pack.Script.Globals.Get(key).UserData?.Object is LibraryRef library)
                {
                    if (Stub(key)) continue;
                    found.Add("library " + key);
                    found.AddRange(library.Functions.Keys.Select(f => "call " + key + "." + f));
                    found.AddRange(library.Facts.Keys.Select(f => (KindOf(library.Facts[f]()) == "event" ? "event " : "fact ") + key + "." + f));
                }
                else if (!builtins.Contains(key) && key != "wait") found.Add("global " + key);      // wait only says task.wait
            }

            void Members(string type, string value, string[] names)
            {
                foreach (var name in names)
                    found.Add(KindOf(rig.Eval(pack, "return (" + value + ")." + name)) + " " + type + "." + name);
            }
            Members("player", "players.all()[1]", PlayerDescriptor.Names);
            Members("player.data", "players.all()[1].data", DataDescriptor.Names);
            Members("area", "areas.circle(position.new(0, 0, 0), 5)", AreaDescriptor.Names);
            Members("object", "world.spawn('number_board_red', position.new(0, 0, 0))", ObjectDescriptor.Names);     // the one kind with all of them
            Members("position", "position.new(1, 2, 3)", PositionDescriptor.Names);
            Members("color", "color.red", ColorDescriptor.Names);
            Members("task", "task.delay(1, function() end)", TaskDescriptor.Names);
            Members("event", "players.joined", EventDescriptor.Names);
            Members("connection", "players.joined:connect(function() end)", ConnectionDescriptor.Names);
            return found;
        }

        private static string Builtins()
        {
            var prefixes = new Dictionary<string, string>
            {
                ["Basic"] = "", ["Global constants"] = "", ["TableIterators"] = "", ["Metatables"] = "", ["ErrorHandling"] = "",
                ["String"] = "string.", ["Table"] = "table.", ["Coroutine"] = "coroutine.",
            };
            var headings = new HashSet<string>();
            var has = new HashSet<string>(StringComparer.Ordinal);
            var removed = new HashSet<string>(StringComparer.Ordinal);
            var besides = new HashSet<string>(StringComparer.Ordinal);
            string section = "";
            foreach (var line in Embedded("docs/lua-builtins.md").Replace("\r", "").Split('\n'))
            {
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    section = line.Substring(3).Trim();
                    headings.Add(section);
                    continue;
                }
                if (section == "Removed besides the above")
                    foreach (Match word in Regex.Matches(line, "`([^`]+)`"))
                        if (!word.Groups[1].Value.Contains(" ")) besides.Add(word.Groups[1].Value);
                if (!prefixes.TryGetValue(section, out var prefix)) continue;

                var parts = new List<(string Names, string Other)>();
                if (line.StartsWith("|", StringComparison.Ordinal))
                {
                    var cells = line.Split('|');
                    parts.Add((cells[1], string.Join("|", cells.Skip(2))));
                }
                else
                    foreach (var sentence in line.Split(new[] { ". " }, StringSplitOptions.None))
                    {
                        int colon = sentence.IndexOf(':');
                        if (colon >= 0) parts.Add((sentence.Substring(0, colon), sentence.Substring(colon + 1)));
                    }
                foreach (var part in parts)
                    foreach (Match m in Regex.Matches(part.Names, @"`(\w+)`(\s*\(also global\))?"))
                    {
                        var into = part.Other.Contains("removed") ? removed : has;
                        into.Add(prefix + m.Groups[1].Value);
                        if (m.Groups[2].Success) into.Add(m.Groups[1].Value);
                    }
            }

            var names = LuaNames();
            var tables = new[] { "string", "table", "math", "bit32", "coroutine", "<string>", "<string>.__index" };
            var wrong = new List<string>();
            wrong.AddRange(has.Where(n => !names.Contains(n)).Select(n => n + " is documented and not there"));
            wrong.AddRange(removed.Concat(besides).Where(names.Contains).Select(n => n + " is documented as removed and is there"));
            wrong.AddRange(names.Where(n => (n.StartsWith("string.", StringComparison.Ordinal) ||
                    n.StartsWith("table.", StringComparison.Ordinal) || n.StartsWith("coroutine.", StringComparison.Ordinal) ||
                    !n.Contains(".")) && !tables.Contains(n) && !has.Contains(n))
                .Select(n => n + " is there and not documented"));
            wrong.AddRange(new[] { "Math", "Bit32", "Removed besides the above" }.Where(h => !headings.Contains(h))
                .Select(h => "no section " + h));
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return has.Count + " documented, " + (removed.Count + besides.Count) + " removed";
        }

        private static string Format()
        {
            const string Root = "fixtures/calls/";
            var rows = Embedded(Root + "expect.tsv").Replace("\r", "").Split('\n').Skip(1).Where(l => l.Length > 0)
                .Select(l => l.Split('\t')).ToList();
            var files = typeof(Rig).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(Root, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                .Select(n => n.Substring(Root.Length)).Where(n => !n.Contains("/")).ToList();
            var listed = rows.Select(r => r[0]).ToList();
            Check.That(files.Count == listed.Count && !files.Except(listed).Any(), "expect.tsv and the fixtures differ");

            foreach (var row in rows)
            {
                string file = row[0], gate = row[1];
                var problems = new List<string>();
                var doc = CallsDoc.Parse(Embedded(Root + file), problems);
                if (gate == "accept")
                {
                    Check.That(problems.Count == 0, file + ": " + string.Join(" | ", problems));
                    var keys = string.Join(",", doc.Sections.SelectMany(s => s.Entries)
                        .Select(e => e.Kind.ToString().ToLowerInvariant() + "=" + e.Key));
                    Check.Equal(row[3], keys, file + ": the entries");
                }
                else
                {
                    var rule = Path.GetFileNameWithoutExtension(file).Substring("bad-".Length);
                    Check.That(problems.Count == 1 && problems[0].Contains(": " + rule + ": "),
                        file + ": wanted one " + rule + " problem, got " + problems.Count + ": " + string.Join(" | ", problems));
                }
            }
            Check.That(Embedded(Root + "good-crlf.md").Contains("\r\n"), "good-crlf.md lost its CRLF");
            Check.That(Embedded(Root + "good-bom.md").StartsWith("\uFEFF", StringComparison.Ordinal), "good-bom.md lost its mark");

            int judged = Judging(Embedded(Root + "good-basic.md"));
            return rows.Count + " fixtures, " + SiteFixtures() + " of the website's, " + judged + " judgements";
        }

        // The website's reader has its own fixtures; its "gate" column says what this parser should do with them.
        private static int SiteFixtures()
        {
            const string Root = "fixtures/calls/site/";
            var rows = Embedded(Root + "expect.tsv").Split('\n').Skip(1).Where(l => l.Length > 0)
                .Select(l => l.Split('\t')).ToList();
            var files = typeof(Rig).Assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith(Root, StringComparison.Ordinal) && n.EndsWith(".md", StringComparison.Ordinal))
                .Select(n => n.Substring(Root.Length)).ToList();
            var listed = rows.Select(r => r[0]).ToList();
            Check.That(files.Count == listed.Count && !files.Except(listed).Any(), "site/expect.tsv and its fixtures differ");

            var sums = Embedded(Root + "SHA256SUMS").Split('\n').Where(l => l.Length > 0).ToList();
            Check.Equal(files.Count + 1, sums.Count, "site/SHA256SUMS: a line per fixture and one for expect.tsv");
            foreach (var line in sums)
            {
                var name = line.Substring(66);
                using (var stream = typeof(Rig).Assembly.GetManifestResourceStream(Root + name))
                using (var sha = SHA256.Create())
                {
                    Check.That(stream != null, "site/SHA256SUMS names a file that isn't there: " + name);
                    var hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                    Check.Equal(line.Substring(0, 64), hash, "site/" + name + " is not the website's file");
                }
            }

            var wrong = new List<string>();
            // Why each refused file is refused here, so that one refused for the wrong reason shows.
            var rules = new Dictionary<string, string>
            {
                ["bad-blank-before-list.md"] = "since,description",
                ["bad-two-blank-lines.md"] = "description",
                ["bad-entry-before-section.md"] = "section-heading",
                ["bad-duplicate-section.md"] = "duplicate",
                ["bad-event-returns.md"] = "heading",
                ["bad-key-capital.md"] = "heading",
                ["bad-list-twice.md"] = "list-order",
            };
            foreach (var row in rows)
            {
                var problems = new List<string>();
                var doc = CallsDoc.Parse(Embedded(Root + row[0]), problems);
                var keys = problems.Count > 0 ? "" : string.Join(",", doc.Sections.SelectMany(s => s.Entries)
                    .Select(e => e.Kind.ToString().ToLowerInvariant() + "=" + e.Key));
                var found = string.Join(",", problems.Select(p => p.Split(new[] { ": " }, StringSplitOptions.None)[1]));
                if (row[1] == "reject" && (!rules.TryGetValue(row[0], out var expected) || found != expected))
                    wrong.Add(row[0] + ": refused for " + found);
                if ((row[1] == "accept") != (problems.Count == 0) || keys != row[3])
                    wrong.Add(row[0] + ": expected " + row[1] + ", got " +
                        (problems.Count == 0 ? "accept " + keys : string.Join(" & ", problems)));
            }
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return rows.Count;
        }

        // The fixtures of the second format, which the website's reader reads too, and the rules none of them breaks.
        private static string Format2()
        {
            const string Root = "fixtures/calls/v2/";
            // The rule each refused file breaks, by the start of its name.
            var rules = new[]
            {
                ("format", "format"), ("class-heading", "heading"), ("class-parent", "heading"), ("class-twice", "duplicate"),
                ("class-and", "member"), ("class", "class"), ("member", "member"), ("method", "member"), ("field", "member"),
                ("call", "member"), ("property", "member"), ("event", "member"), ("set", "set"), ("cheats", "cheats"),
                ("list-order", "list-order"), ("needs", "needs"), ("type", "type"),
            };
            var rows = Embedded(Root + "expect.tsv").Split('\n').Skip(1).Where(l => l.Length > 0)
                .Select(l => l.Split('\t')).ToList();
            var parts = Embedded(Root + "parts.tsv").Split('\n').Skip(1).Where(l => l.Length > 0)
                .Select(l => l.Split('\t')).ToDictionary(r => r[0], r => r[1]);
            var wrong = new List<string>();
            foreach (var row in rows)
            {
                string file = row[0];
                var problems = new List<string>();
                var doc = CallsDoc.Parse(Embedded(Root + file), problems, current: true);
                var found = string.Join(",", problems.Select(p => p.Split(new[] { ": " }, StringSplitOptions.None)[1]));
                var keys = problems.Count > 0 ? "" : string.Join(",", doc.Sections.SelectMany(s => s.Entries)
                    .Select(e => e.Kind.ToString().ToLowerInvariant() + "=" + e.Key));
                var rule = row[1] == "accept" ? "" : rules.First(r => file.StartsWith("bad-" + r.Item1, StringComparison.Ordinal)).Item2;
                if (found != rule || keys != row[3]) wrong.Add(file + ": " + (problems.Count == 0 ? keys : string.Join(" & ", problems)));
                else if (row[1] == "accept" && string.Join(",", doc.Sections.SelectMany(CallsDoc.Parts)) != parts[file])
                    wrong.Add(file + ": parts " + string.Join(",", doc.Sections.SelectMany(CallsDoc.Parts)));
            }
            Check.That(wrong.Count == 0, string.Join(" | ", wrong));
            return rows.Count + " fixtures, " + Rules() + " changed ones, " + Compared() + " comparisons";
        }

        private static string Fixture2(string name) => Embedded("fixtures/calls/v2/" + name + ".md");

        // A good fixture with one text changed, and the rules that then fail ("" for none).
        private static int Rules()
        {
            const string Needs = "- needs: players.control, world.spawn";
            const string Find = "-> test.thing.item[] | nil, string?";
            var cases = new (string File, string From, string To, string Rules)[]
            {
                ("good-needs-two", Needs, "- needs: world.spawn, players.control", "needs"),
                ("good-needs-two", Needs, "- needs: players.control,world.spawn", "needs"),
                ("good-needs-two", Needs, "- needs: players.control,  world.spawn", "needs"),
                ("good-needs-two", Needs, "- needs:  players.control, world.spawn", "needs"),
                ("good-needs-two", Needs, "- needs: players.control world.spawn", "needs"),
                ("good-needs-two", Needs, "- needs: world.spawn, world.spawn", "needs"),
                ("good-class-core", "- since: 1.0.0\n\nA player.", "- since: 1.0.1\n\nA player.", "since"),
                ("good-class-core", "- since: 1.0.0\n\nA player.", "- since: 1.2.0\n\nA player.", "since"),
                ("good-class-core", "Format: 2", "Format: 02", ""),
                ("good-class-core", "Format: 2\n\n", "\nFormat: 2\n", "format"),
                ("good-class-core", "### class player", "### class color", "class,member"),
                ("good-class-core-event", "### class player", "### class my.player", "class"),
                ("good-types", Find, "-> string?[], string?", "type"),
                ("good-types", Find, "-> test.thing.item[]?, string?", "type"),
                ("good-types", Find, "-> test.thing.item[][], string?", ""),
                ("good-types", Find, "-> nil | test.thing.door, string?", "type"),
                ("good-types", Find, "-> test.thing.door | string | nil, string?", ""),
                ("good-types", Find, "-> player | nil, string?", "type"),
                ("good-types", Find, "-> mapoverlay.things.thing?, string?", "type"),
                ("good-types", Find, "-> {a?: integer}, string?", "type"),
                ("good-types", Find, "-> {a?: number, b: number}, string?", ""),
                ("good-types", Find, "-> {a?: number, b number}, string?", "type"),
                ("good-types", Find, "-> function(a?: number, b: number), string?", "type"),
                ("good-types", Find, "-> {...: any}, string?", "type"),
                ("good-types", Find, "-> {a: number} {b: number}, string?", "type"),
                ("good-types", Find, "-> {a: {b?: function(...: any)}, c: \"Two words_1-2\"}[], string?", ""),
                ("good-types", Find, "-> function() -> number, string?", "type"),
                ("good-types", Find, "-> part, string?", "type"),
                ("good-types", Find, "-> names<Red>, string?", "type"),
                ("good-types", "function(item: test.thing.item)", "function(item: test.thing.items)", "type"),
            };
            foreach (var (file, from, to, rules) in cases)
            {
                var problems = new List<string>();
                CallsDoc.Parse(Swap(Fixture2(file), from, to), problems, current: true);
                Check.Equal(rules, string.Join(",", problems.Select(p => p.Split(new[] { ": " }, StringSplitOptions.None)[1])),
                    file + " with " + to + ": " + string.Join(" | ", problems));
            }

            var ignored = new List<string>();
            var old = CallsDoc.Parse(Swap(Fixture2("bad-format-old"), "-> boolean", "-> integer"), ignored);
            Check.That(ignored.Count == 0 && old.Format == 1, "the last release's file: " + string.Join(" | ", ignored));
            var refused = new List<string>();
            CallsDoc.Parse(Swap(Fixture2("bad-format-old"), "- since: 1.2.0\n", "- since: 1.2.0\n- set: host\n"), refused);
            Check.That(refused.Count > 0 && refused[0].Contains(": list-line: "), "a set line in the old format");

            var members = new List<string>();
            var doc = CallsDoc.Parse(Fixture2("good-value-member"), members, current: true);
            Check.Equal("-,task,-,position", string.Join(",", doc.Sections[0].Entries.Select(e => e.Class ?? "-")), "what each stands on");
            return cases.Length;
        }

        // The lines of the second format, each changed and compared.
        private static int Compared()
        {
            const string Color = "- set: modded-only\n- needs: test.paint\n- cheats: on\n";
            var cases = new (string From, string To, string Want)[]
            {
                (Color, "- set: everyone\n- needs: test.paint\n- cheats: on\n", "Added set everyone"),
                (Color, "- set: host\n- needs: test.paint\n- cheats: on\n", "Changed set modded-only became host"),
                (Color, "- needs: test.paint\n", "Changed it can't be set any more; Added works without cheats"),
                (Color, "- set: modded-only\n- cheats: on\n", "Added needs nothing any more"),
                (Color, "- set: modded-only\n- needs: test.paint, test.thing\n- cheats: on\n", "Changed needs test.paint, test.thing"),
                (Color, "- set: modded-only\n- needs: test.paint\n", "Added works without cheats"),
            };
            var good = Fixture2("good-field-needs");
            var problems = new List<string>();
            string Said(string was, string now) => string.Join("; ", CallsCompare
                .Diff(CallsDoc.Parse(was, problems, current: true), CallsDoc.Parse(now, problems, current: true))
                .Select(d => d.Kind + " " + d.What));
            foreach (var (from, to, want) in cases) Check.Equal(want, Said(good, Swap(good, from, to)), to);
            Check.Equal("Added it can be set; Changed needs cheats", Said(Swap(good, Color, "- needs: test.paint\n"), good), "made settable");
            string Asking(string permissions) => Swap(good, Color, "- set: modded-only\n- needs: " + permissions + "\n- cheats: on\n");
            Check.Equal("Added needs test.thing", Said(Asking("test.paint, test.thing"), Asking("test.thing")), "one permission fewer");
            Check.That(problems.Count == 0, string.Join(" | ", problems));
            return cases.Length + 2;
        }

        private static string Swap(string text, string from, string to)
        {
            int at = text.IndexOf(from, StringComparison.Ordinal);
            Check.That(at >= 0 && text.IndexOf(from, at + 1, StringComparison.Ordinal) < 0, "not there once: " + from);
            return text.Substring(0, at) + to + text.Substring(at + from.Length);
        }

        private static int Judging(string good)
        {
            const string Count = "### test.thing.count() -> number\n- since: 1.0.0\n- works for: host\n- needs: test.thing\n\nHow many pokes there were.\n\n";
            const string Extra = "### test.thing.reset()\n- since: {since}\n- works for: host\n- needs: test.thing\n\nForgets the pokes.\n\n";
            const string Poke = "test.thing.poke", CountKey = "test.thing.count";
            good = good.Replace("\r", "");

            var module = CallsCheck.Module(CallsDoc.Parse(good, new List<string>()), "test.thing", 1, "test.thing",
                new[] { "poke", "count" }, new[] { "poked" });
            Check.That(module.Count == 2 && module.Any(w => w.StartsWith("a module has no fields", StringComparison.Ordinal)),
                "the module check: " + string.Join(" | ", module));

            // What changes, the key, whether the changelog lists it, and pass (+) or fail (-) for each step.
            var cases = new (string What, Func<string, string> Old, Func<string, string, string> Now, string Key, bool Listed, string Want)[]
            {
                ("none", null, null, null, false, "++++"),
                ("new entry", null, (t, c) => Swap(t, Count, Count + Extra.Replace("{since}", c)), "test.thing.reset", false, "-+++"),
                ("new entry, since wrong", null, (t, c) => Swap(t, Count, Count + Extra.Replace("{since}", "0.9.0")), "test.thing.reset", false, "----"),
                ("entry removed", null, (t, c) => Swap(t, Count, ""), CountKey, false, "----"),
                ("entry removed, listed", null, (t, c) => Swap(t, Count, ""), CountKey, true, "-++-"),
                ("argument renamed", null, (t, c) => Swap(t, "strength?: number", "force?: number"), Poke, true, "-++-"),
                ("new optional argument", null, (t, c) => Swap(t, "why?: string)}) ->", "why?: string)}, extra?: number) ->"), Poke, false, "-+++"),
                ("new optional key", null, (t, c) => Swap(t, "{reason?: string, ", "{reason?: string, loud?: boolean, "), Poke, false, "-+++"),
                ("key removed", null, (t, c) => Swap(t, "{reason?: string, ", "{"), Poke, true, "-++-"),
                ("everyone to modded-only", null, (t, c) => Swap(t, "- works for: everyone\n- needs: test.thing\n\nPokes",
                    "- works for: modded-only\n- needs: test.thing\n\nPokes"), Poke, true, "-++-"),
                ("host to everyone", null, (t, c) => Swap(t, Count, Count.Replace("works for: host", "works for: everyone")), CountKey, false, "-+++"),
                ("needs added", t => Swap(t, Count, Count.Replace("- needs: test.thing\n", "")), null, CountKey, true, "-++-"),
                ("description changed", null, (t, c) => Swap(t, "How many pokes there were.", "The pokes so far."), null, false, "++++"),
            };
            var steps = new[] { ("1.0.0", "1.0.1"), ("1.0.0", "1.1.0"), ("1.3.0", "2.0.0"), ("2.0.0", "2.1.0") };

            int judged = 0;
            foreach (var row in cases)
                for (int i = 0; i < steps.Length; i++)
                {
                    var (before, after) = steps[i];
                    string at = row.What + ", " + before + " to " + after;
                    var oldText = Swap(good, "Test Mod 1.0.0", "Test Mod " + before);
                    var newText = Swap(good, "Test Mod 1.0.0", "Test Mod " + after);
                    if (row.Old != null) oldText = row.Old(oldText);
                    if (row.Now != null) newText = row.Now(newText, after);
                    var problems = new List<string>();
                    var changelog = "## " + after + " (unreleased)\n\n" + CallsCompare.ChangelogHeading + "\n\n" +
                        (row.Listed ? "- `" + row.Key + "` changed.\n" : "- Nothing named.\n");
                    var verdict = CallsCompare.Judge(CallsDoc.Parse(oldText, problems), CallsDoc.Parse(newText, problems), FreezeMajor, changelog);
                    Check.That(problems.Count == 0, at + ": " + string.Join(" | ", problems));
                    bool pass = row.Want[i] == '+';
                    Check.That((verdict.Failures.Count == 0) == pass,
                        at + ": wanted " + (pass ? "no failure, got " + string.Join(" | ", verdict.Failures) : "a failure"));
                    if (pass && row.Key != null) Check.That(verdict.Report.Contains(row.Key), at + ": not reported: " + verdict.Report);
                    judged++;
                }
            return judged;
        }
    }
}
