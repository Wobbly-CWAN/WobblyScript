namespace WobblyScript.Core
{
    /// <summary>
    /// One pass over the source that refuses deep nesting before MoonSharp's recursive parser sees it, which would
    /// overflow the stack and kill the process.
    /// </summary>
    internal static class PreScan
    {
        /// <returns>null, or "file:line: nested deeper than 200".</returns>
        public static string Check(string source, string file)
        {
            int depth = 0, line = 1, i = 0, n = source.Length;
            var elseif = new bool[Limits.MaxNesting + 2];

            while (i < n)
            {
                char c = source[i];
                if (c == '\n') { line++; i++; continue; }

                if (c == '-' && i + 1 < n && source[i + 1] == '-')
                {
                    i += 2;
                    int level = LongOpen(source, i);
                    if (level >= 0) i = SkipLong(source, i + level + 2, level, ref line);
                    else while (i < n && source[i] != '\n') i++;
                    continue;
                }

                if (c == '"' || c == '\'')
                {
                    i++;
                    while (i < n && source[i] != c)
                    {
                        if (source[i] == '\\' && i + 1 < n) i++;
                        if (source[i] == '\n') line++;
                        i++;
                    }
                    i++;
                    continue;
                }

                if (c == '[')
                {
                    int level = LongOpen(source, i);
                    if (level >= 0) { i = SkipLong(source, i + level + 2, level, ref line); continue; }
                }

                int push = 0;
                if (c == '(' || c == '[' || c == '{') { push = 1; i++; }
                else if (c == ')' || c == ']' || c == '}') { push = -1; i++; }
                else if (char.IsLetterOrDigit(c) || c == '_')
                {
                    int start = i;
                    while (i < n && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                    int len = i - start;
                    if (Is(source, start, len, "function") || Is(source, start, len, "do") || Is(source, start, len, "repeat"))
                        push = 1;
                    else if (Is(source, start, len, "then"))
                    {
                        if (elseif[depth]) elseif[depth] = false;
                        else push = 1;
                    }
                    else if (Is(source, start, len, "elseif")) elseif[depth] = true;
                    else if (Is(source, start, len, "end") || Is(source, start, len, "until")) push = -1;
                }
                else { i++; continue; }

                if (push > 0)
                {
                    if (++depth > Limits.MaxNesting) return file + ":" + line + ": nested deeper than " + Limits.MaxNesting;
                    elseif[depth] = false;
                }
                else if (push < 0 && depth > 0) depth--;   // unbalanced closers are the compiler's to report
            }
            return null;
        }

        private static bool Is(string s, int start, int len, string word) =>
            len == word.Length && string.CompareOrdinal(s, start, word, 0, len) == 0;

        // The level of a long bracket opening at i ("[[" is 0, "[==[" is 2), or -1.
        internal static int LongOpen(string s, int i)
        {
            if (i >= s.Length || s[i] != '[') return -1;
            int j = i + 1;
            while (j < s.Length && s[j] == '=') j++;
            return j < s.Length && s[j] == '[' ? j - i - 1 : -1;
        }

        // Returns the index after the matching "]=*]", or the end.
        internal static int SkipLong(string s, int i, int level, ref int line)
        {
            while (i < s.Length)
            {
                if (s[i] == '\n') line++;
                if (s[i] == ']')
                {
                    int j = i + 1, eq = 0;
                    while (j < s.Length && s[j] == '=') { j++; eq++; }
                    if (eq == level && j < s.Length && s[j] == ']') return j + 1;
                }
                i++;
            }
            return i;
        }
    }
}
