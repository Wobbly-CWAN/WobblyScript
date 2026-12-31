using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace WobblyScript.Core
{
    /// <summary>
    /// A pack's saved data in one world, as the text of its file:
    /// <code>
    /// wobblyscript storage 1
    /// pack town
    /// salt 32 hex digits
    /// world
    /// "best_score" tab 42
    /// person {"ids":["steam:..."],"day":"2026-12-31"}
    /// "coins" tab 100
    /// end 2
    /// </code>
    /// </summary>
    internal static class StorageText
    {
        private const string Magic = "wobblyscript storage ", World = "world", Person = "person ", End = "end ";

        /// <summary>Quick, without parsing values: the version, the header lines and the last line.</summary>
        public static StorageVerdict Check(string text)
        {
            if (!text.StartsWith(Magic, StringComparison.Ordinal)) return StorageVerdict.Damaged;
            int at = 0;
            var version = Line(text, ref at).Substring(Magic.Length);
            if (!Digits(version) || version.TrimStart('0').Length == 0) return StorageVerdict.Damaged;
            // Before all else: a newer file may look like anything below, and it's never to be replaced.
            if (version.TrimStart('0') != "1") return StorageVerdict.Newer;

            // We write NUL as \u0000: a raw one is what a power cut leaves inside a file.
            if (text.IndexOf('\0') >= 0) return StorageVerdict.Damaged;
            int end = EndLine(text);
            if (end < 0) return StorageVerdict.Damaged;
            if (!Line(text, ref at).StartsWith("pack ", StringComparison.Ordinal)) return StorageVerdict.Damaged;
            var salt = Line(text, ref at);
            if (salt.Length != 37 || !salt.StartsWith("salt ", StringComparison.Ordinal) || !salt.Skip(5).All(Uri.IsHexDigit))
                return StorageVerdict.Damaged;
            // Whatever is above the first block would belong to nobody.
            if (at == end) return StorageVerdict.Good;
            var first = Line(text, ref at);
            return first == World || first.StartsWith(Person, StringComparison.Ordinal) ? StorageVerdict.Good : StorageVerdict.Damaged;
        }

        /// <summary>Reads a text that <see cref="Check"/> called good. <c>Foreign</c> when it is another pack's.</summary>
        public static StoredPack Read(string text, string pack)
        {
            int at = 0, end = EndLine(text);
            Line(text, ref at);
            var p = new StoredPack { Pack = Line(text, ref at).Substring(5), Salt = Line(text, ref at).Substring(5) };
            p.Foreign = p.Pack != pack;

            Block block = null;
            bool world = false;
            int from = at, blocks = 0;
            while (at < end)
            {
                int start = at;
                var line = Line(text, ref at);
                bool isWorld = line == World && !world;
                if (isWorld || line.StartsWith(Person, StringComparison.Ordinal))
                {
                    Close(block, text, from, start);
                    from = start;
                    blocks++;
                    if (isWorld)
                    {
                        world = true;
                        block = p.World;
                    }
                    else
                    {
                        p.People.Add(block = new Block());
                        ReadPerson(block, line.Substring(Person.Length));
                    }
                }
                else if (!ReadValue(block, line)) block.Unreadable = true;
            }
            Close(block, text, from, end);

            var count = text.Substring(end + End.Length).TrimEnd('\r', '\n');
            p.WrongCount = !int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n != blocks;
            return p;
        }

        /// <summary>The file: the header, one string per block and the end line.</summary>
        public static List<string> Pieces(StoredPack p)
        {
            var pieces = new List<string> { Magic + "1\npack " + p.Pack + "\nsalt " + p.Salt + "\n" };
            foreach (var block in new[] { p.World }.Concat(p.People))
                if (block.Written)
                    pieces.Add(block.Text ?? (block.Text = Write(block, block == p.World)));
            pieces.Add(End + (pieces.Count - 1).ToString(CultureInfo.InvariantCulture) + "\n");
            return pieces;
        }

        private static string Write(Block block, bool world)
        {
            var b = new StringBuilder();
            if (world) b.Append(World);
            else
            {
                b.Append(Person).Append("{\"ids\":[");
                for (int i = 0; i < block.Ids.Count; i++)
                {
                    if (i > 0) b.Append(',');
                    SavedValue.Quote(b, block.Ids[i]);
                }
                b.Append("],\"day\":");
                SavedValue.Quote(b, block.Day);
                b.Append('}');
            }
            b.Append('\n');
            foreach (var pair in block.Values)
            {
                SavedValue.Quote(b, pair.Key);
                b.Append('\t').Append(pair.Value).Append('\n');
            }
            return b.ToString();
        }

        // An unreadable block keeps its text and gives out no values, not even those of its good lines.
        private static void Close(Block block, string text, int from, int to)
        {
            if (block == null) return;
            block.Text = text.Substring(from, to - from);
            if (!block.Unreadable) return;
            block.Values.Clear();
            block.Chars = 0;
        }

        private static void ReadPerson(Block block, string json)
        {
            try
            {
                var header = (Dictionary<string, object>)MiniJson.Parse(json);
                var ids = ((List<object>)header["ids"]).Cast<string>().ToList();
                block.Day = (string)header["day"] ?? throw new InvalidDataException("no day");
                block.Ids.AddRange(ids);
            }
            catch (Exception) { block.Unreadable = true; }      // the lines stay as they are
        }

        /// <returns>False for a line that isn't a key, a tab and a value, or has a key the block already has.</returns>
        private static bool ReadValue(Block block, string line)
        {
            int tab = line.IndexOf('\t');
            if (tab < 0) return false;
            string key;
            try { key = MiniJson.Parse(line.Substring(0, tab)) as string; }
            catch (Exception) { return false; }
            var value = line.Substring(tab + 1);
            if (key == null || block.Values.ContainsKey(key) || !SavedValue.Good(value)) return false;
            block.Values.Add(key, value);
            block.Chars += key.Length + value.Length;
            return true;
        }

        /// <returns>The line that starts at <paramref name="at"/>, without its line break; moves to the next one.</returns>
        private static string Line(string text, ref int at)
        {
            int from = at, to = text.IndexOf('\n', from);
            if (to < 0) to = text.Length;
            at = Math.Min(to + 1, text.Length);
            if (to > from && text[to - 1] == '\r') to--;
            return text.Substring(from, to - from);
        }

        /// <returns>Where the last line starts when it is "end &lt;digits&gt;" with its line break, else -1.</returns>
        private static int EndLine(string text)
        {
            if (text.Length < 2 || text[text.Length - 1] != '\n') return -1;
            int start = text.LastIndexOf('\n', text.Length - 2) + 1, at = start;
            var line = Line(text, ref at);
            return start > 0 && line.StartsWith(End, StringComparison.Ordinal) && Digits(line.Substring(End.Length)) ? start : -1;
        }

        private static bool Digits(string s) => s.Length > 0 && s.All(c => c >= '0' && c <= '9');
    }

    internal sealed class StoredPack
    {
        public string Pack, Salt;
        /// <summary>The file names another pack: nothing of it is used, and it isn't written.</summary>
        public bool Foreign;
        /// <summary>The number after "end" isn't the number of blocks.</summary>
        public bool WrongCount;
        public readonly Block World = new Block();
        public readonly List<Block> People = new List<Block>();
    }

    /// <summary>The values of the world, or of one person.</summary>
    internal sealed class Block
    {
        /// <summary>People only: their accounts, and "pc:" marks of host PCs.</summary>
        public readonly List<string> Ids = new List<string>();
        /// <summary>People only: the day they were last there.</summary>
        public string Day;
        /// <summary>Key to JSON.</summary>
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Of the keys and values.</summary>
        public int Chars;
        /// <summary>As in the file; null after a change, and made again by <see cref="StorageText.Pieces"/>.</summary>
        public string Text;
        /// <summary><see cref="Text"/> is written back exactly as it was.</summary>
        public bool Unreadable;
        /// <summary>A block without values isn't written: visiting a world leaves no trace.</summary>
        public bool Written => Unreadable || Values.Count > 0;
    }
}
