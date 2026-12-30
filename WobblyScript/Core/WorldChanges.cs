using System;
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// The hour of day and the weather. Both are the game's own, so the game saves them in the world's slot itself. Nothing is
    /// put back when a scope ends unless its pack asked with <c>restore = true</c>.
    /// </summary>
    internal sealed class WorldChanges
    {
        /// <summary>What a scope puts back when it ends: the values from just before its first change that asked for it.</summary>
        private sealed class Saved
        {
            public double? Hour;
            public int? Weather;
        }

        private readonly Scheduler scheduler;
        private readonly Dictionary<Scope, Saved> saved = new Dictionary<Scope, Saved>();
        // When a change last started a new day, over all packs. Not cleared with a world: it counts real time.
        private double dayAt = double.NegativeInfinity;

        public WorldChanges(Scheduler scheduler) { this.scheduler = scheduler; }

        private IHost Host => scheduler.Host;

        public void Clear() => saved.Clear();

        private static DynValue No(string why) => DynValue.NewTuple(DynValue.False, DynValue.NewString(why));

        public DynValue Hour(CallCtx c)
        {
            var hour = Host.Hour();
            return hour.HasValue ? DynValue.NewNumber(hour.Value) : DynValue.Nil;
        }

        public DynValue Weather(CallCtx c)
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
            double hour = c.ArgNumber(0);
            bool restore = Restore(c, 1);
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.WorldWeather, c.Name);
            if (denied != null) return No(denied);
            if (!Host.IsAuthority) return No("not the host");
            if (c.Scope.Ended) return No("stopped");
            if (!(hour >= 0 && hour < 24)) return No("bad hour");
            var before = Host.Hour();
            if (!before.HasValue) return No("unavailable");
            double now = Host.RealTime;
            if (now - pack.HourAt < Limits.WorldGapSeconds) return No("too soon");
            bool day = StartsDay(before.Value, hour);
            if (day && now - dayAt < Limits.DayGapSeconds) return No("too soon");
            if (restore)
            {
                var kept = For(c.Scope);
                if (!kept.Hour.HasValue) kept.Hour = before;
            }
            long began = pack.Clock.Ticks();
            try
            {
                if (!Host.SetHour(hour)) return No("unavailable");
                pack.HourAt = now;
                if (day) dayAt = now;
                var after = Host.Hour();
                return after.HasValue && Apart(after.Value, hour) <= Limits.HourTolerance ? DynValue.True : No("refused");
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        public DynValue SetWeather(CallCtx c)
        {
            var id = c.ArgString(0);
            bool restore = Restore(c, 1);
            var pack = c.Pack;
            var denied = CorePermissions.Check(pack, CorePermissions.WorldWeather, c.Name);
            if (denied != null) return No(denied);
            if (!Host.IsAuthority) return No("not the host");
            if (c.Scope.Ended) return No("stopped");
            var all = Host.Weathers();
            if (all.Count == 0) return No("unavailable");
            int index = -1;
            for (int i = 0; i < all.Count && index < 0; i++)
                if (all[i] == id) index = i;
            if (index < 0) return No("unknown weather");
            double now = Host.RealTime;
            if (now - pack.WeatherAt < Limits.WorldGapSeconds) return No("too soon");
            if (restore)
            {
                var kept = For(c.Scope);
                int current = Host.Weather();
                if (!kept.Weather.HasValue && current >= 0) kept.Weather = current;
            }
            long began = pack.Clock.Ticks();
            try
            {
                if (!Host.SetWeather(index)) return No("unavailable");
                pack.WeatherAt = now;
                return Host.Weather() == index ? DynValue.True : No("refused");
            }
            finally { PlayerActions.Excuse(pack, began); }
        }

        private static bool Restore(CallCtx c, int at)
        {
            bool restore = false;
            if (c.Args[at].IsNil()) return false;
            foreach (var pair in c.ArgTable(at).Pairs)
            {
                var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                if (key != "restore")
                    throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
                if (pair.Value.Type != DataType.Boolean) throw new ScriptRuntimeException(c.Name + ": restore must be true or false");
                restore = pair.Value.Boolean;
            }
            return restore;
        }

        private Saved For(Scope scope)
        {
            if (saved.TryGetValue(scope, out var kept)) return kept;
            saved[scope] = kept = new Saved();
            scope.OnEnd(() => PutBack(scope));      // one per scope; an error in it is logged by the scope
            return kept;
        }

        // The scope ended. No rate and no readback; the limit on new days still holds.
        private void PutBack(Scope scope)
        {
            if (!saved.TryGetValue(scope, out var kept)) return;
            saved.Remove(scope);
            if (!Host.IsAuthority) return;          // the clock and the weather are the host's to change
            if (kept.Hour.HasValue) PutBackHour(scope.Pack, kept.Hour.Value);
            if (kept.Weather.HasValue) Host.SetWeather(kept.Weather.Value);
        }

        private void PutBackHour(PackRuntime pack, double hour)
        {
            var current = Host.Hour();
            if (!current.HasValue) return;
            double now = Host.RealTime;
            bool day = StartsDay(current.Value, hour);
            if (day && now - dayAt < Limits.DayGapSeconds)
            {
                Host.Log(LogLevel.Warning, "[" + pack.Info.Id + "] the hour isn't put back: that would start a new day less than " +
                    Limits.DayGapSeconds / 60 + " minutes after the last one");
                return;
            }
            if (Host.SetHour(hour) && day) dayAt = now;
        }

        /// <summary>
        /// Whether going from one hour to another starts the next day, as the game's <c>SetTimeOfDay</c> does it: its day runs
        /// from 6 to 6, and a change made before midnight that ends at or past midnight, or earlier than it began, does.
        /// </summary>
        internal static bool StartsDay(double from, double to)
        {
            double was = (from + 18) % 24, goes = (to + 18) % 24;      // hours since 6:00
            return was < 18 && (goes >= 18 || goes < was);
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
