using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScriptCalls;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // OLDN1 and ED1: the two files in docs/ that are made from the code and the page, and their writer. Not named
    // GateCases*, so that the in-game self-test, which has no docs, doesn't compile it.
    internal static partial class GateCases
    {
        private const string OldNamesPath = "docs/old-names.tsv", EditorPath = "docs/script-calls.lua";

        private static List<CallsEntry> BaselineEntries() =>
            Calls("baseline/script-calls.md").Sections.SelectMany(s => s.Entries).ToList();

        /// <summary>A key of the last release's page the way OldNames.Rows has it: an event is a name of events.on.</summary>
        private static (string Where, string Old) Spelling(CallsEntry entry)
        {
            if (entry.Kind == CallKind.Event) return ("events.on", entry.Key.Substring("event ".Length));
            return Split(entry.Key.Replace(':', '.'));
        }

        private static string OldNamesFile()
        {
            var was = BaselineEntries().ToDictionary(Spelling, e => e.Key);
            var lines = OldNames.Rows.Where(r => r.New != null).Select(r =>
            {
                Check.That(was.TryGetValue((r.Where, r.Old), out var key), r.Where + " " + r.Old + ": has a new form, and 1.1.0 had no entry");
                return key + "\t" + r.New + "\n";
            });
            return "old\tnew\n" + string.Concat(lines);
        }

        private static string EditorFile() => CallsStub.Write(Calls("docs/script-calls.md"));

        /// <summary>--write-docs: writes both files into the repository the program was built in.</summary>
        internal static void WriteDocs()
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "docs", "script-calls.md"))) root = root.Parent;
            Check.That(root != null, "no docs/script-calls.md above " + AppContext.BaseDirectory);
            foreach (var (path, text) in new[] { (OldNamesPath, OldNamesFile()), (EditorPath, EditorFile()) })
                File.WriteAllText(Path.Combine(root.FullName, path), text);
        }

        private static void Same(string path, string made)
        {
            var written = Embedded(path).Replace("\r", "").Split('\n');
            var lines = made.Split('\n');
            int line = 0;
            while (line < written.Length && line < lines.Length && written[line] == lines[line]) line++;
            Check.That(line == written.Length && line == lines.Length,
                path + " differs from line " + (line + 1) + " on: run GateTests --write-docs");
        }

        private static void GeneratedFiles(List<GateCase> list)
        {
            Add(list, "OLDN1", () =>
            {
                var was = new HashSet<(string, string)>(BaselineEntries().Select(Spelling));
                var without = OldNames.Rows.Where(r => r.Kind == OldNames.Kind.Gone && r.New == null && was.Contains((r.Where, r.Old)))
                    .Select(r => r.Where + " " + r.Old).ToList();
                Check.That(without.Count == 0, "gone since 1.1.0, without a new form: " + string.Join(", ", without));
                var staying = OldNames.Rows.Where(r => r.Kind != OldNames.Kind.Gone && r.New != null)
                    .Select(r => r.Where + " " + r.Old).ToList();
                Check.That(staying.Count == 0, "stays, with a new form: " + string.Join(", ", staying));
                var made = OldNamesFile();
                Same(OldNamesPath, made);
                return (made.Count(c => c == '\n') - 1) + " old names";
            });

            Add(list, "ED1", () =>
            {
                var folded = NameList().Select(n => n.Name.Split(' ')).Where(n => n[0] == "fact" && Folded(n[1]) != null)
                    .Select(n => n[1]).OrderBy(n => n, StringComparer.Ordinal);
                var declared = CallsStub.Folded.Select(f => f.Owner + "." + f.Name).OrderBy(n => n, StringComparer.Ordinal);
                Check.Equal(string.Join(" ", folded), string.Join(" ", declared), "the facts without an entry");
                var made = EditorFile();
                Same(EditorPath, made);
                return made.Count(c => c == '\n') + " lines";
            });
        }
    }
}
