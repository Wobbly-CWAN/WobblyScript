using System.Text;

namespace WobblyScript.Core
{
    /// <summary>
    /// Gives every <c>local x</c> without a value its nil. MoonSharp compiles it as "the second value of whatever is on top of
    /// the stack", which directly inside a <c>for ... in</c> loop is the table the loop runs over
    /// (https://github.com/moonsharp-devs/moonsharp/issues/263). To delete once the pinned MoonSharp has a fix: gate D6 says so.
    /// </summary>
    internal static class LocalNil
    {
        /// <summary>Ends the statement too, so that what follows can't become part of the value. Adds no line.</summary>
        private const string Value = "=nil;";

        public static string Apply(string source)
        {
            int i = 0, copied = 0, n = source.Length;
            StringBuilder text = null;
            if (i < n && source[i] == '\uFEFF') i++;
            if (i + 1 < n && source[i] == '#' && source[i + 1] == '!')
                while (i < n && source[i] != '\n') i++;

            while (i < n)
            {
                int next = SkipSpace(source, i);
                if (next != i) { i = next; continue; }
                char c = source[i];
                if (c == '"' || c == '\'')
                {
                    i++;
                    while (i < n && source[i] != c) i += source[i] == '\\' ? 2 : 1;
                    i++;
                    continue;
                }
                int level = PreScan.LongOpen(source, i);
                if (level >= 0) { int line = 0; i = PreScan.SkipLong(source, i + level + 2, level, ref line); continue; }
                int end = WordEnd(source, i);
                if (end == i) { i++; continue; }
                bool local = end - i == 5 && string.CompareOrdinal(source, i, "local", 0, 5) == 0;
                i = end;
                if (!local) continue;

                int names = Names(source, i);
                if (names < 0) continue;
                int after = SkipSpace(source, names);
                if (after < n && source[after] == '=') continue;
                if (text == null) text = new StringBuilder(n + 64);
                text.Append(source, copied, names - copied).Append(Value);
                i = copied = names;
            }
            return text == null ? source : text.Append(source, copied, n - copied).ToString();
        }

        // The end of "a, b, c" after a local, or -1 when that isn't what follows (a local function, a syntax error).
        private static int Names(string s, int i)
        {
            while (true)
            {
                int start = SkipSpace(s, i), end = WordEnd(s, start);
                if (end == start || end - start == 8 && string.CompareOrdinal(s, start, "function", 0, 8) == 0) return -1;
                int comma = SkipSpace(s, end);
                if (comma >= s.Length || s[comma] != ',') return end;
                i = comma + 1;
            }
        }

        private static int WordEnd(string s, int i)
        {
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            return i;
        }

        // Past white space and comments.
        private static int SkipSpace(string s, int i)
        {
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i])) { i++; continue; }
                if (s[i] != '-' || i + 1 >= s.Length || s[i + 1] != '-') break;
                i += 2;
                int level = PreScan.LongOpen(s, i), line = 0;
                if (level >= 0) i = PreScan.SkipLong(s, i + level + 2, level, ref line);
                else while (i < s.Length && s[i] != '\n') i++;
            }
            return i;
        }
    }
}
