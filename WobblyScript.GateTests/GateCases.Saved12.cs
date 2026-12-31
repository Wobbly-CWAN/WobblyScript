using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>What scripts save: values as JSON (SV) and the file (SF; ST is the spawn table's).</summary>
    internal static partial class GateCases
    {
        private const string Salt = "5f0c1d2e3a4b59687786958a4b3c2d1e";

        private static string Saved(Rig rig, PackRuntime pack, string code)
        {
            var value = rig.Eval(pack, "return " + code);
            Check.That(value != null, code + " failed: " + rig.LastErrors());
            return SavedValue.Write(value, "storage.set", "k");
        }

        private static string Refusal(DynValue value)
        {
            try { SavedValue.Write(value, "storage.set", "k"); }
            catch (ScriptRuntimeException e) { return e.Message; }
            return "not refused";
        }

        /// <summary>Writes the value, reads it, has the script look at it, and writes it again.</summary>
        private static void Kept(Rig rig, PackRuntime pack, string code, string json, string holds)
        {
            var written = Saved(rig, pack, code);
            Check.Equal(json, written, code);
            var read = SavedValue.Read(pack, written);
            pack.Script.Globals["r"] = read;
            Check.That(rig.Eval(pack, "return " + holds)?.Boolean == true, code + " read back: not " + holds);
            Check.Equal(json, SavedValue.Write(read, "storage.set", "k"), code + " written again");
            Check.That(SavedValue.Good(written), code + " isn't called good");
        }

        private static Block Person(StoredPack p, string id, string key, string json)
        {
            var block = new Block { Day = "2026-12-31" };
            block.Ids.Add(id);
            block.Values.Add(key, json);
            p.People.Add(block);
            return block;
        }

        private static StoredPack Town()
        {
            var p = new StoredPack { Pack = "town", Salt = Salt };
            p.World.Values.Add("best_score", "42");
            p.World.Values.Add("wname", "\"WWW\\n\\t\"");
            Person(p, "steam:aaaa", "coins", "100").Values.Add("role", "\"AAA\"");
            Person(p, "epic:bbbb", "bag", "{\"n\":\"BBB\",\"l\":[1,2]}").Ids.Add("pc:cccc");
            return p;
        }

        private static string TownText() => string.Concat(StorageText.Pieces(Town()));

        private static string Shown(Block b) =>
            string.Join(",", b.Ids) + "|" + b.Day + "|" + string.Join(";", b.Values.Select(v => v.Key + "=" + v.Value)) + (b.Unreadable ? "|unreadable" : "");

        private static string Shown(StoredPack p) =>
            p.Pack + " " + p.Salt + " " + Shown(p.World) + " // " + string.Join(" // ", p.People.Select(Shown));

        private static void Saved12(List<GateCase> list)
        {
            Add(list, "SV1", () =>
            {
                var (rig, pack) = Kept12();
                Kept(rig, pack, "true", "true", "r == true");
                Kept(rig, pack, "'a'", "\"a\"", "r == 'a'");
                Kept(rig, pack, "42", "42", "r == 42");
                Kept(rig, pack, "-2.5", "-2.5", "r == -2.5");
                Kept(rig, pack, "{}", "[]", "type(r) == 'table' and next(r) == nil");
                Kept(rig, pack, "{1, 'b', {false}}", "[1,\"b\",[false]]", "#r == 3 and r[2] == 'b' and r[3][1] == false");
                Kept(rig, pack, "{a = {b = {}}}", "{\"a\":{\"b\":[]}}", "type(r.a.b) == 'table'");
                Kept(rig, pack, "{[12] = true}", "{\"$\":\"table\",\"v\":[[12,true]]}", "r[12] == true and r['12'] == nil");
                Kept(rig, pack, "{[1] = 'x', [3] = 'z'}", "{\"$\":\"table\",\"v\":[[1,\"x\"],[3,\"z\"]]}", "r[1] == 'x' and r[2] == nil and r[3] == 'z'");
                Kept(rig, pack, "{[true] = 1}", "{\"$\":\"table\",\"v\":[[true,1]]}", "r[true] == 1");
                Kept(rig, pack, "{[1.5] = 1}", "{\"$\":\"table\",\"v\":[[1.5,1]]}", "r[1.5] == 1");
                Kept(rig, pack, "{['$'] = 'color'}", "{\"$\":\"table\",\"v\":[[\"$\",\"color\"]]}", "r['$'] == 'color'");
                Kept(rig, pack, "{[0] = {a = 1}}", "{\"$\":\"table\",\"v\":[[0,{\"a\":1}]]}", "r[0].a == 1");
                // The deepest there is: eight tagged tables with a position at the bottom.
                var deep = "position.new(1, 2, 3, 90)";
                var json = "{\"$\":\"position\",\"v\":[1,2,3,90]}";
                for (int i = 0; i < 8; i++)
                {
                    deep = "{[2] = " + deep + "}";
                    json = "{\"$\":\"table\",\"v\":[[2," + json + "]]}";
                }
                Kept(rig, pack, deep, json, "r[2][2][2][2][2][2][2][2].yaw == 90");
                return "each kind of value comes back as it was";
            });
            Add(list, "SV2", () =>
            {
                var (rig, pack) = Kept12();
                rig.Eval(pack, "t = {a = {1}}");
                var written = Saved(rig, pack, "t");
                rig.Eval(pack, "t.a[1] = 2 t.b = 3");
                Check.Equal("{\"a\":[1]}", written, "after the script's change");
                var first = SavedValue.Read(pack, written);
                first.Table.Get("a").Table.Set(1, DynValue.NewNumber(9));
                Check.Equal(1.0, SavedValue.Read(pack, written).Table.Get("a").Table.Get(1).Number, "the next read");
                return "the stored text is nobody's table";
            });
            Add(list, "SV3", () =>
            {
                var (rig, pack) = Kept12();
                var culture = Thread.CurrentThread.CurrentCulture;
                var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
                comma.NumberFormat.NumberDecimalSeparator = ",";
                try
                {
                    Thread.CurrentThread.CurrentCulture = comma;
                    foreach (var d in new[] { 0.1, 1e300, -0.0, 9007199254740992.0, 1.0 / 3, 0.1 + 0.2, double.MaxValue, double.Epsilon, -123456789.125 })
                    {
                        var json = SavedValue.Write(DynValue.NewNumber(d), "storage.set", "k");
                        Check.Equal(d, SavedValue.Read(pack, json).Number, json);
                    }
                    Check.Equal("1.5", SavedValue.Write(DynValue.NewNumber(1.5), "storage.set", "k"), "with a comma as the decimal sign");
                }
                finally { Thread.CurrentThread.CurrentCulture = culture; }
                return "the same numbers";
            });
            Add(list, "SV4", () =>
            {
                var (rig, pack) = Kept12();
                var strict = new UTF8Encoding(false, true);
                foreach (var s in new[]
                {
                    "\"\\/", "a\tb\r\nc", "\ud83d\ude00", "\ud800", "x\udc00y", "\udc00\ud800", "\ud800\ud800\udc00", "a\0b",
                    "\u007f\u2028\u2029\ufeff\u00e9", "",
                })
                {
                    var json = SavedValue.Write(DynValue.NewString(s), "storage.set", "k");
                    Check.That(!json.Any(c => c < 0x20 || c == 0x7F || c == '\u2028' || c == '\u2029' || c == '\uFEFF'), "raw: " + json);
                    Check.Equal(json, strict.GetString(strict.GetBytes(json)), "as UTF-8");
                    Check.Equal(s, SavedValue.Read(pack, json).String, json);
                    var table = new Table(pack.Script);
                    table.Set(s, DynValue.True);
                    var keyed = SavedValue.Write(DynValue.NewTable(table), "storage.set", "k");
                    Check.That(SavedValue.Read(pack, keyed).Table.Get(s).Boolean, "as a key: " + keyed);
                }
                Check.Equal("\"\ud83d\ude00\"", SavedValue.Write(DynValue.NewString("\ud83d\ude00"), "storage.set", "k"), "a whole pair");
                return "the same strings, on one line";
            });
            Add(list, "SV5", () =>
            {
                var (rig, pack) = Kept12();
                foreach (var (code, what) in new[]
                {
                    ("p", "a player can't be saved"), ("{p}", "a player can't be saved"), ("o", "an object can't be saved"),
                    ("a", "an area can't be saved"), ("print", "a function can't be saved"), ("function() end", "a function can't be saved"),
                    ("coroutine.create(function() end)", "a thread can't be saved"), ("0/0", "not a number (NaN) can't be saved"),
                    ("1/0", "an infinite number can't be saved"), ("-1/0", "an infinite number can't be saved"),
                    ("{[1/0] = 1}", "an infinite number can't be saved"), ("setmetatable({}, {})", "a table with a metatable can't be saved"),
                    ("{{setmetatable({}, {__index = {}})}}", "a table with a metatable can't be saved"),
                    ("(function() local t = {} t[1] = t return t end)()", "tables nested more than 8 deep, or a table inside itself"),
                    ("{{{{{{{{{}}}}}}}}}", "tables nested more than 8 deep, or a table inside itself"),
                    ("{[{}] = 1}", "a table key must be a string, number or boolean"),
                    ("{[p] = 1}", "a table key must be a string, number or boolean"),
                    ("{[color.red] = 1}", "a table key must be a string, number or boolean"),
                })
                {
                    var value = rig.Eval(pack, "return " + code);
                    Check.That(value != null, code + " failed: " + rig.LastErrors());
                    Check.Equal("storage.set(\"k\"): " + what, Refusal(value), code);
                }
                Check.Equal("[[[[[[[[]]]]]]]]", Saved(rig, pack, "{{{{{{{{}}}}}}}}"), "eight deep");
                return "what can't be saved is said by name";
            });
            Add(list, "SV6", () =>
            {
                var (rig, pack) = Kept12();
                string Text(int length) => SavedValue.Write(DynValue.NewString(new string('x', length)), "storage.set", "k");
                Check.Equal(Limits.StoredValueChars, Text(Limits.StoredValueChars - 2).Length, "just fits");
                Check.That(Text(Limits.StoredValueChars - 1) == null, "one over");
                // Nothing after the limit is looked at, not even what couldn't be saved.
                rig.Eval(pack, "long = string.rep('x', " + Limits.StoredValueChars + ")");
                foreach (var code in new[] { "{long, print}", "{{long}, print}", "{[long] = 1, [2] = print}", "{[2] = long, [3] = print}" })
                    Check.That(Saved(rig, pack, code) == null, "over, then a function: " + code);

                DynValue Filled(int entries, DynValue with)
                {
                    var table = new Table(pack.Script);
                    for (int i = 1; i <= entries; i++) table.Set(i, with);
                    return DynValue.NewTable(table);
                }
                var one = DynValue.NewNumber(1);
                Check.That(SavedValue.Write(Filled(Limits.StoredSteps, one), "storage.set", "k") != null, "as many as may be");
                var two = new Table(pack.Script);
                two.Set(1, Filled(Limits.StoredSteps / 2, one));
                two.Set(2, Filled(Limits.StoredSteps / 2, one));
                const string many = "storage.set(\"k\"): more than 65536 entries";
                Check.Equal(many, Refusal(DynValue.NewTable(two)), "counted over all tables");
                var removed = Filled(Limits.StoredSteps + 1, one);
                for (int i = 1; i <= Limits.StoredSteps + 1; i++) removed.Table.Set(i, DynValue.Nil);
                Check.Equal(many, Refusal(removed), "removed ones are walked too");

                var big = Filled(70_000, one);
                var longOnes = Filled(60_000, DynValue.NewString(new string('x', 10_000)));      // 600 MB if it were all written
                var watch = Stopwatch.StartNew();
                Check.Equal(many, Refusal(big), "70,000 entries");
                Check.That(SavedValue.Write(longOnes, "storage.set", "k") == null, "long strings");
                Check.That(watch.ElapsedMilliseconds < 50, "took " + watch.ElapsedMilliseconds + " ms");
                return "both limits, without building the rest";
            });
            Add(list, "SV7", () =>
            {
                var (rig, pack) = Kept12();
                Kept(rig, pack, "color.rgb(1, 0.5, 0)", "{\"$\":\"color\",\"v\":[255,128,0]}", "r == color.rgb(1, 0.5, 0)");
                Kept(rig, pack, "position.new(1.5, -2, 3, 90)", "{\"$\":\"position\",\"v\":[1.5,-2,3,90]}",
                    "r.x == 1.5 and r.y == -2 and r.z == 3 and r.yaw == 90");
                Kept(rig, pack, "position.new(1, 2, 3)", "{\"$\":\"position\",\"v\":[1,2,3,null]}", "r.z == 3 and r.yaw == nil");
                foreach (var bad in new[]
                {
                    "", "nil", "null", "[null]", "{\"a\":null}", "{\"$\":\"other\",\"v\":[]}", "{\"$\":\"color\"}", "{\"$\":\"color\",\"v\":[1,2]}",
                    "{\"$\":\"color\",\"v\":[1,2,256]}", "{\"$\":\"position\",\"v\":[1,null,3,4]}", "{\"$\":\"table\",\"v\":[[1]]}",
                    "{\"$\":\"table\",\"v\":[1]}", "{\"$\":\"table\",\"v\":[[null,1]]}", "{\"$\":1,\"v\":[]}", "\"open", "1 2", "[1,]", "1e",
                    new string('[', 100) + new string(']', 100),
                })
                    Check.That(!SavedValue.Good(bad), "called good: " + bad);
                return "colours and positions; broken text is told apart";
            });
            Add(list, "SV8", () =>
            {
                var account = new Account { Kind = "steam", Key = "76561190000000001", Seat = 1, Connection = 2, Local = true };
                var host = new TestHost();
                host.Accounts[1] = account;
                Check.Equal("account", "" + host.AccountOf(1), "an account as text");
                return "an account's id has no text form";
            });
            Add(list, "SF1", () =>
            {
                var town = Town();
                town.People.Add(new Block { Day = "2026-12-31" });      // nothing stored: nothing written
                var pieces = StorageText.Pieces(town);
                Check.Equal(5, pieces.Count, "header, world, two people, end");
                Check.Equal("wobblyscript storage 1\npack town\nsalt " + Salt + "\n", pieces[0], "header");
                Check.Equal("person {\"ids\":[\"steam:aaaa\"],\"day\":\"2026-12-31\"}\n\"coins\"\t100\n\"role\"\t\"AAA\"\n", pieces[2], "a person");
                Check.Equal("end 3\n", pieces[4], "end");
                var text = string.Concat(pieces);
                Check.Equal(StorageVerdict.Good, StorageText.Check(text), "check");
                var read = StorageText.Read(text, "town");
                Check.That(!read.Foreign && !read.WrongCount, "foreign or a wrong count");
                town.People.RemoveAt(2);
                Check.Equal(Shown(town), Shown(read), "the same blocks");
                Check.Equal("coins100role\"AAA\"".Length, read.People[0].Chars, "characters");
                Check.Equal(text, string.Concat(StorageText.Pieces(read)), "written again");
                read.World.Text = read.People[0].Text = read.People[1].Text = null;
                Check.Equal(text, string.Concat(StorageText.Pieces(read)), "made again");

                var none = string.Concat(StorageText.Pieces(new StoredPack { Pack = "town", Salt = Salt }));
                Check.Equal(StorageVerdict.Good, StorageText.Check(none), "no blocks");
                Check.That(!StorageText.Read(none, "town").WrongCount, "end 0");
                return "written, read and written again";
            });
            Add(list, "SF2", () =>
            {
                foreach (var text in new[] { TownText(), TownText().Replace("\n", "\r\n") })
                {
                    Check.Equal(StorageVerdict.Good, StorageText.Check(text), "whole");
                    for (int length = 0; length < text.Length; length++)
                        Check.Equal(StorageVerdict.Damaged, StorageText.Check(text.Substring(0, length)), "cut at " + length);
                }
                return "no cut file passes";
            });
            Add(list, "SF3", () =>
            {
                var text = TownText();
                string Version(string v) => "wobblyscript storage " + v + text.Substring(text.IndexOf('\n'));
                foreach (var newer in new[]
                {
                    Version("2"), Version("10"), Version("99999999999999999999"), "wobblyscript storage 2", "wobblyscript storage 2\r\n",
                    "wobblyscript storage 2\nsomething else\0",
                })
                    Check.Equal(StorageVerdict.Newer, StorageText.Check(newer), newer);
                foreach (var damaged in new[]
                {
                    Version("x"), Version("0"), Version(""), Version("-2"), Version("1 "), "", new string('\0', 100), "wobblyscript storage 1\n",
                    "\n" + text, text + "x", text + "\n", text.Replace("end 3", "end x"), text.Replace("end 3", "end "),
                    text.Replace("pack town", "pak town"), text.Replace("salt ", "salz "), text.Replace(Salt, Salt.Substring(1)),
                    text.Replace(Salt, Salt.Substring(1) + "g"), text.Replace("\nworld\n", "\nworld \n"), text.Replace("\nworld\n", "\n"),
                    text.Replace("\"WWW", "\"\0WW"),
                })
                    Check.Equal(StorageVerdict.Damaged, StorageText.Check(damaged), damaged);
                return "newer and damaged are told apart";
            });
            Add(list, "SF4", () =>
            {
                foreach (var bad in new[]
                {
                    "\"role\"\tAAA", "\"role\" \"AAA\"", "role\t1", "1\t1", "", "\"coins\"\t5", "\"role\"\tnull", "\"role\"\t{\"$\":\"x\",\"v\":[]}",
                })
                {
                    var text = TownText().Replace("\"role\"\t\"AAA\"", bad);
                    Check.Equal(StorageVerdict.Good, StorageText.Check(text), bad);
                    var read = StorageText.Read(text, "town");
                    var broken = read.People[0];
                    Check.That(broken.Unreadable && broken.Values.Count == 0 && broken.Chars == 0, "readable with " + bad);
                    Check.Equal("steam:aaaa", broken.Ids.Single(), "whose it is");
                    Check.That(!read.World.Unreadable && !read.People[1].Unreadable, "another block with " + bad);
                    Check.Equal(text, string.Concat(StorageText.Pieces(read)), "word for word: " + bad);
                }

                var world = TownText().Replace("\"best_score\"\t42", "\"best_score\"\t4x2");
                var p = StorageText.Read(world, "town");
                Check.That(p.World.Unreadable && !p.People[0].Unreadable && !p.People[1].Unreadable, "the world alone");
                p.People[0].Values["coins"] = "101";
                p.People[0].Text = null;
                Check.Equal(world.Replace("\"coins\"\t100", "\"coins\"\t101"), string.Concat(StorageText.Pieces(p)), "beside a change");

                foreach (var header in new[]
                {
                    "person {\"ids\":[\"steam:aaaa\"]}", "person {\"ids\":[1],\"day\":\"d\"}", "person {\"ids\":\"a\",\"day\":\"d\"}",
                    "person [1]", "person ", "person {\"ids\":[\"steam:aaaa\"],\"day\":null}",
                })
                {
                    var text = TownText().Replace("person {\"ids\":[\"steam:aaaa\"],\"day\":\"2026-12-31\"}", header);
                    var read = StorageText.Read(text, "town");
                    Check.That(read.People[0].Unreadable && read.People[0].Ids.Count == 0, "readable with " + header);
                    Check.Equal(text, string.Concat(StorageText.Pieces(read)), "word for word: " + header);
                }
                var twice = TownText().Replace("end 3", "world\n\"z\"\t1\nend 3");
                var two = StorageText.Read(twice, "town");
                Check.That(two.People[1].Unreadable && two.World.Values.Count == 2, "a second world block");
                Check.Equal(twice, string.Concat(StorageText.Pieces(two)), "a second world block is kept");

                Check.That(StorageText.Read(TownText().Replace("end 3", "end 2"), "town").WrongCount, "a wrong count");
                Check.That(StorageText.Read(TownText().Replace("end 3", "end 99999999999"), "town").WrongCount, "a huge count");
                return "a bad line costs its block the values, not the text";
            });
            Add(list, "SF5", () =>
            {
                Check.That(StorageText.Read(TownText(), "city").Foreign, "another pack's file");
                Check.That(StorageText.Read(TownText(), "Town").Foreign, "other case");
                Check.That(!StorageText.Read(TownText(), "town").Foreign, "its own");
                return "another pack's file is foreign";
            });
            Add(list, "SF6", () =>
            {
                var text = TownText().Replace("\n", "\r\n");
                Check.Equal(StorageVerdict.Good, StorageText.Check(text), "check");
                var read = StorageText.Read(text, "town");
                Check.That(!read.Foreign && !read.WrongCount, "foreign or a wrong count");
                Check.Equal(Shown(Town()), Shown(read), "the same blocks");
                return "reads the same";
            });
            Add(list, "SF7", () =>
            {
                var text = TownText();
                int good = 0, damaged = 0;
                for (int at = 0; at < text.Length; at++)
                {
                    var changed = new List<string> { text.Remove(at, 1) };
                    foreach (var c in "\0\n\r\t \"x1}{")
                    {
                        changed.Add(text.Remove(at, 1).Insert(at, c.ToString()));
                        changed.Add(text.Insert(at, c.ToString()));
                    }
                    foreach (var d in changed)
                    {
                        if (StorageText.Check(d) != StorageVerdict.Good) { damaged++; continue; }
                        var read = StorageText.Read(d, "town");
                        if (read.Foreign) continue;
                        good++;
                        foreach (var block in new[] { read.World }.Concat(read.People))
                        {
                            var held = string.Join(" ", block.Values.Values);
                            var ids = string.Join(" ", block.Ids);
                            bool a = held.Contains("AAA"), b = held.Contains("BBB"), w = held.Contains("WWW");
                            Check.That(!(a && b) && (block == read.World ? !a && !b : !w) && !(a && (ids.Contains("bbbb") || ids.Contains("cccc")))
                                && !(b && ids.Contains("aaaa")), held + " is with '" + ids + "' after a change at " + at);
                        }
                        // Every line under the header is written back.
                        int body = d.IndexOf('\n', d.IndexOf("salt ", StringComparison.Ordinal)) + 1, end = d.LastIndexOf("\nend ", StringComparison.Ordinal) + 1;
                        var pieces = StorageText.Pieces(read);
                        Check.Equal(d.Substring(body, end - body), string.Concat(pieces.Skip(1).Take(pieces.Count - 2)), "lines kept after a change at " + at);
                    }
                }
                Check.That(good > 500 && damaged > 500, good + " good, " + damaged + " damaged");
                return "one changed character moves no value to another block and loses no line";
            });
        }
    }
}
