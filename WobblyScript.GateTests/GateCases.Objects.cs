using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Spawned things: OB1 spawn and the handle, OB2 refusals, OB3 the caps, OB4 the spawn bucket, OB5 what goes with a scope,
    // OB6 a spawn still pending, OB7 blocked and failed, OB8 move, OB9 fix and loosen, OB10 object_gone, OB11 a vehicle in
    // use, OB12 a joined player's share, ST3 the list packs see.
    internal static partial class GateCases
    {
        private static string SpawnGrant => Permits("world.spawn");

        private const string GoneHandler =
            "function watch(o, why) if o then o.gone:connect(function(w) last_gone = o print('ev gone ' .. tostring(o) .. ' ' .. w) end) end return o, why end\n";

        private static PackRuntime Spawner(Rig rig, string id, string main = "")
        {
            rig.Approved.Add(id + "/world.spawn");
            return rig.Load12(id, main, SpawnGrant);
        }

        // One pack that may spawn, with a scope that stays and hears object_gone.
        private static (Rig, PackRuntime, Scope) Yard()
        {
            var rig = new Rig();
            var pack = Spawner(rig, "case");
            var scope = Open(pack, "yard");
            In(rig, pack, scope, GoneHandler);
            return (rig, pack, scope);
        }

        // Spawns through the bucket: as many at once as it holds, then the clock moves on. The handles go into the table `all`.
        private static void Fill(Rig rig, PackRuntime pack, Scope scope, string id, int count)
        {
            while (count > 0)
            {
                int now = Math.Min(count, Limits.SpawnBurst);
                count -= now;
                rig.Host.Time += 10;
                In(rig, pack, scope, "all = all or {} for i = 1, " + now + " do all[#all + 1] = assert(world.spawn('" + id + "', position.new(0, 0, 0))) end");
            }
        }

        private static string Spawn(string id, string options = null) =>
            "select(2, world.spawn('" + id + "', position.new(0, 0, 0)" + (options == null ? "" : ", " + options) + "))";

        private static void ObjectCases(List<GateCase> list)
        {
            Add(list, "OB1", () =>
            {
                var (rig, pack, scope) = Yard();
                rig.Host.HoldSpawns = true;
                In(rig, pack, scope, "a = world.spawn('flag', position.new(1, 2, 3, 90), {done = function(o, ok, why) " +
                    "print('done', o == a, ok, why, o.is_valid) end})");
                Says(rig, pack, "a.is_valid, a.position, a.kind, a.is_vehicle, tostring(a), #world.objects()",
                    "false nil flag false object#1 0");
                rig.Run(20);
                Check.That(!rig.Host.Logged("ev gone"), "a pending thing was taken for lost");
                rig.Host.AnswerSpawns();
                rig.Idle();
                Check.That(rig.Host.Logged("] done true true nil true"), "done: " + rig.LastErrors());
                Says(rig, pack, "a.is_valid, a.kind, a.position.yaw, #world.objects(), world.objects()[1] == a", "true flag 90 1 true");
                Says(rig, pack, "a.position.x, a.position.y, a.position.z", "1 2 3");
                rig.Host.HoldSpawns = false;
                In(rig, pack, scope, "b = world.spawn('golf_cart', position.new(4, 5, 6)) c = world.spawn('flag', position.new(0, 0, 0), {anchored = true})");
                Says(rig, pack, "b.is_vehicle, b.kind, b == a, b.is_valid, tostring(b), tostring(c)", "true golf_cart false true object#2 object#3");
                var made = rig.Host.Objects.Values.ToList();
                Check.Equal("f1 g1 f1", string.Join(" ", made.Select(o => o.Row.Prefab)), "prefabs");
                Check.That(!made[0].Fixed && made[2].Fixed && made[0].Yaw == 90 && made[1].Yaw == 0, "options reached the host");
                return "";
            });

            Add(list, "OB2", () =>
            {
                var (rig, pack, scope) = Yard();
                rig.Host.KnownPrefabs = new HashSet<string> { "b1", "g1" };
                Errors(rig, pack, "world.spawn('nope', position.new(0, 0, 0))", "no kind 'nope'");
                Says(rig, pack, "select(2, world.spawn('nope', position.new(3000, 0, 0)))", "position out of range");
                Says(rig, pack, Spawn("flag"), "not in this game version");
                Says(rig, pack, "select(2, world.spawn('flag', position.new(3000, 0, 0)))", "position out of range");
                Says(rig, pack, "select(2, world.spawn('beach_ball', position.new(0, -1991, 0)))", "position out of range");
                Says(rig, pack, "select(2, world.spawn('beach_ball', position.new(0, 0/0, 0)))", "position out of range");
                Says(rig, pack, "select(2, world.spawn('beach_ball', position.new(0, 0, 0, 0/0)))", "position out of range");
                Says(rig, pack, "select(2, world.spawn('golf_cart', position.new(3000, 0, 0), {anchored = true}))", "position out of range");
                Says(rig, pack, Spawn("golf_cart", "{anchored = true}"), "vehicles can't be anchored");
                rig.Host.Available = false;
                Says(rig, pack, Spawn("nope"), "not available right now");
                rig.Host.IsAuthority = false;
                Says(rig, pack, Spawn("beach_ball"), "not the host");
                rig.Host.IsAuthority = true;
                rig.Host.Available = true;
                rig.Host.SpawnThrows = true;
                Says(rig, pack, Spawn("beach_ball"), "not available right now");
                Check.That(rig.Host.Logged("world.spawn failed"), "the failure isn't logged");
                Says(rig, pack, "#world.objects()", "0");
                Check.Equal(0, rig.S.Objects.Count, "left behind");
                rig.Host.SpawnThrows = false;
                rig.Host.PrefabKnownThrows = true;
                Says(rig, pack, Spawn("beach_ball"), "not in this game version");
                Says(rig, pack, Spawn("golf_cart"), "not in this game version");
                Says(rig, pack, "#world.kinds()", "0");
                Check.Equal(1, rig.Host.LogCount("reading the game's prefabs failed"), "one line");
                rig.Host.PrefabKnownThrows = false;

                Errors(rig, pack, "world.spawn('beach_ball', position.new(0, 0, 0), {size = 2})", "unknown option size");
                Errors(rig, pack, "world.spawn('beach_ball', position.new(0, 0, 0), {anchored = 1})", "anchored must be true or false");
                Errors(rig, pack, "world.spawn('beach_ball', position.new(0, 0, 0, 'north'))", "number expected");
                Errors(rig, pack, "world.spawn('beach_ball', position.new(0, 0, 0), {done = 1})", "done must be a function");
                Errors(rig, pack, "world.spawn('beach_ball', 0, 0)", "a position like");
                Check.Equal(0, rig.Host.Objects.Count, "spawned by a refused call");

                rig.Approved.Add("loads/world.spawn");
                // Goes in 3c: only an old pack is refused while it loads (Main12 covers what 1.2 does).
                var loads = rig.Start(Rig.Dir("loads", "world.spawn('beach_ball', 0, 0, 0)", ", \"grants\": [\"world.spawn\"]"));
                rig.Idle();
                Check.That(rig.Last.State != PackState.Running && rig.Last.Reason.Contains("can't be called while the pack loads"),
                    "spawned while loading: " + rig.Last.State + " " + rig.Last.Reason);
                return "";
            });

            Add(list, "OB3", () =>
            {
                var (rig, pack, scope) = Yard();
                var other = Spawner(rig, "other");
                var third = Spawner(rig, "third");
                var theirs = Open(other, "o");
                var last = Open(third, "t");
                Fill(rig, pack, scope, "golf_cart", Limits.MaxVehicles);
                rig.Host.Time += 10;
                Says(rig, pack, Spawn("golf_cart"), "too many at once");
                Says(rig, pack, Spawn("taxi"), "too many at once");
                Fill(rig, other, theirs, "taxi", Limits.MaxVehiclesAll - Limits.MaxVehicles);
                rig.Host.Time += 10;
                Says(rig, third, Spawn("golf_cart"), "too many at once");
                Fill(rig, pack, scope, "flag", Limits.MaxObjects - Limits.MaxVehicles);
                rig.Host.Time += 10;
                Says(rig, pack, Spawn("flag"), "too many at once");
                In(rig, pack, scope, "all[#all]:remove()");
                rig.Host.Time += 10;
                In(rig, pack, scope, "assert(world.spawn('flag', position.new(0, 0, 0)))");
                rig.Host.Time += 10;
                rig.Host.SpawnAnswers.Enqueue("failed");
                In(rig, pack, scope, "all[#all - 1]:remove() assert(world.spawn('flag', position.new(0, 0, 0))) assert(world.spawn('flag', position.new(0, 0, 0)))");
                Says(rig, pack, "#world.objects()", Limits.MaxObjects.ToString());
                Fill(rig, other, theirs, "flag", Limits.MaxObjectsAll - Limits.MaxObjects - (Limits.MaxVehiclesAll - Limits.MaxVehicles));
                Check.Equal(Limits.MaxObjectsAll, rig.S.Objects.Count, "over all packs");
                rig.Host.Time += 10;
                Says(rig, third, Spawn("flag"), "too many at once");
                In(rig, pack, scope, "all[1]:remove()");
                rig.Host.Time += 10;
                In(rig, third, last, "assert(world.spawn('flag', position.new(0, 0, 0)))");
                return Limits.MaxObjects + " a pack, " + Limits.MaxObjectsAll + " in all";
            });

            Add(list, "OB4", () =>
            {
                var (rig, pack, scope) = Yard();
                In(rig, pack, scope, "n = 0 for i = 1, " + Limits.SpawnBurst + " do if world.spawn('flag', position.new(0, 0, 0)) then n = n + 1 end end " +
                    "why = select(2, world.spawn('flag', position.new(0, 0, 0)))");
                Says(rig, pack, "n, why", Limits.SpawnBurst + " too soon");
                rig.Host.Time += 1;
                In(rig, pack, scope, "n = 0 for i = 1, " + (Limits.SpawnsPerSecond + 2) + " do if world.spawn('flag', position.new(0, 0, 0)) then n = n + 1 end end");
                Says(rig, pack, "n", Limits.SpawnsPerSecond.ToString());
                rig.Host.Time += 0.6;
                In(rig, pack, scope, "one = select(2, pcall(world.spawn, 'nope', position.new(0, 0, 0))) two = world.spawn('flag', position.new(0, 0, 0))");
                Says(rig, pack, "one:find(\"no kind 'nope'\", 1, true) ~= nil, two ~= nil", "true true");
                return "";
            });

            Add(list, "OB5", () =>
            {
                var (rig, pack, scope) = Yard();
                rig.Approved.Add("modes/world.spawn");
                var modes = rig.Load12("modes", "modes.register{ id = 'm', on_start = function() " +
                    "world.spawn('flag', position.new(0, 0, 0)) world.spawn('golf_cart', position.new(0, 0, 0)) end }\n", SpawnGrant);
                var addon = Open(modes, "addon");
                In(rig, modes, addon, "kept = world.spawn('beach_ball', position.new(0, 0, 0))");
                rig.S.RequestMode("modes:m");
                rig.Run(10);
                Check.Equal(3, rig.S.Objects.Count, "with the mode on");
                rig.S.RequestMode("none");
                rig.Run(10);
                Check.Equal(1, rig.S.Objects.Count, "after the mode");
                Check.Equal(1, rig.Host.AliveObjects, "in the world");
                Says(rig, modes, "kept.is_valid", "true");

                In(rig, pack, scope, "world.spawn('flag', position.new(0, 0, 0))");
                In(rig, pack, Open(pack, "more"), "world.spawn('taxi', position.new(0, 0, 0))");
                pack.Fault("test");
                rig.Run(5);
                Check.Equal(1, rig.S.Objects.Count, "after the fault");
                Check.Equal(1, rig.Host.AliveObjects, "in the world after the fault");

                In(rig, modes, addon, "world.spawn('golf_cart', position.new(0, 0, 0))");
                rig.Host.Objects.Values.Last().InUse = true;
                rig.S.StopAll("world unloading", true);
                Check.Equal("0 0", rig.S.Objects.Count + " " + rig.S.Objects.LeavingCount, "both lists");
                Check.Equal(1, rig.Host.AliveObjects, "only the seated one stays");
                return "";
            });

            Add(list, "OB6", () =>
            {
                var (rig, pack, scope) = Yard();
                var other = Open(pack, "other");
                rig.Host.HoldSpawns = true;
                const string Done = "{done = function() print('done called') end}";
                In(rig, pack, other, "a = world.spawn('flag', position.new(0, 0, 0), " + Done + ")");
                pack.EndScope(other, "over", false);
                Says(rig, pack, "a.is_valid, #world.objects()", "false 0");
                Check.Equal(1, rig.Host.Removes.Count, "asked to remove");
                In(rig, pack, scope, "b = world.spawn('flag', position.new(0, 0, 0), " + Done + ") r = b:remove()");
                Says(rig, pack, "r, b.is_valid", "nil false");
                rig.Host.AnswerSpawns();
                rig.Run(20);
                Says(rig, pack, "a.is_valid, b.is_valid, #world.objects()", "false false 0");
                Check.That(!rig.Host.Logged("done called"), "done after it was gone");
                Check.Equal(0, rig.Host.AliveObjects, "in the world");
                Check.Equal(0, rig.S.Objects.Count, "kept");
                return "";
            });

            Add(list, "OB7", () =>
            {
                var (rig, pack, scope) = Yard();
                foreach (var (why, told) in new[] { ("blocked", "blocked"), ("failed", "the game didn't do it") })
                {
                    rig.Host.SpawnAnswers.Enqueue(why);
                    In(rig, pack, scope, "a = world.spawn('flag', position.new(0, 0, 0), {done = function(o, ok, why) " +
                        "print('done', o == a, ok, why, o.is_valid) end})");
                    Check.That(rig.Host.Logged("] done true false " + told + " false"), why + ": " + rig.LastErrors());
                    Says(rig, pack, "a.is_valid, a.position, #world.objects()", "false nil 0");
                    Check.Equal(0, rig.S.Objects.Count, why + " keeps a place");
                }
                rig.Run(20);
                Check.That(!rig.Host.Logged("ev gone"), "object_gone for one that never was");
                return "";
            });

            Add(list, "OB8", () =>
            {
                var (rig, pack, scope) = Yard();
                In(rig, pack, scope, "a = world.spawn('beach_ball', position.new(0, 0, 0)) car = world.spawn('golf_cart', position.new(0, 0, 0))");
                var ball = rig.Host.Objects.Values.First();
                Says(rig, pack, "a:teleport(position.new(1, 2, 3))", "true");
                Says(rig, pack, "a.position.x, a.position.y, a.position.z", "1 2 3");
                Says(rig, pack, "a:teleport(position.new(4, 5, 6, 45))", "true");
                Check.That(ball.X == 4 && ball.Yaw == 45 && !ball.Fixed, "where the host put it");
                Check.Equal("|45", string.Join("|", rig.Host.ObjectMoves.Select(m => m.Yaw.ToString())), "yaw only when given");
                rig.Host.BlockMoves = true;
                Says(rig, pack, "a:teleport(position.new(9, 9, 9))", "false blocked");
                Says(rig, pack, "a.position.x, a.position.y, a.position.z", "4 5 6");
                rig.Host.BlockMoves = false;
                rig.Host.Objects.Values.Last().InUse = true;
                Says(rig, pack, "car:teleport(position.new(1, 1, 1))", "false still busy, try again in a moment");
                Says(rig, pack, "a:teleport(position.new(3000, 0, 0))", "false position out of range");
                Says(rig, pack, "a:teleport(position.new(0, 0, 0, 0/0))", "false position out of range");
                Errors(rig, pack, "a:teleport(position.new(0, 0, 0), {done = 1})", "object.teleport takes 1 argument, got 2");
                Errors(rig, pack, "a:teleport(0, 0)", "a position like");

                rig.Host.Time += 5;
                int asked = rig.Host.ObjectMoves.Count;
                In(rig, pack, scope, "n = 0 for i = 1, " + (Limits.MovesPerSecond + 1) + " do " +
                    "local ok, why = a:teleport(position.new(1, 1, 1)) if ok then n = n + 1 else last = why end end");
                Says(rig, pack, "n, last", Limits.MovesPerSecond + " too soon");
                Check.Equal(asked + Limits.MovesPerSecond, rig.Host.ObjectMoves.Count, "asked of the host");

                // A vehicle's move makes it anew: it takes from the spawns, not from the moves.
                rig.Host.Time += 5;
                rig.Host.Objects.Values.Last().InUse = false;
                In(rig, pack, scope, "n, last = 0, nil for i = 1, " + (Limits.SpawnBurst + 1) + " do " +
                    "local ok, why = car:teleport(position.new(1, 1, 1)) if ok then n = n + 1 else last = why end end");
                Says(rig, pack, "n, last", Limits.SpawnBurst + " too soon");
                Says(rig, pack, Spawn("flag"), "too soon");
                Says(rig, pack, "a:teleport(position.new(1, 1, 1))", "true");

                rig.Host.Time += 5;
                rig.Host.HoldSpawns = true;
                In(rig, pack, scope, "late = world.spawn('flag', position.new(0, 0, 0))");
                Says(rig, pack, "late:teleport(position.new(1, 1, 1))", "false still busy, try again in a moment");
                In(rig, pack, scope, "a:remove()");
                Says(rig, pack, "a:teleport(position.new(1, 1, 1))", "false it's gone");
                rig.Host.IsAuthority = true;
                return "";
            });

            Add(list, "OB9", () =>
            {
                var (rig, pack, scope) = Yard();
                In(rig, pack, scope, "a = world.spawn('flag', position.new(0, 0, 0)) car = world.spawn('golf_cart', position.new(0, 0, 0))");
                var flag = rig.Host.Objects.Values.First();
                foreach (var (call, held) in new[] { ("anchor", true), ("anchor", true), ("release", false), ("release", false) })
                {
                    Says(rig, pack, "a:" + call + "()", "true");
                    Check.Equal(held, flag.Fixed, call);
                }
                Says(rig, pack, "car:anchor()", "false vehicles can't be anchored");
                Says(rig, pack, "car:release()", "false vehicles can't be anchored");
                rig.Host.FixAnswer = "failed";
                Says(rig, pack, "a:anchor()", "false the game didn't do it");
                rig.Host.FixAnswer = null;
                rig.Host.HoldSpawns = true;
                In(rig, pack, scope, "late = world.spawn('flag', position.new(0, 0, 0))");
                Says(rig, pack, "late:anchor()", "false still busy, try again in a moment");
                In(rig, pack, scope, "a:remove()");
                Says(rig, pack, "a:anchor()", "false it's gone");
                Says(rig, pack, "a:release()", "false it's gone");
                return "";
            });

            Add(list, "OB10", () =>
            {
                var (rig, pack, scope) = Yard();
                var other = Spawner(rig, "other");
                In(rig, other, Open(other, "o"), "x = world.spawn('flag', position.new(0, 0, 0)) x.gone:connect(function() print('not mine') end)");
                In(rig, pack, scope, "a = watch(world.spawn('flag', position.new(0, 0, 0)))");
                Check.Equal("gone object#1 removed", Looks(rig, () => In(rig, pack, scope, "r = a:remove()")), "removed");
                Says(rig, pack, "r, last_gone == a, a:remove(), a.is_valid, a.kind", "nil true nil false flag");
                Check.Equal("", Looks(rig, () => { }), "once");
                Check.Equal("", Looks(rig, () => In(rig, pack, scope, "r2 = a:remove()")), "removed twice");
                Says(rig, pack, "r2", "nil");

                In(rig, pack, scope, "b = watch(world.spawn('flag', position.new(0, 0, 0)))");
                var taken = rig.Host.Objects.Values.Last().Key;
                Check.Equal("gone object#2 lost", Looks(rig, () => rig.Host.Lose(taken)), "lost");
                Says(rig, pack, "b.is_valid, b.position, #world.objects(), last_gone == b", "false nil 0 true");
                Check.Equal("", Looks(rig, () => { }), "lost once");

                var mode = Open(pack, "mode");
                In(rig, pack, mode, "c = world.spawn('flag', position.new(0, 0, 0)) c.gone:connect(function() print('the ending scope') end)");
                In(rig, pack, scope, "watch(c)");
                Check.Equal("gone object#3 stopped", Looks(rig, () => pack.EndScope(mode, "over", false)), "stopped");
                Says(rig, pack, "last_gone == c, c.is_valid", "true false");
                Check.That(!rig.Host.Logged("the ending scope") && !rig.Host.Logged("not mine"), "heard by others");

                // With too much waiting it is missed: one warning, and it doesn't come later.
                var full = Open(pack, "full");
                In(rig, pack, full, "d = world.spawn('flag', position.new(0, 0, 0))");
                In(rig, pack, scope, "watch(d)");
                for (int i = 0; i < Limits.MaxQueue; i++)
                    rig.S.Enqueue(new WorkItem { Pack = pack, Scope = pack.LoadScope, What = "filler", Fn = pack.Script.LoadString("", null, "filler") });
                Check.Equal("", Looks(rig, () =>
                {
                    pack.EndScope(full, "over", false);
                    Check.Equal(0, pack.Queue.Count(w => w.What != "filler"), "queued over the limit");
                }), "dropped");
                Check.Equal("", Looks(rig, () => rig.Run(20)), "not raised later");
                Check.Equal(1, rig.Host.LogCount("too much waiting: event object_gone dropped"), "one warning");
                Says(rig, pack, "d.is_valid", "false");
                return "";
            });

            Add(list, "OB11", () =>
            {
                var (rig, pack, scope) = Yard();
                var other = Spawner(rig, "other");
                var mode = Open(pack, "mode");
                Fill(rig, pack, mode, "golf_cart", Limits.MaxVehicles);
                foreach (var o in rig.Host.Objects.Values) o.InUse = true;
                In(rig, pack, scope, "kept = all[1]");
                pack.EndScope(mode, "over", false);
                Says(rig, pack, "kept.is_valid, #world.objects(), kept:remove()", "false 0");
                Check.Equal("0 " + Limits.MaxVehicles, rig.S.Objects.Count + " " + rig.S.Objects.LeavingCount, "leaving");
                int asked = rig.Host.Removes.Count;
                Check.Equal(Limits.MaxVehicles, asked, "asked at the end of the scope");
                rig.Run((int)(3.5 * Limits.LeavingRetrySeconds / Rig.FrameSeconds));
                int again = (rig.Host.Removes.Count - asked) / Limits.MaxVehicles;
                Check.That(again == 3, "asked again " + again + " times in 3.5 s");

                // They count over all packs, not for the pack that left them.
                int more = Limits.MaxVehiclesAll - Limits.MaxVehicles;
                Fill(rig, pack, scope, "taxi", more);
                rig.Host.Time += 10;
                Says(rig, other, Spawn("taxi"), "too many at once");
                foreach (var o in rig.Host.Objects.Values) o.InUse = false;
                rig.Run((int)(1.5 * Limits.LeavingRetrySeconds / Rig.FrameSeconds));
                Check.Equal("0 " + more, rig.S.Objects.LeavingCount + " " + rig.Host.AliveObjects, "dropped");
                rig.Host.Time += 10;
                In(rig, other, Open(other, "o"), "assert(world.spawn('taxi', position.new(0, 0, 0)))");

                // remove() of a seated one answers true at once.
                In(rig, pack, scope, "seated = watch(all[#all])");
                rig.Host.Objects.Values.Last(o => o.Alive && o.Row.Id == "taxi").InUse = true;
                foreach (var o in rig.Host.Objects.Values) if (o.Alive) o.InUse = true;
                Check.Equal("gone object#" + Limits.MaxVehiclesAll + " removed", Looks(rig, () => In(rig, pack, scope, "r = seated:remove()")), "removed");
                Says(rig, pack, "r, seated.is_valid", "nil false");
                Check.Equal(1, rig.S.Objects.LeavingCount, "leaving");
                return "";
            });

            Add(list, "OB12", () =>
            {
                var (rig, pack, scope) = Yard();
                Ids(rig, 3);
                void Cmd(uint player, string code)
                {
                    rig.Host.Time += 10;
                    rig.S.Enqueue(new WorkItem { Pack = pack, Scope = scope, What = "eval", RemoteFrom = player, Fn = pack.Script.LoadString(code, null, "eval") });
                    rig.Idle();
                }
                Cmd(1, "mine = {} for i = 1, " + Limits.RemoteObjects + " do mine[i] = assert(world.spawn('flag', position.new(0, 0, 0))) end");
                Cmd(1, "print('ninth', select(2, world.spawn('flag', position.new(0, 0, 0))))");
                Check.That(rig.Host.Logged("] ninth too many"), "the ninth: " + rig.LastErrors());
                Cmd(2, "print('another', world.spawn('flag', position.new(0, 0, 0)) ~= nil)");
                Check.That(rig.Host.Logged("] another true"), "another player's share");
                In(rig, pack, scope, "own = world.spawn('flag', position.new(0, 0, 0))");
                Says(rig, pack, "own.is_valid", "true");
                In(rig, pack, scope, "mine[1]:remove()");
                Cmd(1, "print('again', world.spawn('flag', position.new(0, 0, 0)) ~= nil)");
                Check.That(rig.Host.Logged("] again true"), "a removed one frees its place");
                return "";
            });

            Add(list, "ST3", () =>
            {
                var (rig, pack, scope) = Yard();
                const string Ids = "(function(f) local t = {} for _, r in ipairs(world.kinds(f)) do t[#t + 1] = r.kind end return table.concat(t, ' ') end)";
                Says(rig, pack, Ids + "()", "apple beach_ball flag golf_cart taxi");
                Says(rig, pack, Ids + "('A')", "apple beach_ball flag golf_cart taxi");
                Says(rig, pack, Ids + "('_')", "beach_ball golf_cart");
                Says(rig, pack, Ids + "('.')", "");
                Says(rig, pack, "(function() local r = world.kinds('golf')[1] return r.kind, r.is_vehicle, r.group, r.label, r.prefab, r.id end)()",
                    "golf_cart true land vehicles GolfCart nil nil");
                rig.Host.KnownPrefabs = new HashSet<string> { "a2", "t1" };
                Says(rig, pack, Ids + "()", "apple taxi");
                In(rig, pack, scope, "assert(world.spawn('apple', position.new(0, 0, 0)))");
                Check.Equal("a2", rig.Host.Objects.Values.Single().Row.Prefab, "the known row");
                Check.Equal("apple (prop, food) Apple\ntaxi (vehicle, land vehicles) Taxi", Ws(rig, "ws spawnables", false), "ws spawnables");
                Check.Equal("taxi (vehicle, land vehicles) Taxi", Ws(rig, "ws spawnables TAX", false), "ws spawnables, filtered");
                Check.Equal("nothing to spawn matches", Ws(rig, "ws spawnables zzz", false), "ws spawnables, nothing");
                return "";
            });

            Add(list, "OB13", () =>
            {
                // A name an object doesn't have is an error on the pack's own line; its methods want ':'.
                var (rig, pack, scope) = Yard();
                In(rig, pack, scope, "a = world.spawn('flag', position.new(0, 0, 0)) b = world.spawn('flag', position.new(1, 0, 0))");
                Errors(rig, pack, "return a.knd", "object has no member 'knd', did you mean 'kind'?");
                Errors(rig, pack, "return a.psition", "object has no member 'psition', did you mean 'position'?");
                Errors(rig, pack, "return a.Position_of_it", "object has no member 'Position_of_it'");
                Says(rig, pack, "select(2, pcall(function() return a.Position_of_it end)):find('did you mean') == nil", "true");
                Errors(rig, pack, "return a[1]", "object has no member '1'");
                Errors(rig, pack, "a:explode()", "object has no member 'explode'");
                Says(rig, pack, "select(2, pcall(function()\n\nreturn a.psition end)):match(':%(?3[:,]') ~= nil", "true");
                foreach (var name in new[] { "teleport", "anchor", "release", "remove" })
                {
                    string like = "call it with ':' like object:" + name + "(" + (name == "teleport" ? "position" : "") + ")";
                    Errors(rig, pack, "a." + name + "()", like);
                    Errors(rig, pack, "a." + name + "(b)", like);
                }
                Says(rig, pack, "a.is_valid, b.is_valid", "true true");
                return "";
            });

            Add(list, "OB14", () =>
            {
                // Nothing can be set on the three handles, so that a settable property later is an addition.
                var (rig, pack, scope) = Yard();
                Ids(rig, 1);
                In(rig, pack, scope, "o = world.spawn('flag', position.new(0, 0, 0)) a = areas.circle(position.new(0, 0, 0), 5) p = players.all()[1]");
                foreach (var (handle, key) in new[] { ("o", "kind"), ("o", "extra"), ("a", "valid"), ("a", "extra"), ("p", "name"), ("p", "extra") })
                    Says(rig, pack, "pcall(function() " + handle + "." + key + " = 1 end) == false", "true");
                Says(rig, pack, "o.kind, a.is_valid, p.id", "flag true 0");
                Errors(rig, pack, "return p.extra", "player has no member 'extra'");
                return "";
            });

            Add(list, "OB15", () =>
            {
                // As many things as a pack may have, every answer held and then given at once: no done is lost.
                var (rig, pack, scope) = Yard();
                rig.Host.HoldSpawns = true;
                In(rig, pack, scope, "seen, fine = {}, 0 function done(o, ok) if not seen[tostring(o)] and ok then " +
                    "seen[tostring(o)] = true fine = fine + 1 end end");
                for (int left = Limits.MaxObjects; left > 0; left -= Limits.SpawnBurst)
                {
                    rig.Host.Time += 10;
                    In(rig, pack, scope, "for i = 1, " + Math.Min(left, Limits.SpawnBurst) +
                        " do assert(world.spawn('flag', position.new(0, 0, 0), { done = done })) end");
                }
                rig.Host.AnswerSpawns();
                rig.Run(600);
                Says(rig, pack, "fine, #world.objects()", Limits.MaxObjects + " " + Limits.MaxObjects);
                return Limits.MaxObjects + " done calls";
            });
        }
    }
}
