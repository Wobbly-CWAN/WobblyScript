namespace WobblyScript.Core
{
    internal enum LuaTokenKind { Word, Sign, Text }

    /// <summary>A word (numbers too), a sign, or a string with its quotes or brackets.</summary>
    internal struct LuaToken
    {
        public LuaTokenKind Kind;
        public int Start, Length, Line;

        public bool Is(string source, string text) =>
            text.Length == Length && string.CompareOrdinal(source, Start, text, 0, Length) == 0;
    }

    /// <summary>A walk over Lua source that leaves out white space and comments. It takes any text and never recurses.</summary>
    internal struct LuaTokens
    {
        private readonly string source;
        private int i, line;

        public LuaTokens(string source)
        {
            this.source = source;
            i = 0;
            line = 1;
            if (source.Length > 0 && source[0] == '\uFEFF') i = 1;
            // The compiler skips a "#!" line, whose quotes would otherwise open a string.
            if (string.CompareOrdinal(source, i, "#!", 0, 2) == 0)
                while (i < source.Length && source[i] != '\n') i++;
        }

        public bool Next(out LuaToken token)
        {
            int n = source.Length;
            while (i < n)
            {
                char c = source[i];
                if (c == '\n') { line++; i++; continue; }
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (c == '-' && i + 1 < n && source[i + 1] == '-')
                {
                    i += 2;
                    int comment = PreScan.LongOpen(source, i);
                    if (comment >= 0) i = PreScan.SkipLong(source, i + comment + 2, comment, ref line);
                    else while (i < n && source[i] != '\n') i++;
                    continue;
                }

                token = new LuaToken { Kind = LuaTokenKind.Sign, Start = i, Line = line };
                int level = PreScan.LongOpen(source, i);
                if (level >= 0)
                {
                    token.Kind = LuaTokenKind.Text;
                    i = PreScan.SkipLong(source, i + level + 2, level, ref line);
                }
                else if (c == '"' || c == '\'')
                {
                    token.Kind = LuaTokenKind.Text;
                    i++;
                    while (i < n && source[i] != c)
                    {
                        if (source[i] == '\\' && i + 1 < n) i++;
                        if (source[i] == '\n') line++;
                        i++;
                    }
                    i++;
                }
                else if (char.IsLetterOrDigit(c) || c == '_')
                {
                    token.Kind = LuaTokenKind.Word;
                    while (i < n && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                }
                else
                {
                    // ".." and "::" are signs of their own: what follows them is not a member.
                    i++;
                    if (c == '.' || c == ':')
                        while (i < n && source[i] == c) i++;
                }
                if (i > n) i = n;   // a string left open
                token.Length = i - token.Start;
                return true;
            }
            token = default;
            return false;
        }
    }
}
