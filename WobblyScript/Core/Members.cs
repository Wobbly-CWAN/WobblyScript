using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// The strict side of the objects new in 1.1.0 (<c>area</c>, <c>object</c>) and of 1.2's libraries: a name they don't
    /// have is a script error rather than nil, and the objects' methods are called with <c>:</c>.
    /// </summary>
    internal static class Members
    {
        // elsewhere: where else the name is, or null; asked before a suggestion is made.
        // old: asked by a pack from before 1.2, which never hears what 1.2 renamed.
        public static ScriptRuntimeException Unknown(string type, DynValue index, string[] names, Func<string> elsewhere = null,
            bool old = false)
        {
            var asked = index.Type == DataType.String ? index.String : index.ToPrintString();
            var renamed = old ? null : OldNames.Text(type, asked);
            if (renamed != null) return new ScriptRuntimeException(renamed);
            var there = index.Type == DataType.String ? elsewhere?.Invoke() : null;
            if (there != null) return new ScriptRuntimeException(there);
            return new ScriptRuntimeException(type + " has no member '" + Texts.Cut(asked, Limits.TraceNameChars) + "'" +
                DidYouMean(asked, names));
        }

        /// <summary>", did you mean 'x'?" with the name that was probably meant, or nothing.</summary>
        internal static string DidYouMean(string asked, IEnumerable<string> names)
        {
            string near = null;
            int best = 3;       // a suggestion is at most two edits away; the first of equals wins
            if (asked.Length <= Limits.TraceNameChars)
                foreach (var name in names)
                {
                    int edits = Edits(asked, name);
                    // Sharing no letter it is no suggestion: color.red.a would be sent to 'b'.
                    if (edits >= best || asked.IndexOfAny(name.ToCharArray()) < 0) continue;
                    best = edits;
                    near = name;
                }
            return near == null ? "" : ", did you mean '" + near + "'?";
        }

        /// <summary>Why this member can't be set: it is one of the object's, or one it doesn't have at all.</summary>
        public static ScriptRuntimeException Set(string type, DynValue index, string[] names) =>
            index.Type == DataType.String && Array.IndexOf(names, index.String) >= 0
                ? new ScriptRuntimeException(type + "." + index.String + " can't be set")
                : Unknown(type, index, names);

        /// <summary>Refuses a call without <paramref name="self"/> first; the example is the call as written, like <c>box:contains(p)</c>.</summary>
        public static void Colon(CallbackArguments a, object self, string example)
        {
            if (a.Count == 0 || !ReferenceEquals(a[0].UserData?.Object, self))
                throw new ScriptRuntimeException("call it with ':' like " + example);
        }

        private static int Edits(string a, string b)
        {
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int above = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int here = Math.Min(Math.Min(row[j], row[j - 1]) + 1, above + (a[i - 1] == b[j - 1] ? 0 : 1));
                    above = row[j];
                    row[j] = here;
                }
            }
            return row[b.Length];
        }
    }
}
