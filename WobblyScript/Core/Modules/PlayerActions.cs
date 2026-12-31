using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>What a script does to a player: <c>p:teleport</c>, <c>p:free_spots</c>, <c>p:tint</c>, the outfit, <c>p:respawn</c> and <c>p:shake</c>.</summary>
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

        // The game's own work isn't the script's: like a module call, the longest one of a resume doesn't count against its time.
        internal static void Excuse(PackRuntime pack, long began) =>
            pack.Guard?.Excuse((pack.Clock.Ticks() - began) / (double)pack.Clock.TicksPerMs);

        internal static void Failed(PackRuntime pack, string name, Exception e) =>
            pack.Scheduler.Once.Log(LogLevel.Warning, "player " + name, e.GetType().Name,
                "[" + pack.Info.Id + "] " + name + " failed: " + e);

        internal static DynValue TeleportTo(PlayerRef p, CallCtx c, ScriptPosition at, float? yaw, DynValue done)
        {
            var why = Move(p, c, at, yaw, done);
            return why == null ? DynValue.True : No(why);
        }

        /// <summary>Asks the game to move the player. Null, or why it didn't ask.</summary>
        internal static string Move(PlayerRef p, CallCtx c, ScriptPosition at, float? yaw, DynValue done)
        {
            if (!Fits(at.X) || !Fits(at.Y) || !Fits(at.Z) || yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value)))
                return Words.For(c.Pack, Refusal.BadPosition);

            if (!p.Host.IsAuthority) return Reasons.NotHost;
            if (p.Host.PlayerById(p.Id) == null) return Reasons.PlayerLeft;

            var pack = c.Pack;
            uint id = p.Id;
            // The game may answer before Teleport returns, which frees the slot: the queue needs its own limit.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return Words.For(c.Pack, Refusal.Busy);
            if (pack.PendingMoves.Count >= Limits.MaxPendingMoves || !pack.PendingMoves.Add(id)) return Words.For(c.Pack, Refusal.Busy);
            var scope = c.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote;
            bool fromRemote = pack.FromRemote;
            uint? about = pack.CurrentAbout;
            var what = c.Name + " done" + CoreApi.Where(c);
            bool answered = false;
            long began = pack.Clock.Ticks();
            try
            {
                p.Host.Teleport(id, (float)at.X, (float)at.Y, (float)at.Z, yaw, status =>
                {
                    if (answered) return;
                    answered = true;
                    pack.PendingMoves.Remove(id);
                    if (done == null || scope.Ended || !pack.Live) return;
                    // Always queued: the game may answer before Teleport returns.
                    pack.Scheduler.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote, FromRemote = fromRemote, About = about,
                        Args = new[]
                        {
                            pack.Handles.Get(id), DynValue.NewBoolean(status == null),
                            status == null ? DynValue.Nil : DynValue.NewString(Words.FromGame(pack, Why(status))),
                        },
                    });
                });
            }
            catch (Exception e)
            {
                answered = true;
                pack.PendingMoves.Remove(id);
                Failed(pack, c.Name, e);
                return Words.For(c.Pack, Refusal.Unavailable);
            }
            finally { Excuse(pack, began); }
            return null;
        }

        internal static DynValue RespawnAt(PlayerRef p, CallCtx c, ScriptPosition? at, float? yaw, DynValue done)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            Vec3? spot = null;
            if (at.HasValue)
            {
                var a = at.Value;
                if (!Fits(a.X) || !Fits(a.Y) || !Fits(a.Z)) return No(Words.For(pack, Refusal.BadPosition));
                spot = new Vec3 { X = (float)a.X, Y = (float)a.Y, Z = (float)a.Z };
            }
            if (yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value))) return No(Words.For(pack, Refusal.BadPosition));

            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);

            uint id = p.Id;
            // As in Teleport: one move at a time per player, and the queue has its own limit.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return No(Words.For(c.Pack, Refusal.Busy));
            if (pack.PendingMoves.Count >= Limits.MaxPendingMoves || pack.PendingMoves.Contains(id)) return No(Words.For(c.Pack, Refusal.Busy));
            double now = p.Host.RealTime;
            if (pack.RespawnAt.TryGetValue(id, out var last) && now - last < Limits.RespawnGapSeconds) return No(Reasons.TooSoon);
            pack.PendingMoves.Add(id);
            pack.RespawnAt[id] = now;
            var scope = c.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote;
            bool fromRemote = pack.FromRemote;
            uint? about = pack.CurrentAbout;
            var what = c.Name + " done" + CoreApi.Where(c);
            bool answered = false;
            long began = pack.Clock.Ticks();
            try
            {
                p.Host.Respawn(id, spot, yaw, status =>
                {
                    if (answered) return;
                    answered = true;
                    pack.PendingMoves.Remove(id);
                    if (done == null || scope.Ended || !pack.Live) return;
                    pack.Scheduler.Enqueue(new WorkItem
                    {
                        Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote, FromRemote = fromRemote, About = about,
                        Args = new[]
                        {
                            pack.Handles.Get(id), DynValue.NewBoolean(status == null),
                            status == null ? DynValue.Nil : DynValue.NewString(Words.FromGame(pack, RespawnWhy(status))),
                        },
                    });
                });
            }
            catch (Exception e)
            {
                answered = true;
                pack.PendingMoves.Remove(id);
                Failed(pack, c.Name, e);
                return No(Words.For(c.Pack, Refusal.Unavailable));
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
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            long began = pack.Clock.Ticks();
            try
            {
                if (!p.Host.Shake(p.Id, seconds, strength)) return No(Words.For(c.Pack, Refusal.Unavailable));
            }
            catch (Exception e)
            {
                Failed(pack, c.Name, e);
                return No(Words.For(c.Pack, Refusal.Unavailable));
            }
            finally { Excuse(pack, began); }
            return DynValue.True;
        }

        // False for NaN too.
        private static bool Fits(double v) => Math.Abs(v) <= Limits.MaxCoordinate;

        /// <summary>The count the script asked for is the first argument. Null with why not.</summary>
        internal static List<Vec3> Spots(PlayerRef p, CallCtx c, out string refusal)
        {
            double count = c.ArgNumber(0);
            if (!(count >= 1 && count <= Limits.MaxSpots && count == Math.Floor(count)))
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (a whole number from 1 to " + Limits.MaxSpots + ")");
            var pack = c.Pack;
            var info = p.Host.PlayerById(p.Id);
            if (info == null) refusal = Reasons.PlayerLeft;
            else if (p.Host.State(p.Id, PlayerState.Dead) == true) refusal = "dead";      // the body stays for a moment
            else if (!info.Value.HasPosition) refusal = Reasons.NoPosition;
            else if (p.Host.State(p.Id, PlayerState.Seated) == true) refusal = "seated";
            else if (p.Host.State(p.Id, PlayerState.InWater) == true) refusal = "in water";
            else if (!pack.SpotsBucket.Take(p.Host.RealTime)) refusal = Reasons.TooSoon;
            else refusal = null;
            if (refusal != null) return null;
            long began = pack.Clock.Ticks();
            try { return new List<Vec3>(p.Host.Spots(p.Id, (int)count)); }
            catch (Exception e)
            {
                Failed(pack, c.Name, e);
                refusal = Words.For(pack, Refusal.Unavailable);
                return null;
            }
            finally { Excuse(pack, began); }
        }

        internal static DynValue TintTo(PlayerRef p, CallCtx c, Rgb? colour)
        {
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (c.Scope.Ended) return No(Words.For(c.Pack, Refusal.Stopped));
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            var why = c.Pack.Scheduler.Tints.Set(c.Scope, p.Id, colour);
            return why == null ? DynValue.True : No(Words.FromGame(c.Pack, why));
        }

        public static DynValue Outfit(PlayerRef p, CallCtx c)
        {
            if (c.Args[0].Type != DataType.Boolean)
                throw new ScriptRuntimeException("bad argument #1 to '" + c.Name + "' (boolean expected, got " + c.Args[0].Type.ToLuaTypeString() + ")");
            return OutfitTo(p, c, c.Args[0].Boolean);
        }

        internal static DynValue OutfitTo(PlayerRef p, CallCtx c, bool wear)
        {
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (c.Scope.Ended) return No(Words.For(c.Pack, Refusal.Stopped));
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            var why = c.Pack.Scheduler.Outfits.Set(c.Scope, p.Id, wear);
            return why == null ? DynValue.True : No(Words.FromGame(c.Pack, why));
        }

        // A number argument clamped to the range; NaN throws.
        internal static float Number(CallCtx c, int i, float min, float max)
        {
            double v = c.ArgNumber(i);
            if (double.IsNaN(v)) throw new ScriptRuntimeException("bad argument #" + (i + 1) + " to '" + c.Name + "' (not a number)");
            return (float)Math.Max(min, Math.Min(max, v));
        }
    }
}
