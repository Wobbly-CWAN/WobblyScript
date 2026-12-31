using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>What scripts save per world and per person (SD).</summary>
    internal static partial class GateCases
    {
        private const string SteamA = "76561190000000001", SteamB = "76561190000000002", EpicA = "0002abcdef0123456789";
        private const string Alice = "players.all()[1].data", P2 = "players.all()[2].data";
        private const string TownMain = "modes.register{ id = 'm', on_start = function() end, " +
            "on_stop = function() storage.set('stopped', true) end }";

        private static Account Signed(string key, uint connection = 1, int seat = 0, bool local = false, string kind = "steam") =>
            new Account { Kind = kind, Key = key, Connection = connection, Seat = seat, Local = local };

        private static Account Unknown(uint connection = 1, int seat = 0, bool local = false) =>
            new Account { Connection = connection, Seat = seat, Local = local };

        private static void Pass(Rig rig, double seconds)
        {
            double until = rig.Host.Time + seconds;
            while (rig.Host.Time < until) rig.Frame();
        }

        /// <summary>A rig whose host, player 1, has the account.</summary>
        private static Rig Hosted(Account account)
        {
            var rig = new Rig();
            rig.Host.Accounts[1] = account;
            Pass(rig, 1.1);
            return rig;
        }

        private static Rig Hosted() => Hosted(Signed(SteamA, local: true));

        private static void Join(Rig rig, uint id, Account account)
        {
            rig.Host.Accounts[id] = account;
            rig.Host.AddPlayer(id, "P" + id, account.Local);
            rig.Frame();
        }

        private static void Leave(Rig rig, uint id)
        {
            rig.Host.RemovePlayer(id);
            rig.Host.Accounts.Remove(id);
            rig.Frame();
        }

        private static string Ask(Rig rig, PackRuntime pack, string expression)
        {
            var value = rig.Eval(pack, "return " + expression);
            Check.That(value != null, expression + " failed: " + rig.LastErrors());
            return value.Type == DataType.Tuple
                ? string.Join(" ", value.Tuple.Select(v => v.ToPrintString())) : value.ToPrintString();
        }

        private static void Do(Rig rig, PackRuntime pack, string code) =>
            Check.That(rig.Eval(pack, code) != null, code + " failed: " + rig.LastErrors());

        private static TestFile FileOf(Rig rig, string pack = "town") => rig.Host.Files["storage." + pack];

        private static StoredPack Stored(Rig rig, string pack = "town") => StorageText.Read(FileOf(rig, pack).Text, pack);

        /// <summary>The world is left and loaded again: the same files.</summary>
        private static PackRuntime Again(Rig rig, string main = "", string id = "town")
        {
            rig.S.UnloadAll("world unloading");
            foreach (var file in rig.Host.Files.Values) file.Reopen();
            return rig.Load12(id, main);
        }

        private static void Storage12(List<GateCase> list)
        {
            Add(list, "SD1", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                foreach (var data in new[] { "storage", Alice })
                {
                    string dot = data == "storage" ? data + "." : data + ":";
                    Check.Equal("true", Ask(rig, pack, dot + "set('a', { n = 1 })"), data + " set");
                    Check.Equal("1", Ask(rig, pack, dot + "get('a').n"), data + " get");
                    Check.Equal("1", Ask(rig, pack, dot + "get('a', 5).n"), data + " get with a fallback");
                    Check.Equal("5", Ask(rig, pack, dot + "get('b', 5)"), data + " fallback");
                    Check.Equal("nil", Ask(rig, pack, dot + "get('b')"), data + " nothing");
                    Check.Equal("true", Ask(rig, pack, dot + "remove('a')"), data + " remove");
                    Check.Equal("false", Ask(rig, pack, dot + "remove('a')"), data + " remove again");
                    Check.Equal("nil", Ask(rig, pack, dot + "get('a')"), data + " removed");
                    Check.Equal("true", Ask(rig, pack, data + ".is_saved"), data + " is_saved");
                }
                Do(rig, pack, "local t = { n = 1 } storage.set('t', t) t.n = 2 storage.get('t').n = 3 assert(storage.get('t').n == 1) return 1");
                Check.Equal("player.data", Ask(rig, pack, "tostring(" + Alice + ")"), "tostring");
                return "set, get, remove on both";
            });

            Add(list, "SD2", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Do(rig, pack, "storage.set('hill', 1) " + Alice + ":set('hill', 2) return 1");
                Refuses(rig, pack, "storage.set('hill', nil)",
                    "storage.set(\"hill\") got nil: check the value first, or use storage.remove(\"hill\")");
                Refuses(rig, pack, "storage.set('hill')", "or use storage.remove(\"hill\")");
                Refuses(rig, pack, Alice + ":set('hill', nil)",
                    "player.data:set(\"hill\") got nil: check the value first, or use player.data:remove(\"hill\")");
                Check.Equal("1", Ask(rig, pack, "storage.get('hill')"), "the old value");
                Check.Equal("2", Ask(rig, pack, Alice + ":get('hill')"), "the old value of the player");
                const string name = "(a name of 1 to 100 characters)";
                Refuses(rig, pack, "storage.set('', 1)", "bad argument #1 to 'storage.set' " + name);
                Refuses(rig, pack, "local _ = storage.get(1)", "bad argument #1 to 'storage.get' " + name);
                Refuses(rig, pack, "storage.remove(string.rep('k', 101))", "bad argument #1 to 'storage.remove' " + name);
                Refuses(rig, pack, "local _ = " + Alice + ":get()", "bad argument #1 to 'player.data:get' " + name);
                Refuses(rig, pack, Alice + ".get('a')", "call it with ':' like player.data:get(key)");
                Refuses(rig, pack, "storage:get('a')", "call it with '.' like storage.get(...)");
                Refuses(rig, pack, Alice + ":set('a', 1, 2)", "player.data.set takes 2 arguments, got 3");
                Refuses(rig, pack, "local _ = " + Alice + ".keys", "player.data has no member 'keys'");
                Refuses(rig, pack, Alice + ".is_saved = true", "player.data.is_saved can't be set");
                Refuses(rig, pack, "storage.is_saved = true", "storage.is_saved can't be set");
                Refuses(rig, pack, "storage.set('f', print)", "storage.set(\"f\"): a function can't be saved");
                Refuses(rig, pack, Alice + ":set('p', players.all()[1])", "player.data:set(\"p\"): a player can't be saved");
                Check.Equal("true", Ask(rig, pack, "storage.set(string.rep('k', 100), 1)"), "100 characters");
                return "nil and bad keys are refused, the old value stays";
            });

            Add(list, "SD3", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Do(rig, pack, "for i = 1, 100 do storage.set('n', i) end return 1");
                var file = FileOf(rig);
                Pass(rig, 0.85);
                Check.Equal(0, file.Saves.Count, "saves before a second");
                Pass(rig, 0.2);
                Check.Equal(1, file.Saves.Count, "saves after a second");
                Check.That(file.Text.Contains("\"n\"\t100\n"), "not the last value: " + file.Text);
                Pass(rig, 2);
                Check.Equal(1, file.Saves.Count, "nothing changed");
                Do(rig, pack, "storage.set('n', 101) return 1");
                Pass(rig, 1.1);
                Check.That(file.Text.Contains("\"n\"\t101\n"), "the block wasn't made again: " + file.Text);
                Do(rig, pack, "storage.set('big', string.rep('x', 262000)) storage.set('more', string.rep('x', 1000)) return 1");
                int saves = file.Saves.Count;
                Pass(rig, 9.5);
                Check.Equal(saves, file.Saves.Count, "a big file is written less often");
                Pass(rig, 1);
                Check.Equal(saves + 1, file.Saves.Count, "after 10 s");
                return "handed over after 1 s, a big file after 10 s";
            });

            Add(list, "SD4", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", TownMain);
                Do(rig, pack, "storage.set('a', 1) return 1");
                pack = Again(rig, TownMain);
                Check.Equal("1", Ask(rig, pack, "storage.get('a')"), "after the world was left");
                rig.S.RequestMode("town:m");
                rig.Run(5);
                Do(rig, pack, "storage.set('a', 2) return 1");
                int saves = FileOf(rig).Saves.Count;
                rig.S.RequestMode("none");
                rig.Frame();
                Check.Equal(saves + 1, FileOf(rig).Saves.Count, "handed over when the mode ends");
                Check.That(FileOf(rig).Text.Contains("\"stopped\"\ttrue\n"), "without what on_stop set");
                Do(rig, pack, "storage.set('a', 3) return 1");
                var old = pack.Storage;
                rig.S.UnloadAll("reload");
                saves = FileOf(rig).Saves.Count;
                old.Set(old.World, "late", "1");
                old.HandOver();
                Check.Equal(saves, FileOf(rig).Saves.Count, "a closed storage wrote");
                pack = rig.Load12("town", "");
                Check.Equal("3 nil", Ask(rig, pack, "storage.get('a'), storage.get('late')"), "after ws reload");
                Do(rig, pack, "storage.set('a', 4) return 1");
                pack.Fault("too slow");
                Check.That(FileOf(rig).Text.Contains("\"a\"\t4\n"), "a pack dropped for an error lost its value");
                return "mode end, reload, reopened world, dropped pack";
            });

            Add(list, "SD5", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town",
                    "players.left:connect(function(p) p.data:set('bye', 1) task.delay(10, function() p.data:set('later', 2) end) end)\n" +
                    "modes.register{ id = 'm', on_start = function() end, " +
                    "on_stop = function() players.all()[1].data:set('end', 3) end }");
                Join(rig, 2, Signed(SteamB, 2));
                rig.S.RequestMode("town:m");
                rig.Run(5);
                Leave(rig, 2);
                Pass(rig, 11);
                Again(rig);
                var people = Stored(rig).People;
                Check.Equal("\"bye\",\"later\"", string.Join(",", people.Where(p => p.Values.ContainsKey("bye"))
                    .SelectMany(p => p.Values.Keys).OrderBy(k => k).Select(k => "\"" + k + "\"")), "the one who left");
                Check.That(people.Any(p => p.Values.ContainsKey("end")), "what on_stop set as the world was left");
                return "players.left, later, on_stop";
            });

            Add(list, "SD6", () =>
            {
                var rig = Hosted();
                var a = rig.Load12("a", "");
                var b = rig.Load12("b", "");
                Do(rig, a, "storage.set('k', 'of a') " + Alice + ":set('k', 'of a') return 1");
                Do(rig, b, "storage.set('k', 'of b') " + Alice + ":set('k', 'of b') return 1");
                Check.Equal("of a of a", Ask(rig, a, "storage.get('k'), " + Alice + ":get('k')"), "a");
                Check.Equal("of b of b", Ask(rig, b, "storage.get('k'), " + Alice + ":get('k')"), "b");
                Pass(rig, 1.1);
                var one = Stored(rig, "a").People.Single().Ids;
                var other = Stored(rig, "b").People.Single().Ids;
                Check.That(one.Count == 2 && one.All(i => i.Length >= 35) && !one.Intersect(other).Any(),
                    "ids: " + string.Join(",", one) + " and " + string.Join(",", other));
                return "two packs, two files, two sets of ids";
            });

            Add(list, "SD7", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                var first = FileOf(rig);
                Do(rig, pack, "storage.set('world', 1) " + Alice + ":set('world', 1) return 1");
                rig.S.UnloadAll("world unloading");
                Check.That(first.Text.Contains("\"world\"\t1\n"), "world 1 lost it: " + first.Text);
                rig.Host.Files.Clear();
                pack = rig.Load12("town", "");
                Check.Equal("nil nil", Ask(rig, pack, "storage.get('world'), " + Alice + ":get('world')"), "world 2");
                Do(rig, pack, "storage.set('two', 2) return 1");
                int saves = first.Saves.Count;
                Pass(rig, 2);
                Check.Equal(saves, first.Saves.Count, "world 1 is written again");
                Check.That(!FileOf(rig).Text.Contains("\"world\"\t"), "world 1 in world 2's file");
                return "nothing crosses from one world to the next";
            });

            Add(list, "SD8", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "players.joined:connect(function(p) if not first and p.name == 'P2' then first = p end end)");
                Join(rig, 2, Signed(SteamB, 2));
                Do(rig, pack, P2 + ":set('coins', 7) return 1");
                Leave(rig, 2);
                Check.Equal("7 true", Ask(rig, pack, "first.data:get('coins'), first.data.is_saved"), "after they left");
                Join(rig, 3, Signed(SteamB, 3));
                Check.Equal("7", Ask(rig, pack, P2 + ":get('coins')"), "the new number");
                Do(rig, pack, P2 + ":set('coins', 8) return 1");
                Check.Equal("8", Ask(rig, pack, "first.data:get('coins')"), "the old player value");
                // Asked for the first time after they left, and after the account was gone.
                Join(rig, 4, Unknown(4, 0, true));
                Do(rig, pack, "gone = players.find('P4') return 1");
                Leave(rig, 4);
                Pass(rig, 1.1);
                Check.Equal("true true", Ask(rig, pack, "gone.data:set('x', 1), gone.data.is_saved"), "read again after leaving");
                return "the same data under a new number";
            });

            Add(list, "SD9", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Signed(SteamB, 2, 0));
                Join(rig, 3, Signed(SteamB, 2, 1));
                Do(rig, pack, "local p = players.all() p[2].data:set('who', 'first') p[3].data:set('who', 'guest') return 1");
                Check.Equal("first guest", Ask(rig, pack, "players.all()[2].data:get('who'), players.all()[3].data:get('who')"), "two seats");
                Check.Equal("true", Ask(rig, pack, "players.all()[3].data.is_saved"), "the guest's is saved");
                // Seats that weren't told apart.
                Join(rig, 4, Signed(EpicA, 3, 0, kind: "epic"));
                Join(rig, 5, Signed(EpicA, 3, 0, kind: "epic"));
                Do(rig, pack, "local p = players.all() p[4].data:set('who', 'four') return 1");
                Check.Equal("nil false", Ask(rig, pack, "players.all()[5].data:get('who'), players.all()[5].data.is_saved"), "the second one");
                Do(rig, pack, "players.all()[5].data:set('who', 'five') return 1");
                Check.Equal("four five", Ask(rig, pack, "players.all()[4].data:get('who'), players.all()[5].data:get('who')"), "apart");
                Pass(rig, 1.1);
                Check.Equal(1, rig.Host.LogCount("can't be told apart"), "log lines");
                Check.That(!FileOf(rig).Text.Contains("five"), "the second one was saved");
                // The same account on another connection: the old player is still going away.
                Join(rig, 6, Signed(EpicA, 4, 0, kind: "epic"));
                Check.Equal("four true", Ask(rig, pack, "players.all()[6].data:get('who'), players.all()[6].data.is_saved"), "rejoin");
                return "seats apart; one seat twice isn't saved twice";
            });

            Add(list, "SD10", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Do(rig, pack, Alice + ":set('mine', 'A') return 1");
                rig.S.UnloadAll("world unloading");
                // The Crossplay exe on the same PC, then no account, then another Steam account.
                rig.Host.Accounts[1] = Signed(EpicA, local: true, kind: "epic");
                pack = Again(rig);
                Check.Equal("A true", Ask(rig, pack, Alice + ":get('mine'), " + Alice + ".is_saved"), "on Epic");
                rig.S.UnloadAll("world unloading");
                rig.Host.Accounts[1] = Unknown(local: true);
                pack = Again(rig);
                Check.Equal("A true", Ask(rig, pack, Alice + ":get('mine'), " + Alice + ".is_saved"), "without an account");
                rig.S.UnloadAll("world unloading");
                rig.Host.Accounts[1] = Signed(SteamB, local: true);
                pack = Again(rig);
                Check.Equal("nil", Ask(rig, pack, Alice + ":get('mine')"), "another Steam account");
                Do(rig, pack, Alice + ":set('mine', 'B') return 1");
                rig.S.UnloadAll("world unloading");
                rig.Host.Accounts[1] = Unknown(local: true);
                pack = Again(rig);
                Check.Equal("B", Ask(rig, pack, Alice + ":get('mine')"), "without an account, after B");
                rig.S.UnloadAll("world unloading");
                rig.Host.Accounts[1] = Signed(SteamA, local: true);
                pack = Again(rig);
                Check.Equal("A", Ask(rig, pack, Alice + ":get('mine')"), "the first one back");
                rig.S.UnloadAll("world unloading");
                rig.Host.Accounts[1] = Unknown(local: true);
                pack = Again(rig);
                Check.Equal("A", Ask(rig, pack, Alice + ":get('mine')"), "without an account, the last one's");
                return "one person on one PC keeps their data";
            });

            Add(list, "SD11", () =>
            {
                foreach (var kind in new[] { "steam", "epic" })
                {
                    var rig = Hosted();
                    var pack = rig.Load12("town", "");
                    Do(rig, pack, Alice + ":set('mine', 'A') return 1");
                    rig.S.UnloadAll("world unloading");
                    // B hosts a copy of the world.
                    rig.Host.PcKey = "another pc";
                    var b = Signed(kind == "steam" ? SteamB : EpicA, local: true, kind: kind);
                    if (kind == "steam")
                    {
                        rig.Host.Accounts[1] = Unknown(local: true);
                        pack = Again(rig);
                        Check.Equal("nil", Ask(rig, pack, Alice + ":get('mine')"), "B without an account");
                        Do(rig, pack, Alice + ":set('mine', 'B') return 1");
                        rig.S.UnloadAll("world unloading");
                    }
                    rig.Host.Accounts[1] = b;
                    pack = Again(rig);
                    Check.Equal(kind == "steam" ? "B" : "nil", Ask(rig, pack, Alice + ":get('mine')"), "B with an account, " + kind);
                    Do(rig, pack, Alice + ":set('mine', 'B') return 1");
                    Join(rig, 2, Signed(SteamA, 2));
                    Check.Equal("A", Ask(rig, pack, P2 + ":get('mine')"), "A joins B");
                }
                return "a copy of a world gives nobody else's data";
            });

            Add(list, "SD12", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Unknown(2));
                Check.Equal("true 3 false", Ask(rig, pack, P2 + ":set('c', 3), " + P2 + ":get('c'), " + P2 + ".is_saved"), "by IP");
                Pass(rig, 2);
                Check.That(FileOf(rig).Saves.Count == 0, "written: " + FileOf(rig).Text);
                Leave(rig, 2);
                Join(rig, 3, Unknown(3));
                Check.Equal("nil", Ask(rig, pack, P2 + ":get('c')"), "the next visit");
                return "kept for the visit only";
            });

            Add(list, "SD13", () =>
            {
                const string kept = "wobblyscript storage 1\npack other\nsalt " + Salt + "\nworld\n\"a\"\t1\nend 1\n";
                foreach (var what in new[] { "can't save", "not loaded", "another pack's", "no file at all" })
                {
                    var rig = Hosted();
                    var file = new TestFile();
                    if (what != "no file at all") rig.Host.Files["storage.town"] = file;
                    if (what == "can't save") file.CanSave = false;
                    if (what == "not loaded") file.IsLoaded = false;
                    if (what == "another pack's") file.Text = kept;
                    rig.Host.NoFiles = what == "no file at all";
                    var pack = rig.Start(Rig.Dir12("town", "log.info('main ran')"));
                    Pass(rig, 4.8);
                    Check.Equal(what != "not loaded", rig.Host.Logged("main ran"), what + ": the main chunk before 5 s");
                    Pass(rig, 0.4);
                    Check.That(rig.Host.Logged("main ran"), what + ": no main chunk after 5 s");
                    file.IsLoaded = file.CanSave = true;
                    Check.Equal("true 1 false", Ask(rig, pack, "storage.set('a', 1), storage.get('a'), storage.is_saved"), what);
                    Check.Equal("true false", Ask(rig, pack, Alice + ":set('a', 1), " + Alice + ".is_saved"), what + ", a player");
                    Pass(rig, 40);
                    rig.S.UnloadAll("world unloading");
                    Check.Equal(0, file.Saves.Count, what + ": saves");
                    const string unloaded = "town's saved data didn't load; nothing is saved in this world";
                    int told = what == "not loaded" ? 1 : 0;
                    Check.Equal(told + " " + told,
                        rig.Host.Feeds.Count(f => f.Contains(unloaded)) + " " + rig.Host.Logs.Count(l => l.Contains(unloaded)), what + ": feed, log");
                    if (what == "another pack's")
                        Check.Equal(1, rig.Host.Feeds.Count(f => f.Contains("belongs to another pack")), "told the host");
                }
                return "nothing is ever written; the main chunk starts after 5 s";
            });

            Add(list, "SD14", () =>
            {
                var rig = Hosted();
                rig.Host.Files["storage.town"] = new TestFile
                    { IsLoaded = false, Text = "wobblyscript storage 1\npack town\nsalt " + Salt + "\nworld\n\"a\"\t41\nend 1\n" };
                var pack = rig.Start(Rig.Dir12("town", "log.info('read ' .. storage.get('a'))"));
                Pass(rig, 1);
                Check.That(!rig.Host.Logged("read "), "didn't wait");
                FileOf(rig).IsLoaded = true;
                rig.Run(2);
                Check.That(rig.Host.Logged("read 41"), rig.LastErrors());
                Check.Equal("true", Ask(rig, pack, "storage.is_saved"), "is_saved");
                return "the main chunk waits and reads on its first line";
            });

            Add(list, "SD15", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Signed(SteamB, 2));
                Do(rig, pack, "storage.set('w', 1) " + P2 + ":set('coins', 5) return 1");
                rig.S.UnloadAll("world unloading");
                var file = FileOf(rig);
                file.Text = file.Text.Replace("\"coins\"\t5\n", "\"coins\"\t5\nbroken\n").Replace("\"w\"\t1\n", "\"w\"\t{\n");
                int at = file.Text.IndexOf("person ", StringComparison.Ordinal);
                string person = file.Text.Substring(at, file.Text.IndexOf("end ", StringComparison.Ordinal) - at);
                string world = file.Text.Substring(file.Text.IndexOf("world\n", StringComparison.Ordinal), at - file.Text.IndexOf("world\n", StringComparison.Ordinal));
                pack = Again(rig);
                Join(rig, 3, Signed(SteamB, 3));
                Check.Equal("nil true", Ask(rig, pack, P2 + ":get('coins'), " + P2 + ".is_saved"), "starts new");
                Check.Equal("nil false", Ask(rig, pack, "storage.get('w'), storage.is_saved"), "the world's");
                Do(rig, pack, "storage.set('w', 2) " + P2 + ":set('coins', 9) return 1");
                Pass(rig, 1.1);
                Check.That(file.Text.Contains(person), "the person's block changed: " + file.Text);
                Check.That(file.Text.Contains(world) && !file.Text.Contains("\"w\"\t2"), "the world block changed: " + file.Text);
                pack = Again(rig);
                Join(rig, 4, Signed(SteamB, 4));
                Check.Equal("9", Ask(rig, pack, P2 + ":get('coins')"), "the new block next time");
                Check.That(rig.Host.Logged("(person block 1)"), "no number in the log");
                Check.That(rig.Host.Feeds.Any(f => f.Contains("one person can't be read")), "the host wasn't told");
                return "unreadable blocks stay word for word";
            });

            Add(list, "SD16", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Do(rig, pack, Alice + ":set('a', string.rep('x', 200000)) return 1");
                Check.That(!rig.Host.Feeds.Any(f => f.Contains("for one person")), "warned below 80%");
                Do(rig, pack, Alice + ":set('b', string.rep('x', 20000)) return 1");
                Check.Equal(1, rig.Host.Feeds.Count(f => f.Contains("214 of 256 KB for one person")), "warned at 80%");
                Check.Equal("false too much data", Ask(rig, pack, Alice + ":set('c', string.rep('x', 100000))"), "person");
                Check.Equal("false too much data", Ask(rig, pack, "storage.set('c', string.rep('x', 262143))"), "one value");
                Check.Equal("false too much data", Ask(rig, pack, Alice + ":set('b', string.rep('x', 100000))"), "a bigger value");
                Check.Equal("20000 nil", Ask(rig, pack, "#" + Alice + ":get('b'), " + Alice + ":get('c')"), "the old value");
                Check.Equal("true", Ask(rig, pack, Alice + ":set('a', 'small')"), "smaller");
                Check.Equal("true", Ask(rig, pack, Alice + ":set('c', string.rep('x', 100000))"), "then there is room");
                // More than the limit in the file: making it smaller still works.
                Pass(rig, 31);
                var stored = Stored(rig);
                var over = stored.People.Single();
                over.Values["b"] = over.Values["c"] = over.Values["d"] = "\"" + new string('x', 200000) + "\"";
                over.Text = null;
                rig.S.UnloadAll("world unloading");
                FileOf(rig).Text = string.Concat(StorageText.Pieces(stored));
                pack = Again(rig);
                Check.Equal("true", Ask(rig, pack, Alice + ":set('b', 'small')"), "smaller, while over the limit");
                Do(rig, pack, Alice + ":remove('d') " + Alice + ":set('c', string.rep('x', 100000)) " + Alice + ":set('b', string.rep('x', 20000)) return 1");
                for (int i = 0; i < 40; i++)
                    if (Ask(rig, pack, "storage.set('v" + i + "', string.rep('x', 260000))") != "true")
                    {
                        Check.Equal(31, i, "values until the pack was full");
                        Check.Equal(1, rig.Host.Feeds.Count(f => f.Contains("of 8 MB in this world") && f.Contains("ws data town prune 90")),
                            "warned");
                        Check.Equal("nil", Ask(rig, pack, "storage.get('v31')"), "nothing of the refused one");
                        Check.Equal("true", Ask(rig, pack, "storage.set('v0', 1)"), "smaller");
                        Check.Equal("true", Ask(rig, pack, "storage.set('v31', string.rep('x', 200000))"), "then there is room");
                        return "256 KB a person, 8 MB a pack";
                    }
                throw new GateFailure("the pack never was full");
            });

            Add(list, "SD17", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                var file = FileOf(rig);
                file.Refuse = 2;
                Do(rig, pack, "storage.set('a', 1) return 1");
                Pass(rig, 1.1);
                Check.Equal(0, file.Saves.Count, "saves");
                Pass(rig, 4.5);
                Check.Equal(1, file.Refuse, "tried again before 5 s");
                Pass(rig, 6);
                Check.Equal(1, file.Saves.Count, "saved in the end");
                Check.Equal(1, rig.Host.LogCount("wasn't taken"), "log lines");
                return "tried again every 5 s";
            });

            Add(list, "SD18", () =>
            {
                var rig = Hosted();
                var pack = rig.Load("old", "storage = { n = 1 }");
                Check.Equal("1 nil", Ask(rig, pack, "storage.n, players.all()[1].data"), "a 1.1 pack");
                Check.Equal(0, rig.Host.Files.Count, "a file was opened");
                return "packs from before 1.2 are as they were";
            });

            Add(list, "SD19", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Signed(EpicA, 2, kind: "epic"));
                Join(rig, 3, Signed(EpicA, 2, kind: "epic"));
                Do(rig, pack, "for _, p in ipairs(players.all()) do p.data:set('a', 1) log.info(tostring(p.data), p.data:get('a'), p) end return 1");
                var seen = Ask(rig, pack, "players.all()[1].id, players.all()[1].name, tostring(players.all()[1].data)");
                FileOf(rig).Trouble = "town's data can't be written to the disk right now";
                Pass(rig, 1.1);
                rig.Host.Accounts[1] = default;
                pack = Again(rig);
                var everything = string.Join("\n", rig.Host.Logs.Concat(rig.Host.Feeds).Concat(rig.Host.Banners.Select(b => b.Text))) +
                    seen + FileOf(rig).Text;
                foreach (var id in new[] { SteamA, EpicA, "test-pc" })
                    Check.That(everything.IndexOf(id, StringComparison.OrdinalIgnoreCase) < 0, "shows " + id);
                return "no account id in a log, the feed, a script or the file";
            });

            Add(list, "SD20", () =>
            {
                const string main = "modes.register{ id = 'm', on_start = function()\n" +
                    "  for _, p in ipairs(players.all()) do\n" +
                    "    local role = p.data:get('role') or 'police'\n" +
                    "    p.data:set('role', role) p.data:set('coins', p.data:get('coins', 0) + 5)\n" +
                    "    p.data:set('tint', p.data:get('tint') or color.blue) p:tint(p.data:get('tint'))\n" +
                    "    log.info(role .. ' ' .. p.data:get('coins') .. ' ' .. tostring(p.data:get('tint') == color.blue))\n" +
                    "  end\nend }";
                var rig = Hosted();
                for (int game = 1; game <= 2; game++)
                {
                    if (game == 1) rig.Load12("town", main);
                    else Again(rig, main);
                    rig.S.RequestMode("town:m");
                    rig.Run(5);
                    Check.That(rig.Host.Logged("police " + game * 5 + " true"), "game " + game + ": " + rig.LastErrors());
                }
                return "coins, role and colour are there the second time";
            });

            Add(list, "SD21", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Signed(SteamB, 2));
                Do(rig, pack, "local _ = " + P2 + ":get('a') " + P2 + ":remove('a') return 1");
                Pass(rig, 3);
                Leave(rig, 2);
                rig.S.UnloadAll("world unloading");
                Check.Equal(0, FileOf(rig).Saves.Count, "saves");
                return "a visit leaves no file";
            });

            Add(list, "SD22", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Join(rig, 2, Signed(SteamB, 2));
                Do(rig, pack, P2 + ":set('a', 1) return 1");
                rig.S.UnloadAll("world unloading");
                var file = FileOf(rig);
                var today = Stored(rig).People.Single().Day;
                file.Text = file.Text.Replace(today, "2000-01-01");
                Leave(rig, 2);
                Again(rig);
                Join(rig, 3, Signed(SteamB, 3));
                Pass(rig, 2.1);
                Check.Equal(today, Stored(rig).People.Single().Day, "the day");
                int saves = file.Saves.Count;
                Pass(rig, 3);
                Check.Equal(saves, file.Saves.Count, "written once");
                return "the day somebody was there is saved without a script asking";
            });

            Add(list, "SD23", () =>
            {
                foreach (var asked in new[] { 3.0, 0.5 })
                {
                    var rig = Hosted();
                    var pack = rig.Load12("town", "");
                    var other = rig.Load12("other", "");
                    Join(rig, 2, Unknown(2));
                    Pass(rig, Math.Min(asked, 2));
                    if (asked < 2)
                        Check.Equal("nil", Ask(rig, pack, P2 + ":get('a')"), "asked early");
                    rig.Host.Accounts[2] = Signed(SteamB, 2);
                    Pass(rig, asked < 2 ? 2 : 1.1);
                    Check.Equal(asked < 2 ? "true false" : "true true", Ask(rig, pack, P2 + ":set('a', 1), " + P2 + ".is_saved"),
                        "asked at " + asked);
                    Check.Equal(asked < 2 ? "false" : "true", Ask(rig, other, P2 + ".is_saved"), "another pack, asked at " + asked);
                }
                return "an account known late counts until a pack has asked";
            });

            Add(list, "SD24", () =>
            {
                var rig = Hosted();
                var pack = rig.Load12("town", "");
                Do(rig, pack, "storage.set('a', 1) return 1");
                Pass(rig, 1.1);
                var file = FileOf(rig);
                file.Trouble = "town's data can't be written to the disk right now";
                Pass(rig, 3);
                Check.Equal(1, rig.Host.Feeds.Count(f => f == file.Trouble), "told once");
                file.Trouble = null;
                Pass(rig, 3);
                Check.Equal(1, rig.Host.Feeds.Count(f => f == "town's data is saved again"), "told that it works again");
                Check.That(file.Text.Contains("\"a\"\t1\n"), "the value");
                return "one line when it fails, one when it works again";
            });
        }
    }
}
