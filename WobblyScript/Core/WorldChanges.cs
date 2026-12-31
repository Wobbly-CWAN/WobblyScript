using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// The hour of day and the weather. Both are the game's own, so the game saves them in the world's slot itself. What a
    /// mode changes goes back when the mode ends, if nobody changed it since, and a save during the mode gets the value from
    /// before.
    /// </summary>
    internal sealed class WorldChanges
    {
        /// <summary>The hour or the weather as a mode holds it; the weather as its place in the game's list.</summary>
        private sealed class Hold
        {
            public Scope Holder;
            /// <summary>What goes back.</summary>
            public double Before;
            /// <summary>What the mode set; for the clock, which runs on, what the last look found.</summary>
            public double Seen;
        }

        private readonly Scheduler scheduler;
        /// <summary>The scopes that have something to put back when they end.</summary>
        private readonly HashSet<Scope> holders = new HashSet<Scope>();
        private Hold heldHour, heldWeather;     // null: nothing goes back
        private double nextLook;
        public WorldChanges(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        public void Clear()
        {
            holders.Clear();
            heldHour = heldWeather = null;
        }

        public void Tick()
        {
            if (Host.RealTime < nextLook) return;
            nextLook = Host.RealTime + Limits.WorldLookSeconds;
            Look();
        }

        /// <summary>The game is about to save: what a mode holds is saved as it was before the mode.</summary>
        public void Saving()
        {
            Look();
            if (heldHour != null || heldWeather != null) Host.SetSaved(heldHour?.Before, (int?)heldWeather?.Before);
        }

        // A mode loses what somebody else changed: the clock by a jump (a stopped one is none), the weather by any other one.
        private void Look()
        {
            if (heldHour != null && Host.Hour() is double hour)
            {
                if (Apart(hour, heldHour.Seen) > Limits.HourTolerance) heldHour = null;
                else heldHour.Seen = hour;
            }
            if (heldWeather != null && Host.Weather() != heldWeather.Seen) heldWeather = null;
        }

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        public DynValue Hour()
        {
            var hour = Host.Hour();
            return hour.HasValue ? DynValue.NewNumber(hour.Value) : DynValue.Nil;
        }

        public DynValue Weather()
        {
            var all = Host.Weathers();
            int now = Host.Weather();
            return now >= 0 && now < all.Count ? DynValue.NewString(all[now]) : DynValue.Nil;
        }

        public DynValue Weathers(CallCtx c)
        {
            var list = new Table(c.Exec.GetScript());
            foreach (var id in Host.Weathers()) list.Append(DynValue.NewString(id));
            return DynValue.NewTable(list);
        }

        public DynValue SetHour(CallCtx c)
        {
            var pack = c.Pack;
            double? hour = c.Args[0].IsNil() ? (double?)null : c.ArgNumber(0);
            bool option = Option(c);
            bool inDay = hour >= 0 && hour < 24;
            if (hour.HasValue && !inDay)
                throw new ScriptRuntimeException(c.Name + ": 0 to 24, 24 not included, got " + hour.Value.ToString(CultureInfo.InvariantCulture));
            var refused = Refused(c);
            if (refused != null) return No(refused);
            if (!hour.HasValue) return PutBackNow(c, ref heldHour, Host.SetHour);
            Look();
            var before = Host.Hour();
            if (!before.HasValue || !Host.Day().HasValue) return No(Reasons.NotNow);
            long began = pack.Clock.Ticks();
            try
            {
                if (!Host.SetHour(hour.Value)) return No(Reasons.NotNow);
                var after = Host.Hour();
                if (!after.HasValue || Apart(after.Value, hour.Value) > Limits.HourTolerance) return No(Reasons.GameRefused);
                Wrote(c, ref heldHour, option, before, after.Value);
                return DynValue.True;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        public DynValue SetWeather(CallCtx c)
        {
            var pack = c.Pack;
            var id = c.Args[0].IsNil() ? null : c.ArgString(0);
            bool option = Option(c);
            var refused = Refused(c);
            if (refused != null) return No(refused);
            if (id == null) return PutBackNow(c, ref heldWeather, index => Host.SetWeather((int)index));
            var all = Host.Weathers();
            if (all.Count == 0) return No(Reasons.NotNow);
            int index = -1;
            for (int i = 0; i < all.Count && index < 0; i++)
                if (all[i] == id) index = i;
            if (index < 0)
                throw new ScriptRuntimeException("no weather '" + Texts.Cut(id, Limits.TraceNameChars) + "'" + Members.DidYouMean(id, all));
            Look();
            int current = Host.Weather();
            long began = pack.Clock.Ticks();
            try
            {
                if (!Host.SetWeather(index)) return No(Reasons.NotNow);
                if (Host.Weather() != index) return No(Reasons.GameRefused);
                Wrote(c, ref heldWeather, option, current >= 0 ? current : (double?)null, index);
                return DynValue.True;
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        private string Refused(CallCtx c)
        {
            var denied = CorePermissions.Check(c.Pack, CorePermissions.WorldWeather, c.Name);
            if (denied != null) return denied;
            if (!Host.IsAuthority) return Reasons.NotHost;
            return c.Scope.Ended ? Reasons.Stopped : null;
        }

        // The one option: keep.
        private static bool Option(CallCtx c)
        {
            bool value = false;
            if (c.Args[1].IsNil()) return false;
            foreach (var pair in c.ArgTable(1).Pairs)
            {
                var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                if (key != "keep")
                    throw new ScriptRuntimeException(c.Name + (key == "restore"
                        ? ": a mode puts it back by itself; {keep = true} leaves it"
                        : ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars)));
                if (pair.Value.Type != DataType.Boolean) throw new ScriptRuntimeException(c.Name + ": keep must be true or false");
                value = pair.Value.Boolean;
            }
            return value;
        }

        // A change that held. Whoever made it is the last writer: only a mode that didn't say keep puts it back.
        private void Wrote(CallCtx c, ref Hold held, bool option, double? before, double set)
        {
            if (option || c.Scope.Mode == null || !before.HasValue)
            {
                held = null;
                return;
            }
            if (held?.Holder != c.Scope)
            {
                held = new Hold { Holder = c.Scope, Before = before.Value };
                if (holders.Add(c.Scope)) c.Scope.OnEnd(() => PutBack(c.Scope));      // one per scope; an error in it is logged by the scope
            }
            held.Seen = set;
        }

        // set_hour(nil) and set_weather(nil).
        private DynValue PutBackNow(CallCtx c, ref Hold held, Func<double, bool> set)
        {
            Look();
            var before = Release(ref held, c.Scope);
            if (!before.HasValue) return DynValue.True;
            long began = c.Pack.Clock.Ticks();
            try { return set(before.Value) ? DynValue.True : No(Reasons.NotNow); }
            finally { PlayerActions.Excuse(c.Pack, began); }
        }

        // What the scope still holds, which it then doesn't.
        private static double? Release(ref Hold held, Scope scope)
        {
            if (held?.Holder != scope) return null;
            var before = held.Before;
            held = null;
            return before;
        }

        // The scope ended. No rate and no readback.
        private void PutBack(Scope scope)
        {
            holders.Remove(scope);
            if (!Host.IsAuthority) return;          // the clock and the weather are the host's to change
            Look();
            var hour = Release(ref heldHour, scope);
            var weather = (int?)Release(ref heldWeather, scope);
            if (hour.HasValue) Host.SetHour(hour.Value);
            if (weather.HasValue) Host.SetWeather(weather.Value);
        }

        // Between two hours, round the clock: 23.9 and 0.1 are 0.2 apart.
        private static double Apart(double a, double b)
        {
            double d = Math.Abs(a - b) % 24;
            return Math.Min(d, 24 - d);
        }

        /// <summary>
        /// The ids of the game's weathers, from their asset names in its order: lowercase, other runs of characters as one
        /// <c>_</c>, without a leading <c>weather_</c> or a trailing <c>_weather</c> or <c>_weatherdata</c>. A later equal one
        /// gets <c>_2</c>, <c>_3</c>; one without a name is <c>weather_&lt;place&gt;</c>.
        /// </summary>
        internal static List<string> Ids(IReadOnlyList<string> names)
        {
            var ids = new List<string>(names.Count);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++)
            {
                var id = Id(names[i]);
                if (id.Length == 0) id = "weather_" + i;
                var free = id;
                for (int n = 2; !taken.Add(free); n++) free = id + "_" + n;
                ids.Add(free);
            }
            return ids;
        }

        private static string Id(string name)
        {
            if (name == null) return "";
            var text = new StringBuilder(name.Length);
            foreach (var ch in name.ToLowerInvariant())
                if (ch >= 'a' && ch <= 'z' || ch >= '0' && ch <= '9') text.Append(ch);
                else if (text.Length > 0 && text[text.Length - 1] != '_') text.Append('_');
            var id = text.ToString().TrimEnd('_');
            if (id.StartsWith("weather_", StringComparison.Ordinal)) id = id.Substring("weather_".Length);
            foreach (var end in new[] { "_weather", "_weatherdata" })
                if (id.EndsWith(end, StringComparison.Ordinal)) return id.Substring(0, id.Length - end.Length);
            return id;
        }
    }
}
