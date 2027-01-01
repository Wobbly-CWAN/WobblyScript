using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // A built-in function handed over to be called later works like a Lua function.
    internal static partial class GateCases
    {
        private static (Rig, PackRuntime, Scope) BuiltinRig()
        {
            var rig = new Rig();
            rig.Approved.Add("case/world.spawn");
            var pack = rig.Load("case", "", Permits("world.spawn"));
            return (rig, pack, Open(pack, "builtins"));
        }

        private static void Ran(Rig rig, PackRuntime pack, string what, params string[] lines)
        {
            Check.Equal("", rig.LastErrors(), what + ": errors");
            Check.That(pack.Live && pack.Info.State == PackState.Running, what + ": the pack stopped: " + pack.Info.Reason);
            foreach (var line in lines) Check.That(rig.Host.Logs.Any(l => l.EndsWith("] " + line)), what + ": no line '" + line + "' in: " + string.Join(" | ", rig.Host.Logs));
        }

        private static void Builtins12(List<GateCase> list)
        {
            Add(list, "BI1", () =>
            {
                var (rig, pack, scope) = BuiltinRig();
                In(rig, pack, scope, "players.joined:connect(print)");
                rig.Host.AddPlayer(2, "Bo", false);
                rig.Run(5);
                Ran(rig, pack, "connect", "player#2");
                return "connect";
            });

            Add(list, "BI2", () =>
            {
                var (rig, pack, scope) = BuiltinRig();
                In(rig, pack, scope, "players.joined:once(print)");
                rig.Host.AddPlayer(2, "Bo", false);
                rig.Run(5);
                rig.Host.AddPlayer(3, "Cy", false);
                rig.Run(5);
                Check.Equal(1, rig.Host.Logs.Count(l => l.Contains("] player#")), "once: runs");
                Ran(rig, pack, "once");
                return "once";
            });

            Add(list, "BI3", () =>
            {
                var (rig, pack, scope) = BuiltinRig();
                In(rig, pack, scope, "task.spawn(print) task.delay(0.1, print) every = task.every(0.1, print)");
                int before = rig.Host.Logs.Count(l => l.EndsWith("[case] nil"));
                rig.Run(20);
                Ran(rig, pack, "task");
                Check.That(rig.Host.Logs.Count(l => l.EndsWith("[case] nil")) >= before + 2, "delay and every: " + string.Join(" | ", rig.Host.Logs));
                return "task.spawn, delay, every";
            });

            Add(list, "BI4", () =>
            {
                var (rig, pack, scope) = BuiltinRig();
                In(rig, pack, scope, "world.spawn('flag', position.new(1, 0, 2), { done = print })");
                rig.Idle();
                Ran(rig, pack, "done", "object#1 true nil");
                return "done";
            });

            Add(list, "BI5", () =>
            {
                var (rig, pack, _) = BuiltinRig();
                var said = rig.Load("cmd", "commands.register{ id = 'say', run = print }");
                var answer = rig.S.Commands.Run(new[] { "say" }, 1, false, true, out bool error);
                Check.That(!error, "cmd say: " + answer);
                rig.Idle();
                Ran(rig, said, "command");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[cmd] player#1 table: ")), "command: the player and the words");
                return "a command's run";
            });

            Add(list, "BI6", () =>
            {
                var rig = new Rig();
                var pack = rig.Load("case", "modes.register{ id = 'm', on_start = print, on_stop = print }");
                // on_start gets its options table, on_stop nothing.
                int Printed() => rig.Host.Logs.Count(l => l.EndsWith("[case] nil") || l.Contains("[case] table: "));
                rig.S.RequestMode("case:m");
                rig.Run(10);
                int started = Printed();
                rig.S.RequestMode("none");
                rig.Run(10);
                Ran(rig, pack, "mode");
                Check.Equal("1|2", started + "|" + Printed(), "on_start, then on_stop");
                return "a mode's on_start and on_stop";
            });

            Add(list, "BI7", () =>
            {
                var rig = new Rig();
                var m = rig.Module("t.cb");
                ScriptFunction kept = null;
                m.Function("keep", c => kept = c.Args.Function(0));
                var pack = rig.Load("case", "use('t.cb').keep(print)", Uses(("t.cb", 1)));
                Check.That(kept != null, "not taken: " + rig.LastErrors());
                Check.Equal(ScriptCallResult.Queued, kept.Call(ScriptValue.Of(5.0)), "call");
                rig.Idle();
                Ran(rig, pack, "module", "5");
                return "a module's callback";
            });

            Add(list, "BI8", () =>
            {
                var (rig, pack, scope) = BuiltinRig();
                In(rig, pack, scope, "task.spawn(task.wait) task.delay(0.1, task.wait)");
                rig.Run(20);
                Ran(rig, pack, "a built-in that waits");
                // Its error reads as it does when the call is in the script.
                Keep(rig, pack, "players.joined:connect(task.wait)");
                rig.Host.AddPlayer(2, "Bo", false);
                rig.Run(5);
                Check.That(rig.LastErrors().Contains("task.wait"), "no error for a wait with a player: " + rig.LastErrors());
                Check.That(pack.Live && pack.Info.State == PackState.Running, "the pack stopped");
                return "task.wait waits, and its errors are a script's";
            });

            // The same in a module's file, whose globals are its own.
            Add(list, "BI9", () =>
            {
                var rig = new Rig();
                Lua(rig, "t.util", ("hand", Returning("players.joined:connect(f) task.spawn(f) task.delay(0.1, f)", "f")));
                var pack = rig.Load("case", "use('t.util').hand(print)", Uses(("t.util", 1)));
                rig.Run(20);
                rig.Host.AddPlayer(2, "Bo", false);
                rig.Run(5);
                Ran(rig, pack, "a module's Lua function", "nil", "player#2");
                Check.Equal(2, rig.Host.Logs.Count(l => l.EndsWith("[case] nil")), "spawn and delay");
                return "print handed over by a module's Lua function";
            });

            // Handing one over leaves a sort's function unable to yield, as it was.
            Add(list, "BI10", () =>
            {
                var rig = new Rig();
                rig.Load("case", "print('resumed', coroutine.resume(coroutine.create(function() " +
                    "table.sort({ 3, 2, 1 }, function(a, b) task.delay(0, print) coroutine.yield() return a < b end) end)))");
                Logged(rig, "resumed false attempt to yield across a CLR-call boundary");
                return "";
            });
        }
    }
}
