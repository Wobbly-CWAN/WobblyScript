namespace WobblyScript.Core
{
    /// <summary>What to say about a name that 1.2 took away or never had but that people try.</summary>
    internal static class OldNames
    {
        internal struct Row
        {
            public readonly string Where, Old, Text;

            public Row(string where, string old, string text)
            {
                Where = where;
                Old = old;
                Text = text;
            }
        }

        internal static readonly Row[] Rows =
        {
            new Row("color", "grey", "color has no member 'grey', use color.gray"),
            new Row("color", "rgba", "color.rgba isn't there yet, use color.rgb(r, g, b)"),
        };

        /// <returns>The text for this name there, or null.</returns>
        public static string Text(string where, string old)
        {
            foreach (var row in Rows)
                if (row.Where == where && row.Old == old) return row.Text;
            return null;
        }
    }
}
