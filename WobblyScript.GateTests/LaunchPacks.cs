using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // The packs of 1.1.0's in-game run. LT1 the Vote Kick copy differs from the shipped pack in the named lines only, and votes as
    // the run needs. LT2 every test pack loads and does its words. LT3 none of them bans. LT4 no section id twice. LT6 the
    // night mode twice in a row. Not named GateCases*: the in-game self-test has none of the sources LT4 reads.
    internal static partial class GateCases
    {
        private static void Written(Action<string> body)
        {
            var root = Path.Combine(Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                body(root);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void WriteEveryPack(string root)
        {
            TestPacks.Write(root);
            TestPacks.WriteStage8(root);
            TestPacks.WriteGone(root);
            TestPacks.WriteHold(root);
            TestPacks.WriteNew(root);
            TestPacks.WriteSteps(root);
            TestPacks.WriteStrictPack(root);
            TestPacks.WriteTier1(root);
            TestPacks.WriteTwoPc(root);
            Check.That(TestPacks.WriteTag(root) == null, "the Tag copy wasn't written");
            Check.That(TestPacks.WriteLoad(root, 1, 1) == null, "the load pack wasn't written");
        }

        private static PackDir OnDisk(string root, string id) => new FolderSource(root).List().Single(d => d.Id == id);

        /// <summary>A test pack on a rig with the three permissions approved, running and with no warning.</summary>
        private static PackRuntime Started(Rig rig, string root, string id)
        {
            foreach (var grant in TestPacks.Tier1Grants) rig.Approved.Add(id + "/" + grant);
            var pack = rig.Start(OnDisk(root, id));
            Check.That(pack != null, id + " didn't start: " + rig.Last.Reason);
            rig.Idle();
            Quiet(rig, id);
            return pack;
        }

        private static void Quiet(Rig rig, string what)
        {
            var wrong = rig.Host.Logs.Where(l => !l.StartsWith("Info")).Take(3).ToList();
            Check.That(wrong.Count == 0 && rig.Reports.Count == 0, what + ": " + string.Join(" | ", wrong));
        }

        private static void Advance(Rig rig, double seconds)
        {
            double end = rig.Host.Time + seconds - 0.01;
            while (rig.Host.Time < end)
            {
                rig.Host.Time += 0.1 - Rig.FrameSeconds;
                rig.Frame();
            }
        }

        /// <summary>Types a command as the player, and returns the last log line holding the part.</summary>
        private static string Answer(Rig rig, string line, string part, uint player = 1)
        {
            rig.Host.Logs.RemoveAll(l => l.Contains(part));
            rig.S.Commands.Run(line.Split(' '), player, false, true, out bool error);
            Check.That(!error, "the command was refused: " + line);
            Advance(rig, 0.5);
            var found = rig.Host.Logs.LastOrDefault(l => l.Contains(part));
            Check.That(found != null, line + ": no \"" + part + "\": " + rig.LastErrors());
            return found.Substring(found.IndexOf(part, StringComparison.Ordinal));
        }

        private static void SelfTestModules(Rig rig)
        {
            var grant = rig.Module("test.grant", 1, "test.use", "the self-test's module");
            grant.Event("ping");
            grant.Function("go", c => c.Return(ScriptValue.Of(1.0)));
            foreach (var name in new[] { "nop", "mark", "make" }) grant.Function(name, c => { });
            grant.Function("thing", c => c.Return(ScriptValue.Of("thing")));
            grant.Function("read", c => c.Return(ScriptValue.Of("thing")));
            grant.Function("who", c => c.Return(ScriptValue.Of("who")));
            foreach (var major in new[] { 1, 2 })
            {
                var admin = rig.Module("test.admin", major);
                admin.Event("ping");
                admin.Function("version", c => c.Return(ScriptValue.Of((double)major)));
            }
            rig.S.Modules.Register(new ModuleDef { Name = "test.cs", Major = 1, Owner = "testmod", Needs = SessionNeeds.CustomServers });
        }

        // ---- LT1

        /// <summary>H1 (0) and H2 (1) on the host's PC, C (2) and G (3) on the client's, with the shipped pack and the copy.</summary>
        private static VoteGame TwoPcVote(string root)
        {
            var g = new VoteGame(4);
            g.Ht.Pc[1] = 0;
            g.Ht.Pc[2] = g.Ht.Pc[3] = 5;
            g.Ht.Guests.Add(1);
            g.Ht.Guests.Add(3);
            var why = TestPacks.WriteVote(root);
            Check.That(why == null, why);
            g.Rig.Approved.Add(TestPacks.Vote + "/" + FakeHt.Grant);
            var copy = g.Rig.Start(OnDisk(root, TestPacks.Vote));
            Check.That(copy != null, "the copy didn't start: " + g.Rig.Last.Reason);
            g.Rig.Idle();
            g.Pack = copy;
            return g;
        }

        private static void VoteCopy(string root)
        {
            var why = TestPacks.WriteVote(root);
            Check.That(why == null, why);
            var shipped = VotePack().Memory;
            var dir = Path.Combine(root, TestPacks.Vote);
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(dir.Length + 1).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal).ToList();
            Check.Equal(string.Join(" ", shipped.Keys.OrderBy(f => f, StringComparer.Ordinal)), string.Join(" ", files), "the files");

            string[] Lines(byte[] bytes) => Encoding.UTF8.GetString(bytes).Split('\n');
            var changed = new List<string>();
            foreach (var file in files)
            {
                var was = Lines(shipped[file]);
                var now = Lines(File.ReadAllBytes(Path.Combine(dir, file)));
                Check.Equal(was.Length, now.Length, file + ": lines");
                for (int i = 0; i < was.Length; i++)
                    if (was[i] != now[i]) changed.Add(file + ": " + was[i].Trim() + " => " + now[i].Trim());
            }
            // Written out again here, so a change to the table in TestPacks alone doesn't pass.
            const string main = "server/main.lua: ";
            var named = new[]
            {
                main + "local pcs, of, count = electorate(target_pc, emoting) => local pcs, of, count = electorate({ target }, emoting)",
                main + "local together = pc_of(p) => local together = p.is_on_host_pc and pc_of(p) or { p }",
                main + "id = \"votekick\", => id = \"tvotekick\",",
                main + "commands.register{ id = \"yes\", help = \"Votes yes in the running vote\", who = \"everyone\", run = function(player) answer(player, true) end }"
                    + " => commands.register{ id = \"tyes\", help = \"Votes yes in the running vote\", who = \"everyone\", run = function(player) answer(player, true) end }",
                main + "commands.register{ id = \"no\", help = \"Votes no in the running vote\", who = \"everyone\", run = function(player) answer(player, false) end }"
                    + " => commands.register{ id = \"tno\", help = \"Votes no in the running vote\", who = \"everyone\", run = function(player) answer(player, false) end }",
                main + "id = \"votecancel\", => id = \"tvotecancel\",",
                "wobblyscript.json: \"id\": \"votekick\", => \"id\": \"" + TestPacks.Vote + "\",",
            };
            Check.Equal(string.Join("\n", named.OrderBy(l => l, StringComparer.Ordinal)),
                string.Join("\n", changed.OrderBy(l => l, StringComparer.Ordinal)), "the changed lines");
        }

        static partial void LaunchPacks(List<GateCase> list)
        {
            // Every pack the self-test writes for 1.2 loads, with fakes for the mods' modules it uses. Not Host Tools' two
            // (Bridge, the Vote Kick copy) and not the 1.1 manual's examples.
            Add(list, "SP1", () =>
            {
                int packs = 0;
                Written(root =>
                {
                    WriteEveryPack(root);
                    var not = new Dictionary<string, (PackState State, string Reason)>
                    {
                        [TestPacks.Needs] = (PackState.NotLoaded, "needs a CustomServers session (test.cs)"),
                        ["Bad Id"] = (PackState.Refused, "id"),
                        [TestPacks.LoadCall] = (PackState.Refused, "server/main.lua:1: timer.after is called task.delay since 1.2"),
                    };
                    foreach (var dir in new FolderSource(root).List())
                    {
                        var rig = new Rig();
                        SelfTestModules(rig);
                        foreach (var grant in TestPacks.Tier1Grants.Concat(new[] { "test.use" })) rig.Approved.Add(dir.Id + "/" + grant);
                        var pack = rig.Start(dir);
                        rig.Idle();
                        Advance(rig, 0.5);
                        var info = pack?.Info ?? rig.Last;
                        if (dir.Id == TestPacks.Bad || not.ContainsKey(dir.Id))
                        {
                            var want = not[dir.Id == TestPacks.Bad ? "Bad Id" : dir.Id];
                            Check.Equal(want.State, info.State, dir.Id);
                            Check.That(info.Reason.Contains(want.Reason), dir.Id + ": " + info.Reason);
                        }
                        else
                        {
                            Check.That(info.State == PackState.Running, dir.Id + ": " + info.State + " " + info.Reason);
                            Quiet(rig, dir.Id);
                        }
                        Check.That(dir.Id == TestPacks.Gone || !rig.Host.Logged("must not run"), dir.Id + " ran");
                        packs++;
                    }
                });
                return packs + " packs";
            });

            // No pack that ships with WobblyScript, its manual or its tests is held up by the scan for old names.
            Add(list, "OS7", () =>
            {
                var assembly = typeof(Rig).Assembly;
                int files = 0;
                void Scan(string pack, IEnumerable<PackFile> sources)
                {
                    var read = sources.ToList();
                    files += read.Count;
                    Check.Equal("", string.Join(" & ", OldNameScan.Run(read)), pack);
                }
                foreach (var pack in assembly.GetManifestResourceNames()
                    .Where(n => (n.StartsWith("packs/") || n.StartsWith("examples/")) && n.EndsWith(".lua"))
                    .GroupBy(n => n.Substring(0, n.IndexOf('/', n.IndexOf('/') + 1))))
                    Scan(pack.Key, pack.Select(n => new PackFile { Path = n, Source = Embedded(n) }));
                var readme = Examples(Embedded("README.md"));
                for (int i = 0; i < readme.Count; i++)
                    Scan("README example " + (i + 1), readme[i].Files.Select(f => new PackFile { Path = f.Key, Source = f.Value }));
                Written(root =>
                {
                    WriteEveryPack(root);
                    foreach (var dir in Directory.GetDirectories(root))
                        if (Path.GetFileName(dir) != TestPacks.LoadCall)
                            Scan(Path.GetFileName(dir), Directory.GetFiles(dir, "*.lua", SearchOption.AllDirectories)
                                .Select(f => new PackFile { Path = f, Source = File.ReadAllText(f) }));
                });
                return files + " files";
            });

            Add(list, "LT1", () =>
            {
                Written(VoteCopy);
                Check.That(TestPacks.Changed("a a", new[] { ("a", "b") }, out var twice) == null && twice != null, "a text there twice was changed");
                Check.That(TestPacks.Changed("a", new[] { ("c", "b") }, out var none) == null && none != null, "a missing text passed");

                // V4: one vote per PC, the last answer wins.
                Written(root =>
                {
                    var g = TwoPcVote(root);
                    g.Cmd(0, "tvotekick P3");
                    Check.That(g.Heard.Last().StartsWith("Vote: kick P3?"), "start: " + g.Heard.LastOrDefault());
                    g.Emote(1, true);
                    g.Run(6);
                    Check.That(g.Heard.Last().StartsWith("Kick P3? 1 yes, 0 no, 2 yes needed."), "after H2's thumb: " + g.Heard.Last());
                    g.Cmd(0, "tno");
                    Check.Equal("Vote failed, 0 of 2 needed.", g.Last(), "after H1's no");
                    Check.Equal(0, g.Ht.Kicks.Count, "kicks");
                    g.Clean();
                });
                // V5: C's thumb counts, and only G leaves.
                Written(root =>
                {
                    var g = TwoPcVote(root);
                    g.Cmd(0, "tvotekick P3");
                    g.Emote(2, true);
                    g.Run(6);
                    Check.That(g.Heard.Last().StartsWith("Kick P3? 1 yes, 0 no, 2 yes needed."), "after C's thumb: " + g.Heard.Last());
                    g.Cmd(0, "tyes");
                    Check.Equal("P3 was voted out, 2 to 0.", g.Last(), "result");
                    var k = g.Ht.Kicks.Single();
                    Check.Equal("3 player", k.Id + " " + k.Scope, "the kick");
                    g.Clean();
                });
                // The host's players stay out of its reach: that rule isn't one of the changed lines.
                Written(root =>
                {
                    var g = TwoPcVote(root);
                    g.Cmd(2, "tvotekick P1");
                    Check.Equal("You can't vote out the host's players.", g.LastTold(2), "the host's guest");
                    g.Cmd(2, "tvotekick P0");
                    Check.Equal("You can't vote out the host's players.", g.LastTold(2), "the host");
                    Check.Equal(0, g.Heard.Count, "a vote started");
                    g.Clean();
                });
                return "the named lines only; V4 0 of 2, V5 2 to 0";
            });

            Add(list, "LT2", () =>
            {
                Written(root =>
                {
                    TestPacks.WriteTier1(root);
                    var rig = new Rig();
                    var host = rig.Host;
                    host.Session = SessionKind.CustomGame;
                    host.BodyIds[1] = 1;
                    host.NewBody(1);
                    host.FreeSpots.Add(new Vec3 { X = 1, Y = 2, Z = 3 });
                    host.TeleportsNow = true;
                    var pack = Started(rig, root, TestPacks.Tier1);
                    string T(string words, string part) => Answer(rig, "t1 " + words, "t1 " + part);

                    // Nine, for a second row, where the burst and the vehicle cap let that many through.
                    int nine = Math.Min(9, Math.Min(Limits.MaxVehicles, Limits.SpawnBurst));
                    Check.Equal("t1 many golf_cart " + nine + " nil", T("many golf_cart " + nine + " 100 1 200", "many"), "many");
                    Check.Equal(string.Join(" ", Enumerable.Range(0, nine).Select(i => (100 + 5 * (i % 8)) + "," + (200 + 5 * (i / 8)))),
                        string.Join(" ", host.Objects.Values.Where(o => o.Alive).Select(o => o.X + "," + o.Z)), "rows of 8, 5 m apart");
                    // The words and answers Stage14.cs and Stage15.cs ask for.
                    T("area circle yard 1 3 5", "area yard true");
                    T("area box room 100 2 0 4 4 4 45", "area room true");
                    Check.Equal("t1 inside yard 1", T("inside yard", "inside"), "inside");
                    Check.Equal("t1 who yard 1", T("who yard", "who"), "who");
                    host.Logs.Clear();
                    host.Place(1, 100, 2, 0);
                    Advance(rig, 1);
                    Check.That(host.Logged("t1 left yard 1") && host.Logged("t1 entered room 1"), "area events: " + rig.LastErrors());
                    T("unarea", "unarea");
                    Check.Equal("t1 areafill " + Limits.MaxAreas + " too many at once", T("areafill " + (Limits.MaxAreas + 1), "areafill"), "areafill");
                    Check.Equal("t1 cleared 0", T("clear", "cleared"), "clear");
                    host.RespawnAnswers.Enqueue(null);
                    Check.Equal("t1 respawn true", T("respawn", "respawn "), "respawn");
                    Check.That(host.Logged("t1 respawndone true nil"), "respawndone: " + rig.LastErrors());
                    Advance(rig, Limits.RespawnGapSeconds);
                    host.RespawnAnswers.Enqueue(null);
                    Check.Equal("t1 respawn true", T("respawnat 5 2 5 1", "respawn "), "respawnat");
                    Check.Equal(5f, host.Respawns.Last().At.Value.X, "where");
                    Check.Equal("t1 tell 1 true", T("tell 1 WS2 3 up 8", "tell"), "tell");
                    Advance(rig, 5);
                    Check.Equal("WS2 3 up 8", host.Banners.Last(b => b.Target == 1).Text, "the order");
                    T("tell all hello there", "tell all true");
                    Check.Equal("t1 shake true", T("shake 1 0.2", "shake "), "shake");
                    Advance(rig, 3);        // past the gap between shakes, where there still is one
                    T("shake2 1 0.2", "shake2 true nil ");
                    Check.Equal("t1 spots 1 nil", T("spots 1", "spots"), "spots");
                    T("hourtwice 11 12", "hourtwice true nil true nil");
                    Check.Equal(12.0, host.HourNow.Value, "the hour");
                    Check.Equal(PackState.Running, pack.Info.State, "tier1");
                    Quiet(rig, "tier1");
                });

                Written(root =>
                {
                    var main = TestPacks.WriteStrictPack(root).Split('\n').ToList();
                    int Line(string mark)
                    {
                        Check.Equal(1, main.Count(l => l.Contains(mark)), mark);
                        return main.FindIndex(l => l.Contains(mark)) + 1;
                    }
                    var rig = new Rig();
                    var pack = Started(rig, root, TestPacks.StrictId);
                    Advance(rig, 2);
                    rig.Expect("server/main.lua:" + Line("-- in timer"));
                    rig.Expect("has no member");
                    rig.Host.BodyIds[1] = 1;
                    Advance(rig, 1);
                    rig.Host.States[(1, PlayerState.Dead)] = true;
                    Advance(rig, 1);
                    rig.Host.States[(1, PlayerState.Dead)] = false;
                    rig.Host.BodyIds[1] = 2;
                    Advance(rig, 1);
                    rig.Expect("server/main.lua:" + Line("-- in handler"));
                    rig.S.Commands.Run(new[] { "tstrict", "1", "2", "3" }, 1, false, true, out bool error);
                    Advance(rig, 1);
                    rig.Expect("server/main.lua:" + Line("-- in command"));
                    rig.Expect("call it with ':' like object:teleport(position)");
                    int ticks = rig.Host.LogCount("strict tick");
                    Advance(rig, 3);
                    Check.That(rig.Host.LogCount("strict tick") > ticks, "it stopped ticking");
                    Check.Equal(PackState.Running, pack.Info.State, "strict");
                });

                Written(root =>
                {
                    var why = TestPacks.WriteTag(root);
                    Check.That(why == null, why);
                    var rig = new Rig();
                    rig.Host.Session = SessionKind.CustomGame;
                    Started(rig, root, TestPacks.TagTest);
                });

                // The load, at what a pack may have, and then with a blocked place.
                int cars = Limits.MaxVehicles, balls = Math.Min(Limits.MaxObjects, Limits.MaxObjectsAll) - cars;
                Written(root =>
                {
                    Check.That(TestPacks.WriteLoad(root, Limits.MaxVehicles + 1, 0) != null, "too many vehicles written");
                    Check.That(TestPacks.WriteLoad(root, cars, balls + 1) != null, "too many things written");
                    var why = TestPacks.WriteLoad(root, cars, balls);
                    Check.That(why == null, why);
                    var rig = new Rig();
                    var pack = Started(rig, root, TestPacks.LoadPack);
                    Answer(rig, "load base 100 1 200", "load base");
                    rig.Host.SpawnAnswers.Enqueue("blocked");
                    rig.S.RequestMode(TestPacks.LoadKey);
                    Advance(rig, 1.0 * (cars + balls) / Limits.SpawnsPerSecond + 5);
                    Check.That(rig.Host.Logged("load placed " + cars + " " + balls), "not all placed: " +
                        rig.Host.Logs.LastOrDefault(l => l.Contains("load ")) + " " + rig.LastErrors());
                    Check.Equal(cars + balls, rig.Host.AliveObjects, "things");
                    var again = rig.Host.Objects[cars + 1];     // the first one's second try
                    Check.Equal("golf_cart", again.Row.Id, "what moved");
                    Check.Equal((100 + 6 * (cars % 8)) + "," + (200 + 6 * (cars / 8)), again.X + "," + again.Z, "the next free place");
                    rig.S.RequestMode("none");
                    Advance(rig, 2);
                    Check.Equal(0, rig.Host.AliveObjects, "left after the mode");
                    Check.Equal(PackState.Running, pack.Info.State, "load");
                    Quiet(rig, "load");
                });
                return "tier1's words, strict, tag, load " + cars + " + " + balls;
            });

            Add(list, "LT2E", () =>
            {
                foreach (var heading in new[] { "" }.Concat(TestPacks.ExampleHeadings))
                    Written(root =>
                    {
                        var why = TestPacks.WriteExamplePack(root, heading);
                        Check.That(why == null, why);
                        var rig = new Rig();
                        rig.Things.Clear();
                        rig.Things.AddRange(RealThings());
                        var host = rig.Host;
                        host.BodyIds[1] = 1;
                        host.NewBody(1);
                        host.RespawnAnswers.Enqueue(null);
                        var pack = Started(rig, root, TestPacks.ExampleId);
                        Advance(rig, 3);
                        if (heading == "areas.circle")
                        {
                            // The example's ring: into it, from far off.
                            host.Place(1, 800, 32, -11);
                            Advance(rig, 1);
                            host.Place(1, 300, 32, -11);
                            Advance(rig, 1);
                            Check.That(host.Logged("ex entered"), "no ex entered: " + rig.LastErrors());
                        }
                        Advance(rig, 2);
                        if (heading == "task.spawn")
                            Check.That(new[] { 3, 2, 1 }.All(i => host.Logged("starting in " + i)), "no countdown lines");
                        Check.Equal(PackState.Running, pack.Info.State, heading);
                        Quiet(rig, heading);
                    });
                Written(root =>
                {
                    Check.That(TestPacks.WriteExamplePack(root, "no.such") != null, "a missing example passed");
                });
                return TestPacks.ExampleHeadings.Length + " examples";
            });

            Add(list, "LT2H", () =>
            {
                Written(root =>
                {
                    TestPacks.WriteBridge(root);
                    var rig = new Rig();
                    rig.Host.Session = SessionKind.CustomGame;
                    var ht = FakeHt.Add(rig);
                    ht.Module.Event("kicked");       // the fake has only what Vote Kick uses
                    Started(rig, root, TestPacks.Bridge);
                    ht.Emote(1, ht.Up);
                    var action = new ScriptTable();
                    action["name"] = ScriptValue.Of("Ann");
                    action["by"] = ScriptValue.Of("script x");
                    action["reason"] = ScriptValue.Of("why");
                    ht.Module.Raise("kicked", ScriptValue.Of(action));
                    Advance(rig, 1);
                    Check.That(rig.Host.Logged("b emote 1 Thumbs Up"), "emote: " + rig.LastErrors());
                    Check.That(rig.Host.Logged("b kicked Ann script x why"), "kicked: " + rig.LastErrors());
                    Check.Equal("b pc 1 101", Answer(rig, "b pc 1", "b pc"), "pc");
                    Check.Equal("b thumbs Thumbs Up / Thumbs Down", Answer(rig, "b thumbs", "b thumbs"), "thumbs");
                    Quiet(rig, "bridge");
                });

                Written(root =>
                {
                    var why = TestPacks.WriteTag(root);
                    Check.That(why == null, why);
                    why = TestPacks.WriteVote(root);
                    Check.That(why == null, why);
                    var rig = new Rig();
                    rig.Host.Session = SessionKind.CustomGame;
                    FakeHt.Add(rig);
                    Started(rig, root, TestPacks.TagTest);
                    rig.Approved.Add(TestPacks.Vote + "/" + FakeHt.Grant);
                    Started(rig, root, TestPacks.Vote);
                });
                return "bridge, vote";
            });

            Add(list, "LT3", () =>
            {
                int files = 0;
                Written(root =>
                {
                    TestPacks.WriteTier1(root);
                    TestPacks.WriteStrictPack(root);
                    TestPacks.WriteBridge(root);
                    Check.That(TestPacks.WriteTag(root) == null && TestPacks.WriteVote(root) == null, "a copy wasn't written");
                    Check.That(TestPacks.WriteLoad(root, 1, 1) == null, "the load pack wasn't written");
                    var texts = Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(File.ReadAllText).ToList();
                    texts.AddRange(TestPacks.ExampleHeadings.Select(TestPacks.ExampleCode));
                    foreach (var text in texts)
                    {
                        var ban = Regex.Match(text, @"hosttools\.ban\s*\(|[.:]ban\s*\(");
                        Check.That(!ban.Success, "a ban call: " + ban.Value);
                    }
                    files = texts.Count;
                });
                return files + " texts, no ban";
            });

            Add(list, "LT4", () =>
            {
                var assembly = typeof(GateCases).Assembly;
                var ids = new List<string>();
                foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("selftest/", StringComparison.Ordinal)))
                    using (var reader = new StreamReader(assembly.GetManifestResourceStream(name)))
                        ids.AddRange(Regex.Matches(reader.ReadToEnd(), "\\bRun\\(\\s*\"([^\"]+)\"\\s*,\\s*\"")
                            .Cast<Match>().Select(m => m.Groups[1].Value));
                Check.That(ids.Count > 0, "no Run(\"id\", \"name\", ...) in the self-test");
                var twice = ids.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
                Check.That(twice.Count == 0, "used twice: " + string.Join(" ", twice));
                return ids.Count + " section ids";
            });

            Add(list, "LT6", () =>
            {
                Written(root =>
                {
                    TestPacks.WriteTier1(root);
                    var rig = new Rig();
                    var host = rig.Host;
                    Started(rig, root, TestPacks.Tier1);
                    host.HourNow = 12;
                    void Night(int count)
                    {
                        rig.S.RequestMode(TestPacks.NightKey);
                        Advance(rig, 0.3);
                        Check.Equal(count, host.LogCount("t1 night true"), "start " + count + ": " +
                            host.Logs.LastOrDefault(l => l.Contains("t1 night")));
                        Check.Equal(23.0, host.HourNow.Value, "night " + count);
                    }
                    void Off()
                    {
                        rig.S.RequestMode("none");
                        Advance(rig, 0.1);
                        Check.Equal(12.0, host.HourNow.Value, "put back");
                    }
                    Night(1);
                    Advance(rig, 2);
                    Off();
                    Night(2);       // at once: the restore must neither be refused nor use up the gap
                    Advance(rig, 2);
                    Off();
                    Advance(rig, 2);
                    Night(3);
                    Off();
                });
                return "three nights, two of them back to back";
            });
        }
    }
}
