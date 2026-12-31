using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>A value a script saves, as one line of JSON.</summary>
    internal static class SavedValue
    {
        // A level of a Lua table is up to three in JSON (the tagged table, its pairs, one pair), and a position in the
        // deepest one is two more.
        private const int JsonDepth = 3 * Limits.StoredDepth + 2;

        /// <summary>The value as JSON on one line. Throws ScriptRuntimeException naming the key.</summary>
        /// <returns>null when it's over Limits.StoredValueChars.</returns>
        public static string Write(DynValue v, string call, string key)
        {
            var writer = new Writer { Call = call, Key = key };
            return writer.Value(v, 0) ? writer.Json.ToString() : null;
        }

        /// <summary>A new value each time, so a script never shares a table with the store.</summary>
        public static DynValue Read(PackRuntime pack, string json) => Build(MiniJson.Parse(json, JsonDepth), pack);

        /// <summary>Whether Read would work: checked once when the file is opened.</summary>
        public static bool Good(string json)
        {
            try
            {
                Build(MiniJson.Parse(json, JsonDepth), null);
                return true;
            }
            catch (Exception) { return false; }     // whatever is wrong with the text, the answer is the same
        }

        /// <summary>
        /// Appends the string in quotes. No line break or other control character stays raw, and half a surrogate pair is
        /// escaped: UTF-8 would turn it into "?". Stops once <paramref name="json"/> is longer than <paramref name="max"/>.
        /// </summary>
        public static void Quote(StringBuilder json, string s, int max = int.MaxValue)
        {
            json.Append('"');
            for (int i = 0; i < s.Length && json.Length <= max; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) json.Append(c).Append(s[++i]);
                else if (c == '"' || c == '\\') json.Append('\\').Append(c);
                else if (c < 0x20 || c == 0x7F || c == '\u2028' || c == '\u2029' || c == '\uFEFF' || char.IsSurrogate(c))
                    json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else json.Append(c);
            }
            json.Append('"');
        }

        private sealed class Writer
        {
            public string Call, Key;
            public readonly StringBuilder Json = new StringBuilder();
            private int steps;

            private bool Fits => Json.Length <= Limits.StoredValueChars;

            private ScriptRuntimeException Fail(string what) => new ScriptRuntimeException(Call + "(\"" + Key + "\"): " + what);

            /// <returns>False as soon as the text is too long; the rest isn't written.</returns>
            public bool Value(DynValue v, int depth)
            {
                switch (v.Type)
                {
                    case DataType.Boolean:
                        Json.Append(v.Boolean ? "true" : "false");
                        break;
                    case DataType.Number:
                        Number(v.Number);
                        break;
                    case DataType.String:
                        Quote(Json, v.String, Limits.StoredValueChars);
                        break;
                    case DataType.Table:
                        return Table(v.Table, depth + 1);
                    case DataType.UserData when v.UserData.Object is ColorRef color:
                        Json.Append("{\"$\":\"color\",\"v\":[").Append(color.Color.R).Append(',').Append(color.Color.G)
                            .Append(',').Append(color.Color.B).Append("]}");
                        break;
                    case DataType.UserData when v.UserData.Object is PositionRef position:
                        Position(position);
                        break;
                    default:
                        throw Fail(Texts.A(v.UserData?.Descriptor.Name ?? v.Type.ToLuaTypeString()) + " can't be saved");
                }
                return Fits;
            }

            private void Number(double d)
            {
                if (double.IsNaN(d)) throw Fail("not a number (NaN) can't be saved");
                if (double.IsInfinity(d)) throw Fail("an infinite number can't be saved");
                Json.Append(d.ToString("R", CultureInfo.InvariantCulture));
            }

            private void Position(PositionRef p)
            {
                Json.Append("{\"$\":\"position\",\"v\":[");
                Number(p.At.X);
                Json.Append(',');
                Number(p.At.Y);
                Json.Append(',');
                Number(p.At.Z);
                Json.Append(',');
                if (p.Faces) Number(p.At.Yaw);
                else Json.Append("null");
                Json.Append("]}");
            }

            private bool Table(Table table, int depth)
            {
                if (depth > Limits.StoredDepth)
                    throw Fail("tables nested more than " + Limits.StoredDepth + " deep, or a table inside itself");
                if (table.MetaTable != null) throw Fail("a table with a metatable can't be saved");

                // The whole table first: what is in it decides how it's written.
                var pairs = new List<TablePair>();
                bool numbers = true, names = true;
                foreach (var pair in table.Pairs)
                {
                    // Pairs also returns keys that were set to nil: they count, so that the walk stays bounded.
                    if (++steps > Limits.StoredSteps) throw Fail("more than " + Limits.StoredSteps + " entries");
                    if (pair.Value.IsNil()) continue;
                    var type = pair.Key.Type;
                    if (type != DataType.String && type != DataType.Number && type != DataType.Boolean)
                        throw Fail("a table key must be a string, number or boolean");
                    numbers &= type == DataType.Number;
                    names &= type == DataType.String && pair.Key.String != "$";
                    pairs.Add(pair);
                }
                // Keys are distinct, so whole numbers from 1 to the count are all of them.
                var list = numbers ? new DynValue[pairs.Count] : null;
                for (int i = 0; list != null && i < pairs.Count; i++)
                {
                    double k = pairs[i].Key.Number;
                    if (k >= 1 && k <= list.Length && k == Math.Floor(k)) list[(int)k - 1] = pairs[i].Value;
                    else list = null;
                }

                if (list != null)
                {
                    Json.Append('[');
                    for (int i = 0; i < list.Length; i++)
                    {
                        if (i > 0) Json.Append(',');
                        if (!Value(list[i], depth)) return false;
                    }
                    Json.Append(']');
                }
                else if (names)
                {
                    Json.Append('{');
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        if (i > 0) Json.Append(',');
                        Quote(Json, pairs[i].Key.String, Limits.StoredValueChars);
                        Json.Append(':');
                        if (!Value(pairs[i].Value, depth)) return false;
                    }
                    Json.Append('}');
                }
                else
                {
                    Json.Append("{\"$\":\"table\",\"v\":[");
                    for (int i = 0; i < pairs.Count; i++)
                    {
                        Json.Append(i > 0 ? ",[" : "[");
                        if (!Value(pairs[i].Key, depth)) return false;
                        Json.Append(',');
                        if (!Value(pairs[i].Value, depth)) return false;
                        Json.Append(']');
                    }
                    Json.Append("]}");
                }
                return Fits;
            }
        }

        // With no pack this only finds out whether the value can be built (Good). Throws when it can't.
        private static DynValue Build(object json, PackRuntime pack)
        {
            switch (json)
            {
                case bool b: return DynValue.NewBoolean(b);
                case double d: return DynValue.NewNumber(d);
                case string s: return DynValue.NewString(s);
                case List<object> list:
                {
                    var table = new Table(pack?.Script);
                    for (int i = 0; i < list.Count; i++) table.Set(i + 1, Build(list[i], pack));
                    return DynValue.NewTable(table);
                }
                case Dictionary<string, object> d when d.TryGetValue("$", out var tag):
                    return Tagged(tag as string, (List<object>)d["v"], pack);
                case Dictionary<string, object> d:
                {
                    var table = new Table(pack?.Script);
                    foreach (var pair in d) table.Set(pair.Key, Build(pair.Value, pack));
                    return DynValue.NewTable(table);
                }
                default: throw new InvalidDataException("no value");
            }
        }

        private static DynValue Tagged(string tag, List<object> v, PackRuntime pack)
        {
            if (tag == "table")
            {
                var table = new Table(pack?.Script);
                foreach (List<object> pair in v)
                {
                    if (pair.Count != 2) throw new InvalidDataException("not a key and a value");
                    table.Set(Build(pair[0], pack), Build(pair[1], pack));
                }
                return DynValue.NewTable(table);
            }
            if (tag == "color" && v.Count == 3)
                return ColorRef.Make(pack, new ScriptColor(Byte(v[0]), Byte(v[1]), Byte(v[2])));
            if (tag == "position" && v.Count == 4)
            {
                var at = new ScriptPosition((double)v[0], (double)v[1], (double)v[2], v[3] == null ? 0 : (double)v[3]);
                return PositionRef.Make(pack, at, faces: v[3] != null);
            }
            throw new InvalidDataException("an unknown kind of value");
        }

        private static byte Byte(object v) => Convert.ToByte((double)v);
    }
}
