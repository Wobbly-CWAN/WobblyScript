using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>What a script does to a player: <c>p:teleport</c>, <c>p:free_spots</c>, <c>p:tint</c>, <c>p:outfit</c>, <c>p:respawn</c> and <c>p:shake</c>.</summary>
    internal static class PlayerActions
    {
        // Lua's words for the toolkit's statuses: its enum names may change, these can't.
        private static readonly Dictionary<string, string> Whys = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "NotAuthority", "not the host" }, { "NoCharacter", "no character" }, { "Dead", "dead" }, { "InCutscene", "in a cutscene" },
            { "StillSeated", "still seated" }, { "Busy", "busy" }, { "TargetLeft", "player left" }, { "NotInWorld", "not in a world" },
            { "NotArrived", "not arrived" }, { "Unavailable", "unavailable" },
        };

        internal static string Why(string status) => Whys.TryGetValue(status, out var why) ? why : "failed";

        // Only respawn's: a teleport keeps answering "failed" for a status it never gets, as in 1.0.
        private static string RespawnWhy(string status) => status == "RespawnNotAllowed" ? "respawn not allowed" : Why(status);

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
        private static DynValue None(string why) => DynValue.NewTuple(DynValue.Nil, DynValue.NewString(why));

        // The game's own work isn't the script's: like a module call, the longest one of a resume doesn't count against its time.
        internal static void Excuse(PackRuntime pack, long began) =>
            pack.Guard?.Excuse((pack.Clock.Ticks() - began) / (double)pack.Clock.TicksPerMs);

        private static void Failed(PackRuntime pack, string name, Exception e) =>
            pack.Scheduler.Once.Log(LogLevel.Warning, "player " + name, e.GetType().Name,
                "[" + pack.Info.Id + "] " + name + " failed: " + e);

        public static DynValue Teleport(PlayerRef p, CallCtx c)
        {
            double x = c.ArgNumber(0), y = c.ArgNumber(1), z = c.ArgNumber(2);
            float? yaw = null;
            DynValue done = null;
            if (!c.Args[3].IsNil())
                foreach (var pair in c.ArgTable(3).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "yaw")
                    {
                        if (pair.Value.Type != DataType.Number) throw new ScriptRuntimeException(c.Name + ": yaw must be a number");
                        yaw = (float)pair.Value.Number;
                    }
                    else if (key == "done")
                    {
                        if (pair.Value.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": done must be a function");
                        done = pair.Value;
                    }
                    else throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
                }
            if (!Fits(x) || !Fits(y) || !Fits(z) || yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value)))
                return No("bad position");

            if (!p.Host.IsAuthority) return No("not the host");
            if (p.Host.PlayerById(p.Id) == null) return No("player left");

            var pack = c.Pack;
            uint id = p.Id;
            // The game may answer before Teleport returns, which frees the slot: the queue needs its own limit.
            if (done != null && pack.Queue.Count >= Limits.MaxQueue) return No("busy");
            if (pack.PendingMoves.Count >= Limits.MaxPendingMoves || !pack.PendingMoves.Add(id)) return No("busy");
            var scope = c.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote;
            var what = c.Name + " done" + CoreApi.Where(c);
            bool answered = false;
            long began = pack.Clock.Ticks();
            try
            {
                p.Host.Teleport(id, (float)x, (float)y, (float)z, yaw, status =>
                {
                    if (answered) return;
                    answered = true;
                    pack.PendingMoves.Remove(id);
                    if (done == null || scope.Ended || !pack.Live) return;
                    // Always queued: the game may answer before Teleport returns.
                    pack.Scheduler.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote,
                        Args = new[]
                        {
                            pack.Handles.Get(id), DynValue.NewBoolean(status == null),
                            status == null ? DynValue.Nil : DynValue.NewString(Why(status)),
                        },
                    });
                });
            }
            catch (Exception e)
            {
                answered = true;
                pack.PendingMoves.Remove(id);
                Failed(pack, c.Name, e);
                return No("unavailable");
            }
            finally { Excuse(pack, began); }
            return DynValue.True;
        }

        public static DynValue Respawn(PlayerRef p, CallCtx c)
        {
            double? x = null, y = null, z = null;
            float? yaw = null;
            DynValue done = null;
            if (!c.Args[0].IsNil())
                foreach (var pair in c.ArgTable(0).Pairs)
                {
                    var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                    if (key == "x" || key == "y" || key == "z" || key == "yaw")
                    {
                        if (pair.Value.Type != DataType.Number) throw new ScriptRuntimeException(c.Name + ": " + key + " must be a number");
                        if (key == "x") x = pair.Value.Number;
                        else if (key == "y") y = pair.Value.Number;
                        else if (key == "z") z = pair.Value.Number;
                        else yaw = (float)pair.Value.Number;
                    }
                    else if (key == "done")
                    {
                        if (pair.Value.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": done must be a function");
                        done = pair.Value;
                    }
                    else throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
                }
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            Vec3? at = null;
            if (x.HasValue || y.HasValue || z.HasValue)
            {
                if (!x.HasValue || !y.HasValue || !z.HasValue || !Fits(x.Value) || !Fits(y.Value) || !Fits(z.Value)) return No("bad position");
                at = new Vec3 { X = (float)x.Value, Y = (float)y.Value, Z = (float)z.Value };
            }
            if (yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value))) return No("bad position");

            if (!p.Host.IsAuthority) return No("not the host");
            if (p.Host.PlayerById(p.Id) == null) return No("player left");

            uint id = p.Id;
            // As in Teleport: one move at a time per player, and the queue has its own limit.
            if (done != null && pack.Queue.Count >= Limits.MaxQueue) return No("busy");
            if (pack.PendingMoves.Count >= Limits.MaxPendingMoves || pack.PendingMoves.Contains(id)) return No("busy");
            double now = p.Host.RealTime;
            if (pack.RespawnAt.TryGetValue(id, out var last) && now - last < Limits.RespawnGapSeconds) return No("too soon");
            pack.PendingMoves.Add(id);
            pack.RespawnAt[id] = now;
            var scope = c.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote;
            var what = c.Name + " done" + CoreApi.Where(c);
            bool answered = false;
            long began = pack.Clock.Ticks();
            try
            {
                p.Host.Respawn(id, at, yaw, status =>
                {
                    if (answered) return;
                    answered = true;
                    pack.PendingMoves.Remove(id);
                    if (done == null || scope.Ended || !pack.Live) return;
                    pack.Scheduler.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote,
                        Args = new[]
                        {
                            pack.Handles.Get(id), DynValue.NewBoolean(status == null),
                            status == null ? DynValue.Nil : DynValue.NewString(RespawnWhy(status)),
                        },
                    });
                });
            }
            catch (Exception e)
            {
                answered = true;
                pack.PendingMoves.Remove(id);
                Failed(pack, c.Name, e);
                return No("unavailable");
            }
            finally { Excuse(pack, began); }
            return DynValue.True;
        }

        public static DynValue Shake(PlayerRef p, CallCtx c)
        {
            float seconds = Number(c, 0, Limits.MinShakeSeconds, Limits.MaxShakeSeconds);
            float strength = Number(c, 1, 0f, Limits.MaxShakeStrength);
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (!p.Host.IsAuthority) return No("not the host");
            if (p.Host.PlayerById(p.Id) == null) return No("player left");
            double now = p.Host.RealTime;
            if (pack.ShakeAt.TryGetValue(p.Id, out var last) && now - last < Limits.ShakeGapSeconds) return No("too soon");
            long began = pack.Clock.Ticks();
            try
            {
                if (!p.Host.Shake(p.Id, seconds, strength)) return No("unavailable");
            }
            catch (Exception e)
            {
                Failed(pack, c.Name, e);
                return No("unavailable");
            }
            finally { Excuse(pack, began); }
            pack.ShakeAt[p.Id] = now;
            return DynValue.True;
        }

        // False for NaN too.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;

        public static DynValue FreeSpots(PlayerRef p, CallCtx c)
        {
            double count = c.ArgNumber(0);
            if (!(count >= 1 && count <= Limits.MaxSpots && count == Math.Floor(count)))
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (a whole number from 1 to " + Limits.MaxSpots + ")");
            var pack = c.Pack;
            var info = p.Host.PlayerById(p.Id);
            if (info == null) return None("player left");
            if (p.Host.State(p.Id, PlayerState.Dead) == true) return None("dead");      // the body stays for a moment
            if (!info.Value.HasPosition) return None("no position");
            if (p.Host.State(p.Id, PlayerState.Seated) == true) return None("seated");
            if (p.Host.State(p.Id, PlayerState.InWater) == true) return None("in water");
            double now = p.Host.RealTime;
            if (now - pack.SpotsAt < Limits.SpotsGapSeconds) return None("too soon");
            pack.SpotsAt = now;
            var list = new Table(c.Exec.GetScript());
            long began = pack.Clock.Ticks();
            try
            {
                foreach (var spot in p.Host.Spots(p.Id, (int)count))
                {
                    var t = new Table(c.Exec.GetScript());
                    t.Set("x", DynValue.NewNumber(spot.X));
                    t.Set("y", DynValue.NewNumber(spot.Y));
                    t.Set("z", DynValue.NewNumber(spot.Z));
                    list.Append(DynValue.NewTable(t));
                }
            }
            catch (Exception e)
            {
                Failed(pack, c.Name, e);
                return None("unavailable");
            }
            finally { Excuse(pack, began); }
            return DynValue.NewTable(list);
        }

        public static DynValue Tint(PlayerRef p, CallCtx c)
        {
            Rgb? colour = null;
            if (c.Args[0].IsNil())
            {
                if (!c.Args[1].IsNil() || !c.Args[2].IsNil())       // a colour with a part missing, not "take it back"
                    throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (number expected, got nil)");
            }
            else colour = new Rgb(Part(c, 0), Part(c, 1), Part(c, 2));
            if (!p.Host.IsAuthority) return No("not the host");
            if (c.Scope.Ended) return No("stopped");
            if (p.Host.PlayerById(p.Id) == null) return No("player left");
            var why = c.Pack.Scheduler.Tints.Set(c.Scope, p.Id, colour);
            return why == null ? DynValue.True : No(why);
        }

        public static DynValue Outfit(PlayerRef p, CallCtx c)
        {
            if (c.Args[0].Type != DataType.Boolean)
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (boolean expected, got " + c.Args[0].Type.ToLuaTypeString() + ")");
            if (!p.Host.IsAuthority) return No("not the host");
            if (c.Scope.Ended) return No("stopped");
            if (p.Host.PlayerById(p.Id) == null) return No("player left");
            var why = c.Pack.Scheduler.Outfits.Set(c.Scope, p.Id, c.Args[0].Boolean);
            return why == null ? DynValue.True : No(why);
        }

        private static float Part(CallCtx c, int i) => Number(c, i, 0f, 1f);

        // A number argument clamped to the range; NaN throws.
        private static float Number(CallCtx c, int i, float min, float max)
        {
            double v = c.ArgNumber(i);
            if (double.IsNaN(v)) throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + c.Name + "' (not a number)");
            return (float)Math.Max(min, Math.Min(max, v));
        }
    }
}
