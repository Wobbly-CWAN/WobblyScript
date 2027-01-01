using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>
    /// The 1.2 script-call fixtures the website's reader is built against, and the released packs of 1.0 and 1.1. Only
    /// the offline suite has the embedded files, so the self-test leaves this file out.
    /// </summary>
    internal static partial class GateCases
    {
        private const string Fixtures12Root = "fixtures/calls/v2/";

        private const string OldPacksRoot = "fixtures/old-packs/";

        // One release's packs, as they were published: its folders under fixtures/old-packs.
        private static PackDir[] ReleasedPacks(string tag)
        {
            var assembly = typeof(Rig).Assembly;
            var root = OldPacksRoot + tag + "/";
            return assembly.GetManifestResourceNames().Where(n => n.Replace('\\', '/').StartsWith(root, StringComparison.Ordinal))
                .GroupBy(n => n.Replace('\\', '/').Substring(root.Length).Split('/')[0])
                .Select(pack => new PackDir
                {
                    Id = pack.Key,
                    Folder = pack.Key,
                    Memory = pack.ToDictionary(n => n.Replace('\\', '/').Substring(root.Length + pack.Key.Length + 1), n =>
                    {
                        using (var stream = assembly.GetManifestResourceStream(n))
                        using (var bytes = new MemoryStream())
                        {
                            stream.CopyTo(bytes);
                            return bytes.ToArray();
                        }
                    }, StringComparer.Ordinal),
                }).ToArray();
        }

        static partial void Fixtures12(List<GateCase> list)
        {
            Add(list, "OP1", () =>
            {
                var seen = new List<string>();
                foreach (var tag in new[] { "v1.0.0", "v1.1.1" })
                {
                    var rig = new Rig();
                    var registry = new PackRegistry(rig.Host, new MemorySource(tag, ReleasedPacks(tag)));
                    registry.Scan();
                    foreach (var info in registry.Packs)
                    {
                        var json = System.Text.Encoding.UTF8.GetString(info.Dir.Memory[PackManifest.FileName]);
                        var version = Regex.Match(json, "\"wobblyscript\": *\"([0-9.]+)\"").Groups[1].Value;
                        Check.Equal(PackState.Refused, info.State, tag + " " + info.Id);
                        Check.Equal(TooOld(version), info.Reason, tag + " " + info.Id);
                        Check.That(rig.S.StartPack(info, Side.Server, SessionKind.Offline) == null && rig.S.Get(info.Id) == null,
                            tag + " " + info.Id + " was compiled");
                        Check.Equal(1, rig.Host.LogCount("[" + info.Id + "] refused: " + info.Reason + ". Authors: what changed is at " + Limits.ChangesUrl), "log " + info.Id);
                        seen.Add(tag + "/" + info.Id);
                    }
                }
                Check.Equal("v1.0.0/tag v1.1.1/checkpoint-dash v1.1.1/king-of-the-hill v1.1.1/prop-storm v1.1.1/tag v1.1.1/votekick",
                    string.Join(" ", seen), "packs");
                return seen.Count + " released packs refused";
            });

            // A released pack whose manifest was raised to 1.2 without the code.
            Add(list, "OS8", () =>
            {
                var rig = new Rig();
                var tag = ReleasedPacks("v1.1.1").Single(p => p.Id == "tag");
                var json = System.Text.Encoding.UTF8.GetString(tag.Memory[PackManifest.FileName]);
                tag.Memory[PackManifest.FileName] = System.Text.Encoding.UTF8.GetBytes(
                    Regex.Replace(json, "\"wobblyscript\": *\"[0-9.]+\"", "\"wobblyscript\": \"1.2\""));
                Check.That(rig.Start(tag) == null && rig.Last.State == PackState.Refused, "it loaded: " + rig.Last.Reason);
                Check.That(rig.Last.Reason.Contains("since 1.2"), rig.Last.Reason);
                return rig.Last.Reason;
            });

            Add(list, "FX1", () =>
            {
                var files = Fixtures12Files().Where(n => n != "SHA256SUMS").ToList();
                var sums = System.Text.Encoding.UTF8.GetString(Fixture12("SHA256SUMS"))
                    .Split('\n').Where(l => l.Length > 0).ToList();
                var named = sums.Select(l => l.Substring(66)).ToList();
                var without = files.Except(named).ToList();
                Check.That(without.Count == 0, "without a sum: " + string.Join(", ", without));
                var gone = named.Except(files).ToList();
                Check.That(gone.Count == 0, "a sum without its file: " + string.Join(", ", gone));
                Check.Equal(files.Count, sums.Count, "a sum per file");
                using (var sha = SHA256.Create())
                    foreach (var line in sums)
                    {
                        var name = line.Substring(66);
                        var bytes = Fixture12(name);
                        Check.That(!bytes.Contains((byte)'\r'), name + " has a carriage return");
                        var hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                        Check.Equal(line.Substring(0, 64), hash, name + " doesn't match its sum");
                    }
                return files.Count + " files match their sums";
            });
            Add(list, "FX2", () =>
            {
                var rows = System.Text.Encoding.UTF8.GetString(Fixture12("expect.tsv"))
                    .Split('\n').Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                Check.Equal("file,gate,site,entries", string.Join(",", rows[0]), "the columns");
                rows.RemoveAt(0);
                var listed = rows.Select(r => r[0]).ToList();
                var files = Fixtures12Files().Where(n => n.EndsWith(".md", StringComparison.Ordinal)).ToList();
                Check.That(listed.Count == listed.Distinct().Count(), "expect.tsv names a file twice");
                Check.That(files.Count == listed.Count && !files.Except(listed).Any(), "expect.tsv and the fixtures differ");
                foreach (var row in rows)
                    Check.That(row.Length == 4 && (row[1] == "accept" || row[1] == "reject") &&
                        (row[2] == "accept" || row[2] == "reject"), row[0] + ": gate and site are accept or reject");
                Check.Equal(21, files.Count(n => n.StartsWith("good-", StringComparison.Ordinal)), "good fixtures");
                Check.Equal(39, files.Count(n => n.StartsWith("bad-", StringComparison.Ordinal)), "bad fixtures");
                return rows.Count + " rows";
            });
            Add(list, "FX3", () =>
            {
                var files = Fixtures12Files().Where(n => n.EndsWith(".md", StringComparison.Ordinal)).ToList();
                foreach (var name in files)
                {
                    var lines = System.Text.Encoding.UTF8.GetString(Fixture12(name)).Split('\n');
                    if (name == "bad-format-missing.md" || name == "bad-format-old.md")
                        Check.That(!lines.Any(l => l.StartsWith("format", StringComparison.OrdinalIgnoreCase)),
                            name + " has a format line");
                    else
                    {
                        var third = name == "bad-format-other.md" ? "Format: 3"
                            : name == "bad-format-no-colon.md" ? "Format 2"
                            : name == "bad-format-case.md" ? "format: 2"
                            : name == "bad-format-late.md" ? "What Test Mod offers." : "Format: 2";
                        Check.Equal(third, lines.Length > 2 ? lines[2] : "", name + ": line 3");
                        if (name == "bad-format-late.md") Check.Equal("Format: 2", lines[4], name + ": line 5");
                    }
                }
                return files.Count + " files state their format";
            });
            Add(list, "FX4", () =>
            {
                var rows = System.Text.Encoding.UTF8.GetString(Fixture12("old-names.tsv"))
                    .Split('\n').Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                Check.Equal("old,new", string.Join(",", rows[0]), "the columns");
                rows.RemoveAt(0);
                foreach (var row in rows)
                    Check.That(row.Length == 2 && row[0].Length > 0 && row[1].Length > 0,
                        string.Join(" ", row) + ": an old name, a tab and the new form");
                var twice = rows.GroupBy(r => r[0]).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Check.That(twice.Count == 0, "old names twice: " + string.Join(", ", twice));
                return rows.Count + " old names";
            });
            Add(list, "FX5", () =>
            {
                var rows = System.Text.Encoding.UTF8.GetString(Fixture12("parts.tsv"))
                    .Split('\n').Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
                Check.Equal("file,parts", string.Join(",", rows[0]), "the columns");
                rows.RemoveAt(0);
                var named = rows.Select(r => r[0]).ToList();
                var good = Fixtures12Files().Where(n => n.StartsWith("good-", StringComparison.Ordinal) &&
                    n.EndsWith(".md", StringComparison.Ordinal)).ToList();
                Check.That(named.Count == named.Distinct().Count(), "parts.tsv names a file twice");
                Check.That(good.Count == named.Count && !good.Except(named).Any(),
                    "parts.tsv and the good fixtures differ");
                var entries = System.Text.Encoding.UTF8.GetString(Fixture12("expect.tsv"))
                    .Split('\n').Where(l => l.Length > 0).Select(l => l.Split('\t'))
                    .ToDictionary(r => r[0], r => r[3].Split(','));
                var listed = 0;
                foreach (var row in rows)
                {
                    Check.Equal(2, row.Length, row[0] + ": columns");
                    foreach (var part in row[1].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var names = part.Split('.');
                        Check.That(names.Length >= 3, row[0] + ": " + part + " isn't <module>.<class>.<name>");
                        var cls = string.Join(".", names.Take(names.Length - 2)) + "." + names[names.Length - 1];
                        Check.That(entries[row[0]].Contains("field=" + part), row[0] + ": no field " + part);
                        Check.That(entries[row[0]].Contains("class=" + cls), row[0] + ": no class " + cls);
                        listed++;
                    }
                }
                Check.That(listed >= 3, "only " + listed + " parts listed");
                return rows.Count + " files, " + listed + " parts";
            });
        }

        private static List<string> Fixtures12Files() => typeof(Rig).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Fixtures12Root, StringComparison.Ordinal))
            .Select(n => n.Substring(Fixtures12Root.Length)).ToList();

        private static byte[] Fixture12(string name)
        {
            using (var stream = typeof(Rig).Assembly.GetManifestResourceStream(Fixtures12Root + name))
            using (var bytes = new MemoryStream())
            {
                Check.That(stream != null, "there is no fixture " + name);
                stream.CopyTo(bytes);
                return bytes.ToArray();
            }
        }
    }
}
