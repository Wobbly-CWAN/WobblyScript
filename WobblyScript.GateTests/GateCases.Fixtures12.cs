using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace WobblyScript.GateTests
{
    /// <summary>
    /// The 1.2 script-call fixtures the website's reader is built against. Only the offline suite has the embedded
    /// files, so the self-test leaves this file out.
    /// </summary>
    internal static partial class GateCases
    {
        private const string Fixtures12Root = "fixtures/calls/v2/";

        static partial void Fixtures12(List<GateCase> list)
        {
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
                Check.Equal(11, files.Count(n => n.StartsWith("good-", StringComparison.Ordinal)), "good fixtures");
                Check.Equal(19, files.Count(n => n.StartsWith("bad-", StringComparison.Ordinal)), "bad fixtures");
                return rows.Count + " rows";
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
