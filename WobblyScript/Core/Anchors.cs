using System;
using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>
    /// Who holds whom with <c>player:anchor</c>: keys off and on their feet at a place. Each scope has at most one hold on a
    /// player and the newest one decides the place; when none is left the game gives everything back.
    /// </summary>
    internal sealed class Anchors
    {
        internal sealed class Entry
        {
            public Scope Scope;
            /// <summary>Null until they stand still, and in a vehicle.</summary>
            public Spot? Place;
            /// <summary>Held where they sit, with the vehicle.</summary>
            public bool InVehicle;
            public double Since;
            /// <summary>Without a place: the feet at the last look, and since when somebody with a body has been looked at.</summary>
            public Spot? LastFeet;
            public double LooksFrom;
        }

        private sealed class Body
        {
            /// <summary>Newest last.</summary>
            public readonly List<Entry> Entries = new List<Entry>();
            /// <summary>The body that was stood at the place, 0 when it can't be told; null: they're to be brought there.</summary>
            public int? BodyId;
            public double NextCheck, PutBackAt;
            public Entry Newest => Entries[Entries.Count - 1];
        }

        private readonly Dictionary<uint, Body> players = new Dictionary<uint, Body>();
        private readonly IHost host;
        private readonly LogOnce once;
        private readonly MoveQueue moves;

        public Anchors(IHost host, LogOnce once, MoveQueue moves)
        {
            this.host = host;
            this.once = once;
            this.moves = moves;
        }

        /// <summary>Takes hold, at the place or where they are.</summary>
        /// <returns>null, or why not.</returns>
        public string Anchor(Scope scope, uint id, Spot? place)
        {
            players.TryGetValue(id, out var b);
            var own = b?.Entries.Find(e => e.Scope == scope);
            var at = place;
            bool here = false, inVehicle = false;
            if (!at.HasValue)
            {
                if (own != null) return null;
                inVehicle = b?.Newest.InVehicle == true;
                // A drive under way holds its new vehicle when they're in it.
                if (b == null && !moves.Driving(id))
                {
                    if (host.State(id, PlayerState.Seated) == true)
                    {
                        if (host.HoldVehicle(id) != null) return "seated";
                        inVehicle = true;
                    }
                    // With moves before it, a check takes hold once they're done.
                    else if (!moves.Busy(id))
                    {
                        if (host.Look(id)?.Lying == true) at = Feet(id);
                        here = !at.HasValue;
                    }
                }
            }

            // To a place they go on foot.
            else if (b?.Newest.InVehicle == true) host.LetGo(id);

            var entry = new Entry { Scope = scope, Place = at ?? b?.Newest.Place, InVehicle = inVehicle, Since = own?.Since ?? host.RealTime };
            if (b == null) players.Add(id, b = new Body());
            int index = b.Entries.IndexOf(own);
            if (own != null) b.Entries.RemoveAt(index);
            b.Entries.Add(entry);
            if (!scope.AnchorUndo)
            {
                scope.AnchorUndo = true;    // one undo per scope, however often it anchors
                scope.OnEnd(() => Drop(scope));
            }
            if (here)
            {
                host.KeysOff(id);
                entry.LastFeet = Feet(id);
                entry.LooksFrom = host.RealTime;
                b.NextCheck = host.RealTime + Limits.HoldCheckSeconds;
            }
            if (!at.HasValue) return null;

            var why = Send(id, entry);
            // Refused before anything happened: as it was. (A move that failed has taken its entry out itself.)
            if (why != null && b.Entries.Remove(entry))
            {
                if (own != null) b.Entries.Insert(index, own);
                else if (b.Entries.Count == 0) players.Remove(id);
            }
            return why;
        }

        /// <summary>The pack lets go of this player; true also when it didn't hold them.</summary>
        public void Release(PackRuntime pack, uint id)
        {
            if (players.TryGetValue(id, out var b)) Remove(id, b, e => e.Scope.Pack == pack);
        }

        // The scope ended: at once, as there may be no later tick.
        private void Drop(Scope scope)
        {
            foreach (var id in players.Keys.ToList()) Remove(id, players[id], e => e.Scope == scope);
        }

        private void Remove(uint id, Body b, Predicate<Entry> which)
        {
            var newest = b.Newest;
            if (b.Entries.RemoveAll(which) == 0) return;
            if (b.Entries.Count == 0) Free(id);
            else if (b.Newest != newest)
            {
                // To the other one's place.
                b.BodyId = null;
                b.NextCheck = 0;
            }
        }

        private void Free(uint id)
        {
            players.Remove(id);
            host.LetGo(id);
        }

        /// <summary>Whether anybody holds this player.</summary>
        public bool Holds(uint id) => players.ContainsKey(id);

        /// <summary>A drive is about to move them into its vehicle.</summary>
        public void BeforeSeat(uint id) => host.LetGo(id);

        /// <summary>A drive has seated them: a held player's vehicle is held too. Whether it did.</summary>
        public bool HoldSeated(uint id)
        {
            if (!players.ContainsKey(id)) return false;
            host.HoldVehicle(id);
            return true;
        }

        /// <summary>A player left the game.</summary>
        public void Left(uint id)
        {
            if (players.ContainsKey(id)) Free(id);
        }

        /// <summary>After the packs have stopped, which let go of everyone.</summary>
        public void Clear() => players.Clear();

        /// <summary>The game is about to be asked for a move.</summary>
        public void Starting(uint id, MoveQueue.Move move)
        {
            if (move.Hold != null && players.TryGetValue(id, out var b) && b.Entries.Contains(move.Hold)
                && host.State(id, PlayerState.Seated) != true)
                host.KeysOff(id);
        }

        /// <summary>A move is over: its own of a hold, or a script's teleport or respawn.</summary>
        public void Finished(uint id, MoveQueue.Move move, string why)
        {
            if (!players.TryGetValue(id, out var b)) return;
            var hold = move.Hold;
            if (move.Kind == MoveQueue.MoveKind.Drive)
            {
                if (why == Reasons.NewerMove) return;
                // In the new vehicle, still in the one they were held in, or held on foot wherever they are now.
                b.Newest.InVehicle = why == null || b.Newest.InVehicle && host.State(id, PlayerState.Seated) == true;
                b.Newest.Place = null;
                return;
            }
            if (why == null)
            {
                if (hold == null ? !move.At.HasValue : !b.Entries.Contains(hold))
                {
                    // Not where the newest one wants them (respawn(), or a hold let go before its move arrived): back there.
                    b.BodyId = null;
                    b.NextCheck = 0;
                    return;
                }
                if (b.Newest.InVehicle)
                {
                    // The move took them out.
                    host.LetGo(id);
                    b.Newest.InVehicle = false;
                }
                // A hold's own too: an earlier move of a script may have set another one.
                if (hold == null) b.Newest.Place = move.At;
                else hold.Place = move.At;
                Stand(id, b);
                return;
            }
            if (hold == null || why == Reasons.NewerMove) return;
            if (why == Reasons.PlayerLeft) Free(id);
            else if (why == "dead" || why == "no character")
            {
                hold.Place = move.At;       // a move before this one may have set another one
                b.BodyId = null;            // the next body goes there
            }
            else if (b.Entries.Contains(hold))
            {
                host.Log(LogLevel.Warning, "[" + hold.Scope.Pack.Info.Id + "] player:anchor: " +
                    Texts.CleanName(host.PlayerById(id)?.Name) + " couldn't be moved: " + why);
                Remove(id, b, e => e == hold);
            }
        }

        public void Tick()
        {
            if (players.Count == 0) return;
            double now = host.RealTime;
            foreach (var id in players.Keys.ToList())
            {
                var b = players[id];
                Remind(b, now);
                if (now < b.NextCheck || moves.Busy(id)) continue;
                b.NextCheck = now + Limits.HoldCheckSeconds;
                Check(id, b, now);
            }
        }

        private void Check(uint id, Body b, double now)
        {
            var entry = b.Newest;
            var look = host.State(id, PlayerState.Dead) == true ? null : host.Look(id);
            if (!look.HasValue || look.Value.Seated) entry.LastFeet = null;     // looking for a place starts anew
            if (!look.HasValue) return;
            if (entry.InVehicle)
            {
                if (!look.Value.Seated)
                {
                    // They got out: held where they are.
                    host.LetGo(id);
                    entry.InVehicle = false;
                    entry.Place = null;
                    Settle(id, b, look.Value, now);
                }
                else if (!host.VehicleHeld(id)) host.HoldVehicle(id);
            }
            else if (look.Value.Seated)
            {
                host.LetGo(id);     // before the move takes them out
                b.BodyId = null;
                if (entry.Place.HasValue) Send(id, entry);
            }
            else if (!entry.Place.HasValue) Settle(id, b, look.Value, now);
            else if (b.BodyId == null || (host.BodyId(id) ?? 0) != b.BodyId) Send(id, entry);
            else if (look.Value.KeysOn || look.Value.Lying) Stand(id, b);
            else
            {
                var feet = Feet(id);
                if (!feet.HasValue) return;
                double away = Distance(feet.Value, entry.Place.Value);
                if (away > Limits.HoldGoneMeters)
                {
                    // Nothing a script did: the host's "bring", or the game.
                    entry.Place = new Spot(new ScriptPosition(feet.Value.At.X, feet.Value.At.Y, feet.Value.At.Z, entry.Place.Value.At.Yaw),
                        entry.Place.Value.Faces);
                    Stand(id, b);
                }
                else if (away > Limits.HoldSlackMeters && now >= b.PutBackAt)
                {
                    b.PutBackAt = now + Limits.HoldPutBackSeconds;
                    Send(id, entry);
                }
            }
        }

        // No place yet: where they are once they stand still.
        private void Settle(uint id, Body b, HoldLook look, double now)
        {
            var entry = b.Newest;
            var feet = Feet(id);
            if (!feet.HasValue) return;
            if (look.Lying)
            {
                entry.Place = feet;
                Send(id, entry);
                return;
            }
            if (look.KeysOn) host.KeysOff(id);
            if (!entry.LastFeet.HasValue) entry.LooksFrom = now;
            bool still = entry.LastFeet.HasValue && Distance(feet.Value, entry.LastFeet.Value) < Limits.HoldStillMeters;
            entry.LastFeet = feet;
            if (!still && now - entry.LooksFrom < Limits.HoldSettleSeconds) return;
            entry.Place = feet;
            if (host.State(id, PlayerState.InWater) != true) host.Stand(id, null);
            b.BodyId = host.BodyId(id) ?? 0;
        }

        private void Stand(uint id, Body b)
        {
            host.KeysOff(id);
            host.Stand(id, b.Newest.Place?.Yaw);
            b.BodyId = host.BodyId(id) ?? 0;
        }

        private string Send(uint id, Entry entry) => moves.Add(id, new MoveQueue.Move
        {
            Pack = entry.Scope.Pack, Scope = entry.Scope, Kind = MoveQueue.MoveKind.Teleport, At = entry.Place,
            Name = "player.anchor", Hold = entry, Done = _ => { },
        });

        // Once per scope: the host may not know that somebody is still held.
        private void Remind(Body b, double now)
        {
            foreach (var entry in b.Entries)
            {
                var scope = entry.Scope;
                if (scope.HoldTold || now - entry.Since < Limits.HoldRemindSeconds) continue;
                scope.HoldTold = true;
                int n = players.Values.Count(p => p.Entries.Exists(e => e.Scope == scope));
                host.Feed(Texts.Cut(scope.Pack.Name + " has held " + n + (n == 1 ? " player" : " players") +
                    " for a minute. Stopping the mode lets them go", Limits.ReasonChars));
            }
        }

        private Spot? Feet(uint id)
        {
            try
            {
                var at = host.Feet(id);     // not PlayerById's position, which is the body's middle
                return at.HasValue ? new Spot(new ScriptPosition(at.Value.X, at.Value.Y, at.Value.Z), false) : (Spot?)null;
            }
            catch (Exception e)
            {
                once.Log(LogLevel.Warning, "feet", e.GetType().Name, "reading where a player stands failed: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        private static double Distance(Spot a, Spot b)
        {
            double x = a.At.X - b.At.X, y = a.At.Y - b.At.Y, z = a.At.Z - b.At.Z;
            return Math.Sqrt(x * x + y * y + z * z);
        }
    }
}
