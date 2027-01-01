using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>The host's <c>ws data</c> (DA; DC1 to DC8 in the plan)</summary>
    internal static partial class GateCases
    {
        private const string Header = "wobblyscript storage 1\npack town\nsalt " + Salt + "\n";

        private static string Data(Rig rig, string line) => Ws(rig, "ws data " + line);

        private static string Day(int ago) => DateTime.Today.AddDays(-ago).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string PersonBlock(string ids, int ago, string lines = "\"coins\"\t1\n") =>
            "person {\"ids\":[" + ids + "],\"day\":\"" + Day(ago) + "\"}\n" + lines;

        private static TestFile Given(Rig rig, string pack, string text)
        {
            var file = new TestFile { Text = text };
            rig.Host.Files["storage." + pack] = file;
            return file;
        }

        private static string Code(Rig rig, string account) =>
            Stored(rig).People.SelectMany(b => b.Ids, (b, id) => id).First(id => id.StartsWith(account, StringComparison.Ordinal))
                .Split(':')[1].Substring(0, 6);

        /// <summary>The copies made so far, which are then forgotten: two in one second would have one name.</summary>
        private static List<string> TakeCopies(Rig rig)
        {
            var names = rig.Host.Files.Keys.Where(k => k.StartsWith("copy.", StringComparison.Ordinal)).ToList();
            var texts = names.Select(n => rig.Host.Files[n].Text).ToList();
            foreach (var name in names) rig.Host.Files.Remove(name);
            return texts;
        }

        private static void Has(string answer, string part) => Check.That(answer.Contains(part), "no \"" + part + "\" in: " + answer);

        private static void HasNot(string answer, string part) => Check.That(!answer.Contains(part), "\"" + part + "\" in: " + answer);

        /// <summary>A running town with values of the world, of the host (Alice) and of a guest (P2).</summary>
        private static Rig Town(out PackRuntime pack)
        {
            var rig = Hosted();
            pack = rig.Load("town", "");
            Join(rig, 2, Signed(SteamB, 2));
            Do(rig, pack, "storage.set('best', 42) " + Alice + ":set('coins', 1) " + P2 + ":set('coins', 2) return 1");
            Pass(rig, 1.2);
            return rig;
        }

        private static void Data12(List<GateCase> list)
        {
            Add(list, "DA1", () =>
            {
                var rig = Town(out var pack);
                Join(rig, 3, Signed(EpicA, 3, kind: "epic"));
                Do(rig, pack, "players.all()[3].data:set('coins', 3) return 1");
                Leave(rig, 3);
                Pass(rig, 1.2);
                string alice = Code(rig, "steam"), gone = Code(rig, "epic");
                foreach (var running in new[] { true, false })
                {
                    if (!running) rig.S.UnloadAll("world unloading");
                    var lines = Data(rig, "town").Split('\n');
                    Check.Equal(4, lines.Length, "lines: " + string.Join("\n", lines));
                    Check.Equal("town, the world: 6 B: \"best\"", lines[0], "the world");
                    Check.Equal("  " + alice + "  6 B  last here " + Day(0) + "  Alice  host", lines[1], "the host");
                    Has(lines[2], "last here " + Day(0) + "  P2");
                    HasNot(lines[2], "host");
                    Check.Equal("  " + gone + "  6 B  last here " + Day(0), lines[3], "gone");
                }

                var other = Hosted();
                Given(other, "town", Header +
                    PersonBlock("\"pc:999999\",\"steam:abcdef11\"", 1, "\"big\"\t\"" + new string('x', 2000) + "\"\n") +
                    PersonBlock("\"steam:abcdef22\"", 2) +
                    PersonBlock("\"pc:777777aa\"", 3) +
                    PersonBlock("", 4) +
                    PersonBlock("\"steam:123456\"", 5, "nonsense\n") +
                    PersonBlock("\"steam:654321\"", 5, "") +
                    "end 6\n");
                var answer = Data(other, "town");
                Check.Equal("town, the world: nothing\n" +
                    "  abcdef1  2 KB  last here " + Day(1) + "  host\n" +
                    "  abcdef2  6 B  last here " + Day(2) + "\n" +
                    "  777777  6 B  last here " + Day(3) + "  host\n" +
                    "  no code  6 B  last here " + Day(4) + "\n" +
                    "  123456  can't be read", answer, "codes");
                return "the world's keys; a line per person with code, size, day, name and host";
            });

            Add(list, "DA2", () =>
            {
                var rig = Town(out var pack);
                var file = FileOf(rig);
                string before = file.Text, guest = Stored(rig).People[1].Ids[0].Substring(6, 6);
                int saves = file.Saves.Count;
                foreach (var what in new[] { "world", guest, "all" })
                {
                    var asked = Data(rig, "town reset " + what);
                    Has(asked, "would remove ");
                    Has(asked, "To do it: ws data town reset " + what + " confirm");
                }
                Check.Equal(saves, file.Saves.Count, "saves before confirm");
                Check.Equal(0, TakeCopies(rig).Count, "copies before confirm");
                Has(Data(rig, "town reset 000000 confirm"), "error: nobody has the code 000000");
                Has(Data(rig, "town reset " + guest.Substring(0, 5) + " confirm"), "error: nobody has the code");
                Check.Equal(before, file.Text, "after wrong codes");

                var said = Data(rig, "town reset " + guest.ToUpperInvariant() + " confirm");
                Has(said, "removed the data of");
                Has(said, "cwan.wobblyscript.copy.town.");
                Has(said, "Mods folder still holds what was removed; delete that file");
                Check.Equal(before, TakeCopies(rig).Single(), "the copy");
                Check.Equal("nil 1 42", Ask(rig, pack, P2 + ":get('coins'), " + Alice + ":get('coins'), storage.get('best')"), "one person");
                Check.That(!file.Text.Contains("\"coins\"\t2") && file.Text.Contains("\"coins\"\t1"), "file: " + file.Text);
                Check.Equal("true true", Ask(rig, pack, P2 + ":set('coins', 7), " + P2 + ".is_saved"), "set again");
                Pass(rig, 1.2);
                Has(file.Text, "\"coins\"\t7");
                Check.Equal(2, Stored(rig).People.Count, "one block each");

                Has(Data(rig, "town reset world confirm"), "removed the world's values.");
                TakeCopies(rig);
                Check.Equal("nil 1", Ask(rig, pack, "storage.get('best'), " + Alice + ":get('coins')"), "the world");
                HasNot(file.Text, "best");
                Check.Equal("nothing to remove", Data(rig, "town reset world confirm"), "again");
                Check.Equal(0, TakeCopies(rig).Count, "a copy for nothing");

                Do(rig, pack, "storage.set('best', 1) return 1");
                Has(Data(rig, "town reset all confirm"), "the world's values and the data of 2 people");
                Has(TakeCopies(rig).Single(), "\"best\"\t1");
                Check.Equal(Header.Length, file.Text.IndexOf("end 0", StringComparison.Ordinal), "empty: " + file.Text);
                Has(Data(rig, "town"), "error: no saved data for town");

                // The limit counts what is left.
                int filled = 0;
                while (filled < 40 && Ask(rig, pack, "storage.set('k" + filled + "', string.rep('x', 260000))") == "true") filled++;
                Check.Equal(32, filled, "values until full");
                Check.Equal("false too much data", Ask(rig, pack, "storage.set('more', string.rep('x', 260000))"), "full");
                Data(rig, "town reset world confirm");
                Check.Equal("true", Ask(rig, pack, "storage.set('more', string.rep('x', 260000))"), "after reset");

                var broken = Hosted();
                var junk = Given(broken, "town", Header + "world\nnonsense\n" + PersonBlock("\"steam:123456\"", 5, "junk\n") + "end 2\n");
                var town = broken.Load("town", "");
                Check.Equal("false", Ask(broken, town, "storage.is_saved"), "unreadable");
                Data(broken, "town reset world confirm");
                Has(TakeCopies(broken).Single(), "nonsense");
                HasNot(junk.Text, "nonsense");
                Has(junk.Text, "junk");
                Check.Equal("true true", Ask(broken, town, "storage.set('a', 1), storage.is_saved"), "readable again");
                Data(broken, "town reset 123456 confirm");
                Has(TakeCopies(broken).Single(), "junk");
                HasNot(junk.Text, "junk");

                // An unreadable block and the one the same person got since.
                var twice = Hosted();
                var first = Given(twice, "town", Header + "end 0\n");
                town = twice.Load("town", "");
                Do(twice, town, Alice + ":set('coins', 1) return 1");
                Pass(twice, 1.2);
                string ids = "\"" + Stored(twice).People[0].Ids.First(i => i.StartsWith("steam:")) + "\"";
                first.Text = first.Text.Replace("end 1", PersonBlock(ids, 5, "junk\n") + "end 2")
                    .Replace("\"coins\"\t1\n", "\"coins\"\t1\njunk\n");
                town = Again(twice);
                Do(twice, town, Alice + ":set('coins', 2) return 1");
                Data(twice, "town reset " + Code(twice, "steam") + " confirm");
                HasNot(first.Text, "junk");
                Check.Equal("nil true", Ask(twice, town, Alice + ":get('coins'), " + Alice + ":set('coins', 3)"), "after");
                Pass(twice, 1.2);
                town = Again(twice);
                Check.Equal("3", Ask(twice, town, Alice + ":get('coins')"), "found again");
                // An unreadable block with this PC's mark, above the one the mark is now on: it doesn't come back empty.
                var marked = Hosted(Unknown(local: true));
                var two = Given(marked, "town", Header + "end 0\n");
                town = marked.Load("town", "");
                Do(marked, town, Alice + ":set('coins', 1) return 1");
                Pass(marked, 1.2);
                var mark = "\"" + Stored(marked).People[0].Ids.Single() + "\"";
                two.Text = two.Text.Replace("person ", PersonBlock(mark + ",\"steam:123456\"", 5, "junk\n") + "person ")
                    .Replace("end 1", "end 2");
                town = Again(marked);
                Data(marked, "town reset 123456 confirm");
                Check.Equal("1", Ask(marked, town, Alice + ":get('coins')"), "the marked block");
                return "only what was named is removed, only with confirm, with a copy first";
            });

            Add(list, "DA3", () =>
            {
                foreach (var what in new[] { "not taken", "not on disk", "one of this second" })
                {
                    var rig = Town(out var pack);
                    var file = FileOf(rig);
                    var before = file.Text;
                    int saves = file.Saves.Count;
                    rig.Host.NewFile = copy =>
                    {
                        if (what == "not taken") copy.CanSave = false;
                        if (what == "not on disk") copy.FlushFails = true;
                        if (what == "one of this second") copy.Text = "old";
                    };
                    Has(Data(rig, "town reset all confirm"), "error: nothing is removed: the copy cwan.wobblyscript.copy.town.");
                    Check.Equal(saves, file.Saves.Count, what + ": saves");
                    Check.Equal(before, file.Text, what + ": file");
                    Check.Equal("42 2", Ask(rig, pack, "storage.get('best'), " + P2 + ":get('coins')"), what);
                    if (what == "one of this second") Check.Equal("old", TakeCopies(rig).Single(), "the older copy");
                }

                // The copy is fine, the change isn't on disk yet.
                var late = Town(out var town);
                FileOf(late).FlushFails = true;
                var answer = Data(late, "town reset world confirm");
                Has(answer, "error: town's data can't be written to the disk right now");
                Has(answer, "removed the world's values");

                // Files that are never changed.
                const string newer = "town's data is from a newer WobblyScript; nothing is saved in this world";
                foreach (var what in new[] { "newer", "not loaded", "another pack's", "damaged" })
                {
                    foreach (var running in new[] { false, true })
                    {
                        var rig = Hosted();
                        var file = Given(rig, "town", Header.Replace("town", what == "another pack's" ? "city" : "town") +
                            "world\n\"a\"\t1\nend 1\n");
                        if (what == "newer") { file.CanSave = false; file.Trouble = newer; }
                        if (what == "not loaded") file.IsLoaded = false;
                        if (what == "damaged") { file.Text = null; file.Trouble = "town's saved data was damaged"; }
                        if (running) rig.Load("town", "");
                        if (running) Pass(rig, 5.5);
                        var text = file.Text;
                        foreach (var line in new[] { "town", "town reset all confirm", "town prune 1 confirm", "town copy-to city confirm" })
                        {
                            if (running && line.Contains("copy-to")) continue;
                            var said = Data(rig, line);
                            Has(said, what == "newer" ? "error: " + newer
                                : what == "not loaded" ? (running ? "isn't saved in this world" : "isn't loaded yet")
                                : what == "damaged" ? "error: town's saved data was damaged"
                                : "error: town's data isn't saved in this world");
                        }
                        Check.Equal(text, file.Text, what + ": file");
                        Check.Equal(0, file.Saves.Count, what + ": saves");
                        Check.Equal(0, TakeCopies(rig).Count, what + ": copies");
                    }
                }
                return "no copy or no readable file: nothing changes";
            });

            Add(list, "DA4", () =>
            {
                var rig = Hosted();
                var file = Given(rig, "town", Header + "world\n\"a\"\t1\n" +
                    PersonBlock("\"steam:111111\"", 29) +
                    PersonBlock("\"steam:222222\"", 30) +
                    PersonBlock("\"steam:333333\"", 31) +
                    PersonBlock("\"pc:444444\",\"steam:444444\"", 400) +
                    PersonBlock("\"steam:555555\"", 400, "junk\n") +
                    PersonBlock("\"steam:666666\"", 0).Replace(Day(0), "once") +
                    "end 7\n");
                foreach (var bad in new[] { "0", "-1", "x", "1.5" }) Has(Data(rig, "town prune " + bad + " confirm"), "usage: ws data");
                var asked = Data(rig, "town prune 30");
                Check.Equal("would remove the data of 2 people who weren't here for 30 days: 222222, 333333. " +
                    "To do it: ws data town prune 30 confirm", asked, "preview");
                Check.Equal(0, file.Saves.Count, "saves before confirm");
                Has(Data(rig, "town prune 30 confirm"), "removed the data of 2 people");
                Check.Equal("111111 444444 555555 666666", string.Join(" ", Stored(rig).People.Select(b =>
                    b.Unreadable ? "555555" : b.Ids.Last().Substring(6))), "who is left");
                Has(file.Text, "\"a\"\t1");
                Has(TakeCopies(rig).Single(), "steam:333333");
                Has(Data(rig, "town prune 30 confirm"), "nothing to remove");

                // Somebody who is here stays, however old the day.
                var town = Town(out var pack);
                var saved = FileOf(town);
                town.S.UnloadAll("world unloading");
                saved.Text = saved.Text.Replace(Day(0), Day(100));
                Check.Equal("nothing to remove", Data(town, "town prune 90 confirm"), "both are here");
                Leave(town, 2);
                Has(Data(town, "town prune 90 confirm"), "the data of 1 person");
                Check.Equal("1", Ask(town, Again(town), Alice + ":get('coins')"), "the host");

                // A running pack's memory loses them too: the next save doesn't bring them back.
                var live = Hosted();
                var old = Given(live, "town", Header + PersonBlock("\"steam:333333\"", 31) + "end 1\n");
                pack = live.Load("town", "");
                Data(live, "town prune 30 confirm");
                Do(live, pack, "storage.set('b', 2) return 1");
                Pass(live, 1.2);
                HasNot(old.Text, "333333");
                Has(old.Text, "\"b\"\t2");
                return "30 days and more go; the host, who is here and what can't be read stay";
            });

            Add(list, "DA5", () =>
            {
                var rig = Town(out var pack);
                rig.S.UnloadAll("world unloading");
                var from = FileOf(rig);
                var before = from.Text;
                int saves = from.Saves.Count;
                Check.Equal("would copy the data of town to city. To do it: ws data town copy-to city confirm",
                    Data(rig, "town copy-to city"), "preview");
                Check.That(!rig.Host.Files.TryGetValue("storage.city", out var made) || made.Text == null, "written before confirm");
                Check.Equal("copied the data of town to city; town's file stays", Data(rig, "town copy-to city confirm"), "done");
                Check.Equal(before, from.Text, "the old file");
                Check.Equal(saves, from.Saves.Count, "saves of the old file");
                Check.Equal(Stored(rig).Salt, Stored(rig, "city").Salt, "salt");
                var city = rig.Load("city", "");
                Check.Equal("42 1 2 true", Ask(rig, city, "storage.get('best'), " + Alice + ":get('coins'), " + P2 + ":get('coins'), storage.is_saved"),
                    "under the new id");

                var full = Hosted();
                Given(full, "town", Header + "world\n\"a\"\t1\nend 1\n");
                Given(full, "city", Header.Replace("town", "city") + "end 0\n").FlushFails = true;
                Has(Data(full, "town copy-to city confirm"), "error: city's data can't be written to the disk right now");
                return "the new id gets values and people, the old file stays";
            });

            Add(list, "DA6", () =>
            {
                var rig = Hosted();
                var from = Given(rig, "town", Header + "world\n\"a\"\t1\nend 1\n");
                var to = Given(rig, "city", Header.Replace("town", "city") + PersonBlock("\"steam:1\"", 1, "junk\n") + "end 1\n");
                var kept = to.Text;
                Has(Data(rig, "town copy-to city confirm"), "error: city already has saved data in this world");
                Has(Data(rig, "town copy-to town confirm"), "error: town already has saved data in this world");
                to.CanSave = false;
                to.Trouble = "city's data is from a newer WobblyScript";
                Has(Data(rig, "town copy-to city confirm"), "error: city's data is from a newer");
                Has(Data(rig, "town copy-to ../x confirm"), "error: no saved data for ../x");
                Check.Equal(kept, to.Text, "the target");
                Check.Equal(0, to.Saves.Count + from.Saves.Count, "saves");
                foreach (var running in new[] { "town", "hills" })
                {
                    rig.Load(running, "");
                    Check.Equal("error: switch both off and load the world again first", Data(rig, "town copy-to hills confirm"), running);
                    rig.S.UnloadAll("world unloading");
                }
                Check.That(!rig.Host.Files.TryGetValue("storage.hills", out var hills) || hills.Text == null, "written");
                return "refused over data, a file that can't be written, and a running pack";
            });

            Add(list, "DA7", () =>
            {
                var rig = Town(out var pack);
                var said = new List<string> { Data(rig, "town"), Data(rig, "town reset all"), Data(rig, "town prune 1") };
                said.Add(Data(rig, "town reset " + Code(rig, "steam") + " confirm"));
                TakeCopies(rig);
                said.Add(Data(rig, "town reset all confirm"));
                var everything = string.Join("\n", said.Concat(rig.Host.Logs).Concat(rig.Host.Feeds));
                foreach (var id in new[] { SteamA, SteamB, "test-pc" })
                    Check.That(everything.IndexOf(id, StringComparison.OrdinalIgnoreCase) < 0, "shows " + id);
                return "no account id in an answer, a log or the feed";
            });

            Add(list, "DA8", () =>
            {
                var rig = Hosted();
                var file = Given(rig, "town", Header + "world\n\"b\"\t1\n\"a\\n\"\t2\nend 1\n");
                Check.Equal("town, the world: 5 B: \"a\\u000a\", \"b\"", Data(rig, "town"), "a pack that isn't installed");
                Has(Data(rig, "town reset world confirm"), "removed the world's values");
                HasNot(file.Text, "world");
                Check.Equal("error: no saved data for city", Data(rig, "city"), "no file");
                Check.Equal("error: no saved data for ../town", Data(rig, "../town reset all confirm"), "not a pack id");
                Check.That(!rig.Host.Files.ContainsKey("storage.../town"), "a file for it");
                foreach (var bad in new[] { "", "town confirm", "town reset", "town reset confirm", "town reset all now", "town drop all", "town prune" })
                    Check.Equal("error: usage: ws data <pack> [reset world|all|<code> | prune <days> | copy-to <new id>]", Data(rig, bad), bad);
                rig.Host.NoFiles = true;
                Check.Equal("error: town's data isn't saved in this world", Data(rig, "town"), "an arcade world");
                Has(Ws(rig, "ws frob"), "| data <pack> ");
                return "works without the pack; wrong words change nothing";
            });

            // The line a preview gives, typed into the console, does it: the toolkit takes "confirm" off the words.
            Add(list, "DA9", () =>
            {
                foreach (var what in new[] { "reset world", "reset 222222", "reset all", "prune 30", "copy-to city" })
                {
                    var rig = Hosted();
                    var file = Given(rig, "town", Header + "world\n\"a\"\t1\n" +
                        PersonBlock("\"steam:222222\"", 31) + "end 2\n");
                    var asked = Data(rig, "town " + what);
                    Has(asked, "To do it: ws data town " + what + " confirm");
                    Check.Equal(0, file.Saves.Count, what + ": saves before confirm");
                    var done = Ws(rig, asked.Substring(asked.IndexOf("ws data", StringComparison.Ordinal)));
                    Has(done, what == "copy-to city" ? "copied the data of town to city" : "removed ");
                }
                return "every command that wants a confirmation";
            });
        }
    }
}
