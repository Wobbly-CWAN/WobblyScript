using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // One queue of moves per player.
    internal static partial class GateCases
    {
        // What packs, made with these runtimes, share: player 2 as p, in a scope of each pack that stays, and a done that
        // logs the move's x.
        private sealed class Movers
        {
            public readonly Rig Rig = new Rig();
            private readonly Dictionary<string, (PackRuntime Pack, Scope Scope)> packs = new Dictionary<string, (PackRuntime, Scope)>();

            public TestHost Host => Rig.Host;

            public Movers(params (string Id, string Runtime)[] wanted)
            {
                Host.AddPlayer(2, "Bob", false);
                foreach (var (id, runtime) in wanted)
                {
                    Rig.Approved.Add(id + "/players.control");
                    var pack = Rig.Start(Rig.Dir12(id, "", Permits("players.control"), runtime));
                    Check.That(pack != null, id + " didn't start: " + Rig.Last.Reason);
                    packs[id] = (pack, Open(pack, "moves"));
                    Run(id, "p = players.all()[2] function told(x) return function(_, ok, why) log.info('done', x, ok, why) end end " +
                        "function go(x) return p:teleport(position.new(x, 0, 0), { done = told(x) }) end");
                }
            }

            public PackRuntime Pack(string id) => packs[id].Pack;

            public void Run(string id, string code) => In(Rig, packs[id].Pack, packs[id].Scope, code);

            public void Answer(string status = null)
            {
                Host.Moves.Last()(status);
                Rig.Idle();
            }

            public string Asked => string.Join(" ", Host.Teleports.Select(t => t.X));

            public string Done => string.Join("; ", Host.Logs.Where(l => l.Contains("] done ")).Select(l => l.Substring(l.IndexOf("] done ", StringComparison.Ordinal) + 7)));

            // Frames for this long; the time of every ask of the game in them.
            public List<double> Asks(double seconds)
            {
                var times = new List<double>();
                for (double end = Host.Time + seconds; Host.Time < end;)
                {
                    int before = Host.Teleports.Count;
                    Rig.Frame();
                    if (Host.Teleports.Count > before) times.Add(Host.Time);
                }
                return times;
            }
        }

        private static string Who(Movers m) => string.Join(" ", m.Host.Teleports.Select(t => t.Id + ":" + t.X));

        private const string StillBusy = "still busy, try again in a moment";

        private static void Said(Rig rig, string line) =>
            Check.That(rig.Host.Logs.Any(l => l.EndsWith("] " + line)), "no line '" + line + "' in: " + Lines(rig));

        private static void Moves12(List<GateCase> list)
        {
            Add(list, "MQ1", () =>
            {
                var m = new Movers(("a", "1.2"), ("b", "1.2"));
                m.Run("a", "log.info('a', go(1))");
                m.Run("b", "log.info('b', go(2))");
                Said(m.Rig, "a true");
                Said(m.Rig, "b true");
                Check.Equal("1", m.Asked, "the second went out early");
                Check.Equal(1, m.Rig.S.Moves.Waiting(m.Pack("b")), "b's waits");
                m.Answer();
                Check.Equal("1 2", m.Asked, "after the first's answer");
                m.Answer();
                Check.Equal("1 true nil; 2 true nil", m.Done, "answers");
                Check.That(!m.Rig.S.Moves.Busy(2), "the queue isn't empty");
                return "one move at a time over two packs";
            });

            Add(list, "MQ2", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Run("a", "go(1) p:respawn({ done = told('r') }) go(3)");
                Check.Equal("1|0", m.Asked + "|" + m.Host.Respawns.Count, "first");
                m.Answer();
                Check.Equal("1|1", m.Asked + "|" + m.Host.Respawns.Count, "second");
                m.Answer();
                Check.Equal("1 3|1", m.Asked + "|" + m.Host.Respawns.Count, "third");
                m.Answer();
                Check.Equal("1 true nil; r true nil; 3 true nil", m.Done, "answers");
                return "in the order asked";
            });

            Add(list, "MQ3", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Host.TeleportsNow = true;
                m.Host.TeleportStatus = "Busy";
                m.Run("a", "go(1)");
                var times = new List<double> { m.Host.Time };
                for (int i = 0; i < 100 && m.Host.Teleports.Count < 3; i++) times.AddRange(m.Asks(Rig.FrameSeconds));
                m.Host.TeleportStatus = null;
                times.AddRange(m.Asks(2));
                Check.Equal(4, m.Host.Teleports.Count, "asks");
                for (int i = 2; i < times.Count; i++)
                    Check.That(times[i] - times[i - 1] >= 0.25 - 1e-9 && times[i] - times[i - 1] < 0.3, "apart " + (times[i] - times[i - 1]));
                Check.Equal("1 true nil", m.Done, "answer");
                return "asked again every 0.25 s until it works";
            });

            Add(list, "MQ4", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Host.TeleportsNow = true;
                m.Host.TeleportStatus = "Busy";
                m.Run("a", "go(1)");
                double asked = m.Host.Time;
                var times = m.Asks(14.5);
                Check.Equal("", m.Done, "given up early");
                times.AddRange(m.Asks(1.5));
                Check.That(times.Last() - asked > 14.5 && times.Last() - asked < 15.3, "last ask after " + (times.Last() - asked));
                Check.Equal("1 false " + StillBusy, m.Done, "answer");
                Check.That(!m.Rig.S.Moves.Busy(2), "still queued");
                return times.Count + " asks in 15 s";
            });

            Add(list, "MQ5", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Run("a", "local n = 0 for i = 1, 20 do if go(i) then n = n + 1 end end log.info('taken', n)");
                Said(m.Rig, "taken 20");
                m.Answer();
                Check.Equal("1 20", m.Asked, "asked");
                m.Answer();
                var done = m.Done.Split(new[] { "; " }, StringSplitOptions.None);
                Check.Equal(string.Join("; ", Enumerable.Range(2, 18).Select(i => i + " false a newer move took its place")),
                    string.Join("; ", done.Where(d => d.Contains("false"))), "replaced");
                Check.Equal(20, done.Length, "answers");

                // only the same scope's teleport: a respawn and another scope's teleport stay
                m.Run("a", "go(21) go(22) p:respawn()");
                m.Run("a", "go(23)");
                In(m.Rig, m.Pack("a"), Open(m.Pack("a"), "other"), "p:teleport(position.new(24, 0, 0))");
                Check.Equal(5, m.Rig.S.Moves.Waiting(m.Pack("a")), "waiting");
                return "a newer teleport takes a waiting one's place";
            });

            Add(list, "MQ6", () =>
            {
                var m = new Movers();
                var pack = m.Rig.Load12("case", "modes.register{ id='m', on_start=function() local p = players.all()[2] " +
                    "for x = 1, 2 do p:teleport(position.new(x, 0, 0), { done = function() log.info('done', x) end }) end end }");
                foreach (var status in new[] { null, "Busy" })
                {
                    m.Host.Teleports.Clear();
                    m.Rig.S.RequestMode("case:m");
                    m.Rig.Run(3);
                    Check.Equal(2, m.Rig.S.Moves.Waiting(pack), "one running, one waiting");
                    m.Rig.S.RequestMode("none");
                    m.Rig.Run(3);
                    Check.Equal(1, m.Rig.S.Moves.Waiting(pack), "the started one stays");
                    m.Answer(status);
                    m.Rig.Run(40);
                    Check.Equal("1", m.Asked, "asked after the mode ended");
                    Check.Equal("", m.Done, "answered after the mode ended");
                    Check.That(!m.Rig.S.Moves.Busy(2), "still queued");
                }
                return "a mode's end drops what waits";
            });

            Add(list, "MQ7", () =>
            {
                var m = new Movers(("a", "1.2"), ("b", "1.2"));
                m.Run("a", "go(1)");
                m.Run("b", "go(2)");
                var late = m.Host.Moves.Last();
                m.Host.RemovePlayer(2);
                m.Rig.Run(20);
                Check.Equal("1 false player left; 2 false player left", m.Done, "answers");
                Check.That(!m.Rig.S.Moves.Busy(2), "still queued");

                m.Host.AddPlayer(2, "Bob", false);
                m.Rig.Run(20);
                m.Run("a", "p = players.all()[2] go(3)");
                m.Run("b", "p = players.all()[2] go(4)");
                // the game's own answer comes after the player is back and moving again: it isn't the new move's
                late("TargetLeft");
                m.Rig.Idle();
                Check.Equal("1 false player left; 2 false player left", m.Done, "an old answer ended a new move");

                // the world is left
                late = m.Host.Moves.Last();
                m.Rig.S.StopAll("world unloading", false);
                Check.That(!m.Rig.S.Moves.Busy(2), "kept after the world");
                late(null);
                m.Rig.Run(3);
                Check.Equal("1 false player left; 2 false player left", m.Done, "answered after the world");
                return "";
            });

            Add(list, "MQ8", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Run("a", "go(1) p:respawn({ done = told('r') }) go(3)");
                m.Host.TeleportsNow = true;
                m.Host.RespawnAnswers.Enqueue(null);
                m.Host.Moves[0](null);
                Check.Equal("1|0", m.Asked + "|" + m.Host.Respawns.Count, "started inside the answer");
                m.Rig.Frame();
                Check.Equal("1|1", m.Asked + "|" + m.Host.Respawns.Count, "one frame");
                m.Rig.Frame();
                Check.Equal("1 3|1", m.Asked + "|" + m.Host.Respawns.Count, "two frames");
                m.Rig.Idle();
                Check.Equal("1 true nil; r true nil; 3 true nil", m.Done, "answers");
                return "an answer before the call returns keeps the order";
            });

            Add(list, "MQ9", () =>
            {
                var m = new Movers(("old", "1.1"), ("a", "1.2"));
                m.Run("old", "function go(x) return p:teleport(x, 0, 0, { done = told(x) }) end");
                m.Run("a", "go(1)");
                m.Run("old", "log.info('old', go(2))");
                Said(m.Rig, "old false busy");
                m.Answer();

                // its own move is passed the game's busy at once, and a 1.2 pack waits behind it
                m.Run("old", "go(3)");
                m.Run("a", "go(4)");
                m.Answer("Busy");
                m.Rig.Run(40);
                Check.Equal("1 3 4", m.Asked, "asked");
                Check.Equal("1 true nil; 3 false busy", m.Done, "answers");
                return "a pack before 1.2 never waits";
            });

            Add(list, "MQ10", () =>
            {
                var m = new Movers(("a", "1.2"));
                m.Host.TeleportThrows = true;
                m.Run("a", "log.info('first', go(1))");
                Said(m.Rig, "first false not available right now");
                m.Host.TeleportThrows = false;
                m.Run("a", "log.info('next', go(2))");
                Said(m.Rig, "next true");
                Check.Equal("2", m.Asked, "the next one");

                // one that was waiting hears it through done, and the one after goes out
                m.Run("a", "p:respawn({ done = told('r') }) go(3)");
                m.Host.RespawnThrows = true;
                m.Answer();
                Check.Equal("2 true nil; r false not available right now", m.Done, "answers");
                Check.Equal("2 3", m.Asked, "the one after");
                return "an exception ends that move only";
            });

            Add(list, "MQ11", () =>
            {
                var m = new Movers(("a", "1.2"), ("b", "1.2"));
                foreach (var id in new[] { "a", "b", "a", "b", "a", "b", "a", "b" }) m.Run(id, "log.info('taken', go(1))");
                m.Run("a", "log.info('ninth', go(9))");
                Said(m.Rig, "ninth false too many at once");
                Check.Equal(8, m.Rig.S.Moves.Waiting(m.Pack("a")) + m.Rig.S.Moves.Waiting(m.Pack("b")), "per player");

                m = new Movers(("a", "1.2"));
                for (uint id = 3; id <= 65; id++) m.Host.AddPlayer(id, "P" + id, false);
                m.Rig.Run(20);
                m.Run("a", "all = players.all() at = position.new(0, 0, 0) n = 0 for i = 1, 63 do if all[i]:teleport(at) then n = n + 1 end end " +
                    "log.info('moved', n, all[1]:teleport(at)) log.info('full', all[64]:teleport(at)) log.info('replaced', all[1]:teleport(at))");
                Said(m.Rig, "moved 63 true");
                Said(m.Rig, "full false too many at once");
                Said(m.Rig, "replaced true");
                return "8 moves of a player, 64 of a pack";
            });

            // A mode with these, started: player 2 has a move under way (1) and, when two, one that waits (2).
            (Movers M, PackRuntime Pack) Ending(bool two, string onStop, params (string Id, string Runtime)[] others)
            {
                var m = new Movers(others);
                m.Rig.Approved.Add("case/players.control");
                var pack = m.Rig.Load12("case", "local function go(p, x) return p:teleport(position.new(x, 0, 0), { done = function() log.info('done', x) end }) end " +
                    "modes.register{ id='m', on_start=function() local p = players.all()[2] go(p, 1) " + (two ? "go(p, 2) " : "") + "end, " +
                    "on_stop=function() " + onStop + " end }", Permits("players.control"));
                m.Rig.S.RequestMode("case:m");
                m.Rig.Run(3);
                return (m, pack);
            }

            void End(Movers m)
            {
                m.Rig.S.RequestMode("none");
                m.Rig.Run(3);
            }

            Add(list, "MQ12", () =>
            {
                var (m, pack) = Ending(false, "for _, p in ipairs(players.all()) do log.info('home', go(p, 9)) end");
                m.Host.AddPlayer(3, "Cat", false);
                m.Rig.Run(20);
                End(m);
                Check.Equal("2:1 1:9 3:9", Who(m), "asked at the end");
                Check.Equal(3, m.Rig.Host.Logs.Count(l => l.EndsWith("] home true")), "answers of the calls");
                m.Host.Moves[0](null);
                m.Rig.Run(40);
                Check.Equal("2:1 1:9 3:9 2:9", Who(m), "after the first's answer");
                foreach (var answer in m.Host.Moves.Skip(1).ToList()) answer(null);
                m.Rig.Run(3);
                Check.Equal("", m.Done, "done after the mode ended");
                Check.That(!m.Rig.S.Moves.Busy(2) && m.Rig.S.Moves.Waiting(pack) == 0, "still queued");
                return "on_stop's moves go out, also behind one that is under way";
            });

            Add(list, "MQ13", () =>
            {
                var (m, pack) = Ending(true, "go(players.all()[2], 9)");
                End(m);
                m.Answer();
                m.Rig.Run(3);
                Check.Equal("1 9", m.Asked, "the waiting one");
                // another mod is moving them: asked again, although the mode is over
                m.Answer("Busy");
                m.Rig.Run(40);
                Check.Equal("1 9 9", m.Asked, "not asked again");
                m.Answer();
                Check.Equal("", m.Done, "done after the mode ended");
                Check.That(!m.Rig.S.Moves.Busy(2), "still queued");

                // also when on_stop says nothing about that player
                (m, pack) = Ending(true, "log.info('stopped')");
                End(m);
                m.Answer();
                m.Rig.Run(3);
                Check.Equal("1", m.Asked, "the waiting one, with an on_stop");
                return "what waited is dropped, what on_stop asked for isn't";
            });

            Add(list, "MQ14", () =>
            {
                var (m, pack) = Ending(true, "local p = players.all()[2] go(p, 8) p:respawn() log.info('last', go(p, 9))", ("b", "1.2"));
                m.Run("b", "go(3)");
                End(m);
                Said(m.Rig, "last true");
                Check.Equal(2, m.Rig.S.Moves.Waiting(pack), "the started one and one from on_stop");
                m.Answer();
                m.Rig.Run(3);
                Check.Equal("1 3", m.Asked, "another pack's move was replaced");
                m.Answer();
                m.Rig.Run(3);
                Check.Equal("1 3 9|0", m.Asked + "|" + m.Host.Respawns.Count, "asked");
                return "one move per player from on_stop, the last one";
            });
        }
    }
}
