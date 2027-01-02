using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Control: which mode has it (ControlRule), the start from free roam that waits, and when the switch is called (ModeHold).
    internal static partial class GateCases
    {
        private static string Controls(Rig rig, int from = 0) =>
            string.Join(" ", rig.Host.Controls.Skip(from).Select(c => c.Mode == null ? "free" : c.Pack + ":" + c.Mode.Id));

        private static void Until(Rig rig, Func<bool> done, string what, int frames = 2000)
        {
            for (int i = 0; i < frames && !done(); i++) rig.Frame();
            Check.That(done(), what + " never came; " + rig.LastErrors());
        }

        // Runs until the line is logged and returns that frame.
        private static int FrameOf(Rig rig, string line, int frames = 2000)
        {
            Until(rig, () => Lines(rig, line) > 0, line, frames);
            return rig.Frames;
        }

        // "game" with the modes a and b, and "manager", which may start them.
        private static (Modded M, PackRuntime Game, PackRuntime Manager) Controlled(string manager = "")
        {
            var m = new Modded(Pack13("game", SaysMap("a") + SaysMap("b"), Manifest13Modes("a", "b")),
                Pack13("manager", manager, Permits("modes.start")));
            m.Rig.Approved.Add("manager/modes.start");
            var game = m.On("game");
            var other = m.On("manager");
            m.Rig.Idle();
            m.News();
            return (m, game, other);
        }

        // The mode has run and left; it may still have control.
        private static void Ended(Rig rig) => Until(rig, () => rig.S.ActiveMode == null, "the end");

        // One mode "m" with this on_start; returns how long after the mode's end control went, measured from the last frame that
        // still had the mode.
        private static void FreeAfterEnd(string what, string onStart)
        {
            var rig = new Rig();
            var pack = rig.Start(Rig.Dir("case", "modes.register{ id = 'm', on_start = function() print('on_start') " + onStart + " end }",
                "", "1.3"));
            Check.That(pack != null, what + ": didn't start");
            rig.Idle();
            rig.S.RequestMode("case:m");
            FrameOf(rig, "on_start");
            Until(rig, () => rig.S.ActiveMode == null, what + ": the end");
            double last = rig.Host.Time - Rig.FrameSeconds;
            Until(rig, () => Controls(rig).EndsWith("free"), what + ": free roam");
            double gap = rig.Host.Controls.Last().At - last;
            Check.That(gap >= 1.0 - 1e-9 && gap <= 1.1, what + ": free after " + gap + " s");
            Check.Equal("case:m free", Controls(rig), what);
        }

        private sealed class FakeControl : IControl
        {
            public readonly List<string> Calls = new List<string>();
            public bool Refuse, Raises;
            public ModeHold Hears;
            public Func<double> Now = () => 0;
            public bool Available { get; set; } = true;
            public bool Active { get; set; }
            public string Holder { get; set; }

            public bool Begin(ModeDecl mode, string pack)
            {
                Calls.Add("begin " + pack + ":" + mode.Id + " " + Now());
                if (Raises) Hears.Heard();
                return Active = !Refuse;
            }

            public void Change(ModeDecl mode, string pack) => Calls.Add("change " + pack + ":" + mode.Id);

            public void End()
            {
                Calls.Add("end");
                Active = false;
            }
        }

        private sealed class Switching
        {
            public readonly FakeControl Switch = new FakeControl();
            public readonly List<string> Feeds = new List<string>();
            public readonly ModeHold Hold;
            public double Time;
            private static readonly ModeDecl A = new ModeDecl { Id = "a", Name = "Race" }, B = new ModeDecl { Id = "b", Name = "Tag" };

            public Switching()
            {
                Hold = new ModeHold(Switch, Feeds.Add, () => Time);
                Switch.Hears = Hold;
                Switch.Now = () => Time;
            }

            public void Want(string id) => Hold.Want(id == null ? null : id == "a" ? A : B, id == null ? null : "p");
            public string Calls => string.Join("|", Switch.Calls);

            // Once a second from <c>from</c> to <c>to</c>.
            public void Seconds(int from, int to)
            {
                for (int t = from; t <= to; t++)
                {
                    Time = t;
                    Want("a");
                }
            }
        }

        private static void Control14(List<GateCase> list)
        {
            Add(list, "CT1", () =>
            {
                foreach (var way in new[] { "starting", "host", "script" })
                {
                    var (m, _, manager) = Controlled();
                    var rig = m.Rig;
                    if (way == "starting") m.S.StartingMode = "game:a";
                    else if (way == "host") m.S.RequestMode("game:a");
                    else Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:a'))").String, way);
                    int started = FrameOf(rig, "start a", 10);
                    Check.Equal("game:a", Controls(rig), way);
                    Check.Equal(2, started - rig.Host.Controls[0].Frame, way + ": frames from control to on_start");
                }
                return "";
            });

            Add(list, "CT2", () =>
            {
                var (m, _, manager) = Controlled();
                var rig = m.Rig;
                m.S.RequestMode("game:a");
                Play(rig, 3);
                m.S.RequestMode("game:b");
                rig.Frame();
                Check.Equal(1, Lines(rig, "start b"), "the host's switch, at once");
                Play(rig, 3);
                Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:a'))").String, "a script's switch");
                rig.Frame();
                Check.Equal(2, Lines(rig, "start a"), "at once too");
                Check.Equal("game:a game:b game:a", Controls(rig), "no free roam in between");
                // Within the second after a mode's end, control is still ours: nothing to wait for.
                var scope = m.S.ActiveMode.Scope;
                m.S.ActiveMode.Pack.EndScope(scope, "ended", false);
                m.S.ActiveMode = null;
                Play(rig, 0.5);
                m.S.RequestMode("game:b");
                rig.Frame();
                Check.Equal(2, Lines(rig, "start b"), "after an end, at once");
                Check.Equal("game:a game:b game:a game:b", Controls(rig), "still no free roam");
                return "";
            });

            Add(list, "CT3", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("manager/modes.start");
                rig.Host.AddPlayer(2, "Bob", false);
                Started12(rig, "game",
                    "modes.register{ id = 'a', on_start = function() print('start') task.wait(0.3) modes.stop() end } " +
                    "modes.register{ id = 'no', on_start = function() print('start') return false, 'too few' end } " +
                    "modes.register{ id = 'bad', on_start = function() print('start') error('boom') end } ",
                    Manifest13Modes("a", "no", "bad"));
                Started12(rig, "manager",
                    "local order = { 'a', 'a', 'no', 'a', 'a', 'bad', 'a', 'a', 'a', 'a' } local n = 0 " +
                    "local function go() n = n + 1 if order[n] then print('asks', n, modes.start('game:' .. order[n])) " +
                    "else print('over') end end " +
                    "modes.ended:connect(go) task.delay(0.1, go)", Permits("modes.start"));
                Until(rig, () => Lines(rig, "over") > 0, "the tenth end", 4000);
                Check.Equal(10, Lines(rig, "[game] start"), "games");
                Check.That(rig.Host.Controls.All(c => c.Mode != null), "free roam between two games: " + Controls(rig));
                double end = rig.Host.Time;
                Play(rig, 2);
                Check.Equal(1, rig.Host.Controls.Count(c => c.Mode == null), "one free roam: " + Controls(rig));
                Check.That(rig.Host.Controls.Last().Mode == null && rig.Host.Controls.Last().At - end < 1.1, "after the last game");
                return "";
            });

            Add(list, "CT4", () =>
            {
                FreeAfterEnd("finished", "task.wait(0.5) modes.stop('done')");
                FreeAfterEnd("modes.stop", "modes.stop()");
                FreeAfterEnd("early refusal", "return false, 'no'");
                FreeAfterEnd("late refusal", "task.wait(0.5) return false, 'no'");
                FreeAfterEnd("error in on_start", "error('boom')");
                FreeAfterEnd("a fault in a timer", "task.every(0.5, function() while true do end end)");
                return "";
            });

            Add(list, "CT5", () =>
            {
                foreach (var after in new[] { false, true })
                {
                    var (m, _, _) = Controlled();
                    var rig = m.Rig;
                    m.S.RequestMode("game:a");
                    Play(rig, 1);
                    if (after)
                    {
                        Check.That(m.Stop(), "stop");
                        rig.Frame();
                        Check.Equal("game:a free", Controls(rig), "a mod's stop");
                        m.S.RequestMode("game:a");
                        Play(rig, 1);
                        var active = m.S.ActiveMode;
                        active.Pack.EndScope(active.Scope, "ended", false);
                        m.S.ActiveMode = null;
                        Play(rig, 0.5);
                        Check.That(m.S.Rule.InControl, "still in control after the end");
                    }
                    m.S.RequestMode("none");
                    rig.Frame();
                    Check.That(rig.Host.Controls.Last().Mode == null && rig.Host.Controls.Last().Frame == rig.Frames,
                        "None, " + (after ? "0.5 s after a mode" : "in a mode") + ": " + Controls(rig));
                }
                return "";
            });

            Add(list, "CT6", () =>
            {
                foreach (var way in new[] { "StopAll", "UnloadAll", "throwing on_stop" })
                {
                    var rig = new Rig();
                    var pack = Started12(rig, "case", "modes.register{ id = 'm', on_start = function() end, on_stop = function() " +
                        "print('stopped') " + (way == "throwing on_stop" ? "error('boom') " : "") + "end }");
                    SwitchTo(rig, "case:m");
                    Check.Equal("case:m", Controls(rig), way);
                    int stoppedAtFree = -1;
                    rig.Host.Controlled = mode => { if (mode == null) stoppedAtFree = Lines(rig, "] stopped"); };
                    if (way == "UnloadAll") rig.S.UnloadAll("reload");
                    else rig.S.StopAll("world", true);
                    Check.Equal("case:m free", Controls(rig), way + ": before the call returns");
                    Check.That(stoppedAtFree >= 2, way + ": free before the mode's things were gone");
                }
                return "";
            });

            Add(list, "CT7", () =>
            {
                var (m, game, _) = Controlled("modes.ended:connect(function(x, how) print('ended', x.id, how) end)");
                var rig = m.Rig;
                m.S.RequestMode("game:a");
                rig.Frame();
                game.Fault("broke");
                Play(rig, 0.5);
                Check.Equal("game:a", Controls(rig), "control is kept");
                Says(rig, "[manager] ended game:a failed");
                Play(rig, 1);
                Check.Equal("game:a free", Controls(rig), "free after the second");
                Check.Equal(0, Lines(rig, "start a"), "never started");
                return "";
            });

            Add(list, "CT8", () =>
            {
                var (m, _, _) = Controlled();
                var rig = m.Rig;
                m.S.RequestMode("game:a");
                rig.Frame();
                m.S.RequestMode("none");
                rig.Frame();
                Check.Equal("game:a free", Controls(rig), "None: free at once");
                Play(rig, 1);
                Check.Equal(0, Lines(rig, "start a"), "nothing starts");

                m.S.RequestMode("game:a");
                rig.Frame();
                int began = rig.Host.Controls.Last().Frame;
                m.S.RequestMode("game:b");
                Check.Equal(2, FrameOf(rig, "start b", 5) - began, "frames from control to the other's on_start");
                Play(rig, 0.5);
                Check.Equal(0, Lines(rig, "start a"), "the first never starts");
                Check.Equal(1, Lines(rig, "start b"), "the other does");
                Check.Equal("game:a free game:a game:b", Controls(rig), "control stays");
                return "";
            });

            Add(list, "CT9", () =>
            {
                var (m, _, manager) = Controlled();
                var rig = m.Rig;
                Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:a'))").String, "asked");
                rig.Frame();
                Check.Equal("game:a", Controls(rig), "waiting");
                manager.Stop("off", true);
                Play(rig, 1.5);
                Check.Equal(1, Lines(rig, "start a"), "the mode was on already: it starts");
                Check.Equal("game:a", Controls(rig), "and keeps control");
                return "";
            });

            Add(list, "CT10", () =>
            {
                var (m, _, manager) = Controlled();
                var rig = m.Rig;
                const string ask = "local ok, why = modes.start('game:%') return ok and 'true' or why";
                Check.Equal("true", Now(rig, manager, ask.Replace("%", "a")).String, "a");
                rig.Frame();
                double taken = rig.Host.Time;
                Check.Equal(Reasons.ModeRunning, Now(rig, manager, ask.Replace("%", "a")).String, "a waits: running already");
                Check.Equal("true", Now(rig, manager, ask.Replace("%", "b")).String, "b is noted");
                FrameOf(rig, "start a", 5);
                FrameOf(rig, "start b");
                Check.That(Math.Abs(rig.Host.Time - taken - Limits.ModeStartSeconds) < 0.05, "b after " + (rig.Host.Time - taken) + " s");
                Check.Equal("game:a game:b", Controls(rig), "no free roam");
                return "";
            });

            // The follower is a script's start, as Game Manager's is: it was noted, so b's second counts.
            Add(list, "CT11", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("manager/modes.start");
                Started12(rig, "game", SaysMap("a") + "modes.register{ id = 'no', on_start = function() return false, 'no' end }",
                    Manifest13Modes("a", "no"));
                var manager = Started12(rig, "manager", "", Permits("modes.start"));
                rig.S.RequestMode("game:a");
                Play(rig, 1);
                var active = rig.S.ActiveMode;
                active.Pack.EndScope(active.Scope, "ended", false);
                rig.S.ActiveMode = null;
                Play(rig, 0.5);
                Check.Equal("true", Now(rig, manager, "return tostring(modes.start('game:no'))").String, "asked");
                rig.Frame();
                Says(rig, "no didn't start: no");
                Check.That(rig.S.ActiveMode == null, "b refused at once");
                double refused = rig.Host.Time;
                Play(rig, 2);
                Check.Equal("game:a free", Controls(rig), "one free roam");
                var gap = rig.Host.Controls.Last().At - refused;
                Check.That(gap > 0.95 && gap < 1.1, "1 s after b: " + gap);
                return "";
            });

            Add(list, "CT12", () =>
            {
                var (m, _, manager) = Controlled();
                var rig = m.Rig;
                Now(rig, manager, "modes.start('game:a')");
                Play(rig, 0.2);
                m.S.RequestMode("none");
                Play(rig, 0.2);
                int seen = rig.Host.Controls.Count;
                Now(rig, manager, "modes.start('game:a')");
                Play(rig, 1);
                Check.Equal("", Controls(rig, seen), "no control before it's due");
                Play(rig, 1.5);
                Check.Equal("game:a", Controls(rig, seen), "due");
                Check.Equal(2, Lines(rig, "start a"), "started");
                return "";
            });

            Add(list, "CT13", () =>
            {
                var rig = new Rig();
                var held = new Switching();
                held.Switch.Refuse = true;
                rig.Host.Controlled = mode => held.Hold.Want(mode, "game");
                Started12(rig, "game", SaysMap("a"), Manifest13Modes("a"));
                rig.S.RequestMode("game:a");
                rig.Frame();
                int asked = rig.Frames;
                Check.Equal(2, FrameOf(rig, "start a", 5) - asked, "frames");
                return "";
            });

            Add(list, "CT14", () =>
            {
                var rig = new Rig();
                Started12(rig, "game", SaysMap("a"),
                    ", \"modes\": [{ \"id\": \"a\", \"name\": \"a\", \"leave_on\": [\"disasters\", \"building\"] }]");
                SwitchTo(rig, "game:a");
                Check.Equal("disasters,building", string.Join(",", rig.Host.Controls.Single().Mode.LeaveOn), "leave_on");
                string Sentence(params string[] on) => new ModeDecl { Name = "Race", LeaveOn = on.ToList() }.LeavesOn();
                Check.Equal(null, Sentence(), "none");
                Check.Equal("Race leaves disasters on.", Sentence("disasters"), "one");
                Check.Equal("Race leaves disasters and Vehicle Handling on.", Sentence("disasters", "vehicle-handling"), "two");
                Check.Equal("Race leaves disasters, Vehicle Handling and Build Mode and the Map Editor on.",
                    Sentence("disasters", "vehicle-handling", "building"), "three");
                Check.Equal("Race leaves my.thing on.", Sentence("my.thing"), "unknown");
                var kept = new ModeDecl { Name = "Race", LeaveOn = { "disasters", "building" } };
                Check.Equal(kept.LeavesOn(), kept.LeavesOn(), "the list is left as it was");
                return "";
            });

            // A mod's start while its on_start waits: the mode is on, so it ends as any running one does.
            Add(list, "CT15", () =>
            {
                foreach (var way in new[] { "host", "stop", "world", "mod" })
                {
                    var (m, _, _) = Controlled();
                    var rig = m.Rig;
                    Check.Equal("true", m.Go("game:a"), way);
                    rig.Frame();
                    Check.Equal("game:a", Controls(rig), way + ": waiting");
                    if (way == "host") m.S.RequestMode("none");
                    else if (way == "stop") Check.That(m.Stop("enough"), "stop while it waits");
                    else if (way == "world") m.S.StopAll("world gone", true);
                    else Check.Equal("true", m.Go("game:b"), "another mod's start");
                    Play(rig, 1);
                    m.Ends("game:a " + (way == "host" ? "stopped -" : way == "stop" ? "stopped enough" :
                        way == "world" ? "stopped world gone" : "switched -") + " -", way);
                    Check.Equal(0, Lines(rig, "start a"), way + ": nothing starts");
                    Check.Equal(0, Lines(rig, "stop a"), way + ": no on_stop without on_start");
                    Check.Equal(way == "mod" ? 1 : 0, Lines(rig, "start b"), way);
                }
                var started = Controlled().M;
                started.Go("game:a");
                started.Rig.Frame();
                Check.Equal("Map Overlay started a", string.Join("|", started.Rig.Host.Feeds), "in the first frame");
                Play(started.Rig, 0.2);
                Check.Equal("Map Overlay started a", string.Join("|", started.Rig.Host.Feeds), "a mod's start still says so");
                return "";
            });

            // As in 1.2.0: after modes.start and one wait the mode runs, its on_start has run and it can be stopped.
            Add(list, "CT16", () =>
            {
                var rig = new Rig();
                rig.Approved.Add("case/modes.start");
                Started12(rig, "case", "local ready = false modes.register{ id = 'm', on_start = function() ready = true end } " +
                    "task.delay(1, function() modes.start('m') task.wait() " +
                    "print('on', modes.all()[1].is_running, ready, modes.stop('done')) end)", Permits("modes.start"));
                Play(rig, 2);
                Says(rig, "[case] on true true true");
                Check.That(rig.S.ActiveMode == null, "a mode is active");
                return "";
            });

            // Game Manager's line: a player who joins right after the host's pick finds that mode running.
            Add(list, "CT17", () =>
            {
                var (m, _, _) = Controlled("players.joined:connect(function() for _, x in ipairs(modes.all()) do " +
                    "if x.is_running then return end end modes.start('game:b') end)");
                var rig = m.Rig;
                m.S.RequestMode("none");
                Play(rig, 3);
                int before = Lines(rig, "start b");
                m.S.RequestMode("game:a");
                rig.Frame();
                rig.Host.AddPlayer(7, "Late", false);
                rig.S.RaisePlayer("players.joined", 7, rig.Host.PlayerById(7).Value);
                Play(rig, 3);
                Check.Equal("game:a", m.S.ActiveMode?.Key, "the host's pick stays");
                Check.Equal(before, Lines(rig, "start b"), "b didn't start");
                return "";
            });

            Add(list, "HK1", () =>
            {
                var h = new Switching();
                for (int i = 0; i < 100; i++) h.Want("a");
                Check.Equal("begin p:a 0", h.Calls, "one Begin");
                return "";
            });

            Add(list, "HK2", () =>
            {
                var h = new Switching();
                h.Want("a");
                h.Want("b");
                h.Want("b");
                Check.Equal("begin p:a 0|change p:b", h.Calls, "one Change, no End");
                return "";
            });

            Add(list, "HK3", () =>
            {
                var h = new Switching();
                h.Switch.Refuse = true;
                h.Switch.Holder = "Football";
                for (int i = 0; i <= 12 * 4; i++)
                {
                    h.Time = i / 4.0;
                    h.Want("a");
                }
                Check.Equal("begin p:a 0|begin p:a 5|begin p:a 10", h.Calls, "tries");
                Check.Equal("Race is running, but Football already has control. Its rules for cheats and disasters count.",
                    string.Join("|", h.Feeds), "one line");
                h.Want("b");
                Check.Equal(2, h.Feeds.Count, "a new key tells again");
                return "";
            });

            Add(list, "HK4", () =>
            {
                var h = new Switching();
                h.Switch.Refuse = true;
                h.Switch.Holder = "Football";
                h.Want("a");
                h.Switch.Refuse = false;
                h.Switch.Holder = null;
                h.Hold.Heard();
                h.Want("a");
                Check.Equal("begin p:a 0|begin p:a 0", h.Calls, "at once");
                Check.Equal(1, h.Feeds.Count, "only the line of the refusal");
                return "";
            });

            Add(list, "HK5", () =>
            {
                var later = new Switching();
                later.Switch.Refuse = true;
                later.Seconds(0, 11);
                Check.Equal(0, later.Feeds.Count, "not right now: no line");
                var never = new Switching();
                never.Switch.Refuse = true;
                never.Switch.Available = false;
                never.Want("a");
                Check.Equal("Race is running, but cheats and disasters couldn't be turned off. The log says why.",
                    string.Join("|", never.Feeds), "at the first refusal");
                never.Seconds(1, 11);
                Check.Equal(1, never.Feeds.Count, "once");
                return "";
            });

            Add(list, "HK6", () =>
            {
                var h = new Switching();
                h.Switch.Raises = true;
                h.Want("a");
                h.Want("a");
                Check.Equal("begin p:a 0", h.Calls, "no second Begin");
                // Refused, and the switch changed during the call: the flag was cleared before it, so the next call tries again.
                var refused = new Switching();
                refused.Switch.Raises = refused.Switch.Refuse = true;
                refused.Want("a");
                refused.Want("a");
                Check.Equal("begin p:a 0|begin p:a 0", refused.Calls, "what changed during the call counts");
                return "";
            });

            Add(list, "HK7", () =>
            {
                var h = new Switching();
                h.Want("a");
                h.Switch.Active = false;
                h.Want("a");
                Check.Equal("begin p:a 0|begin p:a 0", h.Calls, "Begin again");
                return "";
            });

            Add(list, "HK8", () =>
            {
                var h = new Switching();
                h.Want(null);
                h.Want("a");
                for (int i = 0; i < 101; i++) h.Want(null);
                Check.Equal("begin p:a 0|end", h.Calls, "one End");
                return "";
            });
        }
    }
}
