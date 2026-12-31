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
        internal static string RespawnWhy(string status) => status == "RespawnNotAllowed" ? "respawn not allowed" : Why(status);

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

        /// <summary>Gives the move to the <see cref="MoveQueue"/>. Null, or why it was refused.</summary>
        internal static string Move(PlayerRef p, CallCtx c, ScriptPosition at, float? yaw, DynValue done)
        {
            if (!Fits(at, yaw))
                return Words.For(c.Pack, Refusal.BadPosition);

            if (!p.Host.IsAuthority) return Reasons.NotHost;
            if (p.Host.PlayerById(p.Id) == null) return Reasons.PlayerLeft;

            return Add(c, p.Id, MoveQueue.MoveKind.Teleport, Facing(at, yaw), done);
        }

        internal static DynValue RespawnAt(PlayerRef p, CallCtx c, ScriptPosition? at, float? yaw, DynValue done)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (at.HasValue && (!Fits(at.Value.X) || !Fits(at.Value.Y) || !Fits(at.Value.Z))) return No(Words.For(pack, Refusal.BadPosition));
            if (yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value))) return No(Words.For(pack, Refusal.BadPosition));

            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);

            var why = Add(c, p.Id, MoveQueue.MoveKind.Respawn, at.HasValue ? Facing(at.Value, yaw) : (Spot?)null, done);
            return why == null ? DynValue.True : No(why);
        }

        internal static DynValue Anchor(PlayerRef p, CallCtx c, ScriptPosition? at, float? yaw)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (at.HasValue && !Fits(at.Value, yaw)) return No(Words.For(pack, Refusal.BadPosition));
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            if (c.Scope.Ended) return No(Words.For(pack, Refusal.Stopped));
            long began = pack.Clock.Ticks();
            var why = pack.Scheduler.Anchors.Anchor(c.Scope, p.Id, at.HasValue ? Facing(at.Value, yaw) : (Spot?)null);
            Excuse(pack, began);
            return why == null ? DynValue.True : No(why);
        }

        public static DynValue Release(PlayerRef p, CallCtx c)
        {
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null) return No(Reasons.PlayerLeft);
            c.Pack.Scheduler.Anchors.Release(c.Pack, p.Id);
            return DynValue.True;
        }

        /// <summary>A null view: the player's own camera again. <paramref name="refusal"/>: the places couldn't be read.</summary>
        internal static DynValue Camera(PlayerRef p, CallCtx c, View? view, string refusal)
        {
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.PlayersControl, c.Name);
            if (denied != null) return No(denied);
            if (refusal != null) return No(refusal);
            if (!p.Host.IsAuthority) return No(Reasons.NotHost);
            if (p.Host.PlayerById(p.Id) == null || view?.Other is uint other && p.Host.PlayerById(other) == null)
                return No(Reasons.PlayerLeft);
            if (view.HasValue && c.Scope.Ended) return No(Words.For(pack, Refusal.Stopped));
            long began = pack.Clock.Ticks();
            string why = null;
            if (view.HasValue) why = pack.Scheduler.Cameras.Set(c.Scope, p.Id, view.Value);
            else pack.Scheduler.Cameras.Release(pack, p.Id);
            Excuse(pack, began);
            return why == null ? DynValue.True : No(why);
        }

        private static bool Fits(ScriptPosition at, float? yaw) =>
            Fits(at.X) && Fits(at.Y) && Fits(at.Z) && !(yaw.HasValue && (float.IsNaN(yaw.Value) || float.IsInfinity(yaw.Value)));

        private static Spot Facing(ScriptPosition at, float? yaw) =>
            new Spot(new ScriptPosition(at.X, at.Y, at.Z, yaw ?? 0), yaw.HasValue);

        private static string Add(CallCtx c, uint id, MoveQueue.MoveKind kind, Spot? at, DynValue done)
        {
            var pack = c.Pack;
            // The game may answer before it returns, which frees the player's queue: the work queue needs its own limit.
            if (done != null && pack.Queue.Capped >= Limits.MaxQueue) return Words.For(pack, Refusal.Busy);
            var move = new MoveQueue.Move { Pack = pack, Scope = c.Scope, Kind = kind, At = at, Name = c.Name, Done = Answer(c, id, done) };
            long began = pack.Clock.Ticks();
            var why = pack.Scheduler.Moves.Add(id, move);
            Excuse(pack, began);
            return why;
        }

        // Queues the script's done for the move's answer, unless its scope has ended by then.
        private static Action<string> Answer(CallCtx c, uint id, DynValue done)
        {
            if (done == null) return _ => { };
            var pack = c.Pack;
            var scope = c.Scope;
            uint? actor = pack.CurrentActor, remote = pack.CurrentRemote;
            bool fromRemote = pack.FromRemote;
            uint? about = pack.CurrentAbout;
            var what = c.Name + " done" + CoreApi.Where(c);
            return why =>
            {
                if (scope.Ended || !pack.Live) return;
                // Always queued: the game may answer before it returns.
                pack.Scheduler.Enqueue(new WorkItem
                {
                    Pack = pack, Scope = scope, Fn = done, What = what, Actor = actor, RemoteFrom = remote, FromRemote = fromRemote, About = about,
                    Args = new[]
                    {
                        pack.Handles.Get(id), DynValue.NewBoolean(why == null),
                        why == null ? DynValue.Nil : DynValue.NewString(why),
                    },
                });
            };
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
