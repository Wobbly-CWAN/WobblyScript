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
            int depth = 0;
            var elseif = new bool[Limits.MaxNesting + 2];
            var tokens = new LuaTokens(source);

            while (tokens.Next(out var t))
            {
                int push = 0;
                if (t.Kind == LuaTokenKind.Sign)
                {
                    char c = source[t.Start];
                    if (c == '(' || c == '[' || c == '{') push = 1;
                    else if (c == ')' || c == ']' || c == '}') push = -1;
                }
                else if (t.Kind == LuaTokenKind.Word)
                {
                    if (t.Is(source, "function") || t.Is(source, "do") || t.Is(source, "repeat")) push = 1;
                    else if (t.Is(source, "then"))
                    {
                        if (elseif[depth]) elseif[depth] = false;
                        else push = 1;
                    }
                    else if (t.Is(source, "elseif")) elseif[depth] = true;
                    else if (t.Is(source, "end") || t.Is(source, "until")) push = -1;
                }

                if (push > 0)
                {
                    if (++depth > Limits.MaxNesting) return file + ":" + t.Line + ": nested deeper than " + Limits.MaxNesting;
                    elseif[depth] = false;
                }
                else if (push < 0 && depth > 0) depth--;   // unbalanced closers are the compiler's to report
            }
            return null;
        }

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
