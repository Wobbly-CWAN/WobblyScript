using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace WobblyScript.Core
{
    /// <summary>
    /// HostTools' small JSON reader, with a nesting limit. Values read are Dictionary&lt;string, object&gt;,
    /// List&lt;object&gt;, string, double, bool or null.
    /// </summary>
    internal static class MiniJson
    {
        internal static object Parse(string text, int depth = 8)
        {
            var p = new Parser(text, depth);
            p.Ws();
            object v = p.Value();
            p.Ws();
            if (!p.End) throw p.Error("text after the value");
            return v;
        }

        private sealed class Parser
        {
            private readonly string _s;
            private int _i;
            private int _depth;
            private readonly int _max;
            internal Parser(string s, int max) { _s = s ?? ""; _max = max; }
            internal bool End => _i >= _s.Length;

            internal InvalidDataException Error(string what) => new InvalidDataException($"JSON: {what} at character {_i}");

            internal void Ws() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

            private char Next() => _i < _s.Length ? _s[_i++] : throw Error("unexpected end");

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0) throw Error("expected " + word);
                _i += word.Length;
            }

            internal object Value()
            {
                if (End) throw Error("unexpected end");
                switch (_s[_i])
                {
                    case '{': return Obj();
                    case '[': return Arr();
                    case '"': return Str();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default: return Num();
                }
            }

            private Dictionary<string, object> Obj()
            {
                if (++_depth > _max) throw Error("nested deeper than " + _max);
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                _i++;
                Ws();
                if (!End && _s[_i] == '}') { _i++; _depth--; return d; }
                while (true)
                {
                    Ws();
                    if (End || _s[_i] != '"') throw Error("expected a key");
                    string k = Str();
                    Ws();
                    if (Next() != ':') throw Error("expected ':'");
                    Ws();
                    d[k] = Value();
                    Ws();
                    char c = Next();
                    if (c == '}') { _depth--; return d; }
                    if (c != ',') throw Error("expected ',' or '}'");
                }
            }

            private List<object> Arr()
            {
                if (++_depth > _max) throw Error("nested deeper than " + _max);
                var l = new List<object>();
                _i++;
                Ws();
                if (!End && _s[_i] == ']') { _i++; _depth--; return l; }
                while (true)
                {
                    Ws();
                    l.Add(Value());
                    Ws();
                    char c = Next();
                    if (c == ']') { _depth--; return l; }
                    if (c != ',') throw Error("expected ',' or ']'");
                }
            }

            private string Str()
            {
                _i++;
                var b = new StringBuilder();
                while (true)
                {
                    char c = Next();
                    if (c == '"') return b.ToString();
                    if (c != '\\') { b.Append(c); continue; }
                    char e = Next();
                    switch (e)
                    {
                        case '"': b.Append('"'); break;
                        case '\\': b.Append('\\'); break;
                        case '/': b.Append('/'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break;
                        case 'r': b.Append('\r'); break;
                        case 't': b.Append('\t'); break;
                        case 'u':
                            if (_i + 4 > _s.Length) throw Error("short \\u escape");
                            b.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            _i += 4;
                            break;
                        default: throw Error("bad escape");
                    }
                }
            }

            private double Num()
            {
                int start = _i;
                while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
                if (_i == start) throw Error("unexpected character '" + _s[_i] + "'");
                return double.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }
        }
    }
}
