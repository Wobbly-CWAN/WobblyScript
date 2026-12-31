using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // The small coroutine stacks of packs of 1.2, and running out of them.
    internal static partial class GateCases
    {
        private const string OverflowText = "case/server/main.lua:2: stack overflow (a function that keeps calling itself?)";
        // All on one line: after an empty one, so the text above names line 2.
        private const string Recurse = "local function f(n) if n == 0 then return 0 end return 1 + f(n - 1) end ";
        private const string OneTask = "task.spawn(function() local t = {} for k = 1, 50 do t[k] = k end print('again', #t) end)";

        private static void Stacks12(List<GateCase> list)
        {
            Add(list, "CS2", () =>
            {
                var shapes = new (string Name, string Code)[]
                {
                    ("direct", "f(200000)"),
                    ("pcall", "pcall(f, 200000)"),
                    ("table.sort", "table.sort({ 1, 2, 3 }, function(a, b) f(200000) return a < b end)"),
                    ("string.gsub", "string.gsub('abc', '.', function() f(200000) end)"),
                    ("coroutine.create", "local c = coroutine.create(function() coroutine.yield(7) f(200000) end) " +
                        "coroutine.resume(c) pcall(coroutine.resume, c)"),
                    ("coroutine.wrap", "local c = coroutine.wrap(function() coroutine.yield(7) f(200000) end) c() pcall(c)"),
                    ("__index", "local t = setmetatable({}, {}) getmetatable(t).__index = function(_, k) return t[k + 1] end local x = t[1]"),
                    ("__tostring", "local t = setmetatable({}, {}) getmetatable(t).__tostring = function() return tostring(t) end local x = tostring(t)"),
                };
                foreach (var (name, code) in shapes)
                {
                    var rig = new Rig();
                    var other = rig.Load12("other", "");
                    Keep(rig, other, "task.spawn(function() task.wait(3) print('neighbour') end)");
                    var pack = rig.Load12("case", "\n" + Recurse + "task.spawn(function() task.wait(1) " + code + " print('no') end)");
                    rig.Run((int)(4 / Rig.FrameSeconds));
                    Check.That(!rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), name + ": " + rig.LastErrors());
                    // A pcall around the resume of a script's own coroutine catches the error and goes on; the pack is dropped all the same.
                    if (!name.StartsWith("coroutine.")) Check.That(!rig.Host.Logged("[case] no"), name + ": it went on");
                    if (name == "__index")
                    {
                        rig.Expect("aborted: budget");
                        Check.Equal(PackState.Running, pack.Info.State, name);
                    }
                    else
                    {
                        Check.Equal(PackState.Faulted, pack.Info.State, name + ": " + rig.LastErrors());
                        Check.Equal(OverflowText, pack.Info.Reason, name);
                    }
                    Check.Equal(PackState.Running, other.Info.State, name + ": the other pack");
                    Check.That(rig.Host.Logged("[other] neighbour"), name + ": the other pack's sleeper didn't go on");
                }
                return shapes.Length + " shapes";
            });

            Add(list, "CS3", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                Says(rig, pack, "local function f(n) if n == 0 then return 'done' end return f(n - 1) end return f(100000)", "done", "tail calls");
                return "";
            });

            Add(list, "CS4", () =>
            {
                var rig = new Rig();
                var pack = rig.Load12("case", "");
                Keep(rig, pack, Recurse + "task.spawn(function() task.wait(1) local deep = f(3000) local t = {} for i = 1, 8000 do t[i] = i end " +
                    "print('kept', deep, select('#', table.unpack(t))) end)");
                rig.Run((int)(3 / Rig.FrameSeconds));
                Check.That(rig.Host.Logged("[case] kept 3000 8000"), rig.LastErrors());
                return "";
            });

            Add(list, "CS6", () =>
            {
                const string b14 = "local function f(n) if n==0 then return 0 end return 1+f(n-1) end f(200000)";
                const string b15 = "local function f(n) if n==0 then return 0 end return select(2, pcall(f, n-1)) end f(100000)";
                foreach (var code in new[] { b14, b15 })
                {
                    var rig = new Rig();
                    var pack = rig.Start(Rig.Dir12("case", "\n" + code));
                    rig.Idle();
                    Check.Equal(PackState.Faulted, pack.Info.State, rig.LastErrors());
                    Check.Equal(OverflowText, pack.Info.Reason, "reason");
                }
                // A 1.1 pack keeps the big stacks: what is too deep for a 1.2 pack works there.
                var old = new Rig();
                var kept = old.Load("old", "");
                Says(old, kept, Recurse + "return f(20000)", "20000", "a 1.1 pack");
                return "";
            });

            Add(list, "CS7", () =>
            {
                var shapes = new (string Name, string Code)[]
                {
                    ("direct", "f(200000)"),
                    ("wrap", "coroutine.wrap(function() f(200000) end)()"),
                };
                foreach (var (name, code) in shapes)
                {
                    var rig = new Rig();
                    rig.Host.AddPlayer(2, "Bob", false);
                    var pack = rig.Load12("case", Recurse + "commands.register{ id = 'deep', who = 'everyone', run = function() " + code + " end } " +
                        "commands.register{ id = 'fine', who = 'everyone', run = function() print('fine') end }");
                    for (int i = 0; i < 3; i++)
                    {
                        Check.That(Cmd(rig, 2, "deep", true).StartsWith("sent"), name + ": not sent");
                        Check.Equal(PackState.Running, pack.Info.State, name + ": " + pack.Info.Reason);
                    }
                    Check.That(rig.Host.Logged("stack overflow (a function that keeps calling itself?)"), name + ": " + rig.LastErrors());
                    Check.That(!rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), name + ": " + rig.LastErrors());
                    var answer = Cmd(rig, 2, "fine", true);
                    Check.That(answer.Contains("refuses your commands"), name + ": not shut out: " + answer);
                    for (int i = 0; i < 20; i++) Keep(rig, pack, OneTask);
                    Check.Equal(20, rig.Host.LogCount("[case] again 50"), name + ": later tasks; " + rig.LastErrors());
                }
                return "";
            });
        }
    }
}
