using System;
using System.Collections.Generic;
using System.Text;

namespace WobblyScript.Core
{
    /// <summary>
    /// The line of text a script keeps on a player's screen. A player's own text wins over the one for everyone, and of each
    /// kind the one changed last shows. Each player gets it one way: on the toolkit's display, which counts a clock by
    /// itself, or, where their PC can't show that, as a banner when the text changes, and for a countdown one more at a
    /// minute and one at 10 seconds.
    /// </summary>
    internal sealed class StatusLines
    {
        /// <summary>The options of a status call. The moments are on the clock of <c>time.now()</c>.</summary>
        internal struct Options
        {
            public string Details;
            public double? EndsAt, StartedAt;
            /// <summary>A new text brings no banner; the warnings of a countdown still come.</summary>
            public bool Quiet;
        }

        private sealed class Entry { public Scope Scope; public uint? Id; public string Text; public Options With; }

        /// <summary>Where a player's line goes: the toolkit's display, or banners.</summary>
        private enum Route { None, Card, Banner }

        private sealed class Line
        {
            public double SeenAt;
            /// <summary>The text that should show, as the last look found it.</summary>
            public string Text;
            /// <summary>What the toolkit's display was last given, while it has a card of ours.</summary>
            public (string Text, string Details, double? EndsAt, double? StartedAt)? Shown;
            public Options With;
            public Route Route;
            /// <summary>When a clock that is still to start counting up is put on the card.</summary>
            public double ClockFrom = double.PositiveInfinity;
            /// <summary>The end the two warnings belong to, and which of them are over.</summary>
            public double? WarnFor;
            public bool MinuteDone, TenDone;
            /// <summary>The toolkit's display, or else a banner, still has to take up <see cref="Text"/>.</summary>
            public bool Due, BannerDue;
            public string LastBanner;
            /// <summary>Not before these: the next call for the toolkit's display, and for the banner.</summary>
            public double NextLine = double.NegativeInfinity, NextBanner = double.NegativeInfinity;
            public int Failures;
            /// <summary>The display took none of the tries: banners until the next change.</summary>
            public bool CardFailed;
        }

        // Newest last.
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<uint, Line> players = new Dictionary<uint, Line>();
        private readonly IHost host;
        private readonly BannerLimiter banners;
        private readonly LogOnce once;

        public StatusLines(IHost host, BannerLimiter banners, LogOnce once)
        {
            this.host = host;
            this.banners = banners;
            this.once = once;
        }

        /// <summary>How many texts scripts have set, for the gates.</summary>
        public int Count => entries.Count;

        public void See(uint id)
        {
            if (!players.ContainsKey(id)) players[id] = new Line { SeenAt = host.RealTime };
        }

        public void Left(uint id)
        {
            players.Remove(id);
            entries.RemoveAll(e => e.Id == id);
        }

        /// <summary>A scope's text for one player, or for everyone without an id; null takes it back.</summary>
        /// <returns>null, or why not.</returns>
        public string Set(Scope scope, uint? id, string text, Options with = default)
        {
            if (!host.IsAuthority) return Reasons.NotHost;
            if (id.HasValue)
            {
                if (host.PlayerById(id.Value) == null) return Reasons.PlayerLeft;
                See(id.Value);
            }
            // Saying the same again isn't news: two packs that call in a loop would take turns otherwise.
            if (text != null && entries.Exists(e => e.Scope == scope && e.Id == id && e.Text == text && Same(e.With, with)))
                return null;
            entries.RemoveAll(e => e.Scope == scope && e.Id == id);
            if (text == null) return null;
            entries.Add(new Entry { Scope = scope, Id = id, Text = text, With = with });
            if (!scope.StatusUndo)
            {
                scope.StatusUndo = true;
                scope.OnEnd(() => Drop(scope));
            }
            return null;
        }

        // The scope ended: the lines change at once, as there may be no later tick.
        private void Drop(Scope scope)
        {
            if (entries.RemoveAll(e => e.Scope == scope) == 0) return;
            foreach (var pair in players)
                if (Look(pair.Key, pair.Value) && host.IsAuthority) Send(pair.Key, pair.Value);
        }

        public void Tick()
        {
            if (!host.IsAuthority) return;
            double now = host.RealTime;
            // Every player's route first, then the banners: who of a PC gets one depends on the others' routes.
            foreach (var pair in players)
            {
                var line = pair.Value;
                Look(pair.Key, line);
                if (now >= line.ClockFrom)
                {
                    line.ClockFrom = double.PositiveInfinity;
                    line.Due = true;
                }
                if (!line.Due && line.Text != null && OtherWay(pair.Key, line)) line.Due = true;
                if (line.Due && now >= line.NextLine) Send(pair.Key, line);
            }
            foreach (var pair in players)
            {
                var line = pair.Value;
                if (line.BannerDue && now >= line.NextBanner && now - line.SeenAt >= Limits.StatusFirstBannerSeconds
                    && banners.IsFree(pair.Key))
                    Banner(pair.Key, line);
                if (line.Route == Route.Banner && line.With.EndsAt.HasValue && !line.BannerDue && now >= line.NextBanner
                    && banners.IsFree(pair.Key))
                    Warn(pair.Key, line);
            }
        }

        // Whether the player's PC has stopped showing the display, or has begun to: a PC can stop answering, and answer again.
        private bool OtherWay(uint id, Line line)
        {
            if (line.Route == Route.Card) return host.HudReach(id) == "No";
            return line.Route == Route.Banner && !line.CardFailed && host.HudReach(id) == "Yes";
        }

        private Entry Wanted(uint id) => entries.FindLast(e => e.Id == id) ?? entries.FindLast(e => e.Id == null);

        private static bool Same(double? a, double? b, double within) =>
            a.HasValue == b.HasValue && (!a.HasValue || Math.Abs(a.Value - b.Value) <= within);

        private static bool Same(Options a, Options b) =>
            a.Details == b.Details && a.Quiet == b.Quiet && Same(a.EndsAt, b.EndsAt, Limits.StatusSameMomentSeconds)
            && Same(a.StartedAt, b.StartedAt, Limits.StatusSameMomentSeconds);

        // Whether what should show has changed. Only a new text is news for a banner.
        private bool Look(uint id, Line line)
        {
            var wanted = Wanted(id);
            var text = wanted?.Text;
            var with = wanted?.With ?? default;
            bool news = text != line.Text;
            if (!news && Same(with, line.With)) return false;
            line.Text = text;
            line.With = with;
            line.Due = true;
            line.Failures = 0;
            line.CardFailed = false;
            line.ClockFrom = double.PositiveInfinity;
            if (news)
            {
                line.BannerDue = false;
                line.NextBanner = double.NegativeInfinity;
            }
            if (with.EndsAt.HasValue && !Same(with.EndsAt, line.WarnFor, Limits.StatusNewEndSeconds))
            {
                line.WarnFor = with.EndsAt;
                long left = StatusClock.Seconds(with.EndsAt.Value - host.RealTime, true);
                line.MinuteDone = left < Limits.MinuteBannerFrom;
                line.TenDone = left < Limits.TenBannerFrom;
            }
            return true;
        }

        // The toolkit's display is tried first each time. A clock goes out once, as the seconds of this moment: the display
        // counts them itself, so nothing is sent because time has passed.
        private void Send(uint id, Line line)
        {
            line.Due = false;
            if (line.Text == null)
            {
                line.LastBanner = null;      // taken away: the same text is news again
                if (line.Shown == null || TakeAway(id, line)) line.Route = Route.None;
                return;
            }
            var reach = host.HudReach(id);
            if (reach == "NotYet") Later(line);
            else if (reach == "Yes") Show(id, line);
            else ToBanners(id, line);
        }

        private void Show(uint id, Line line)
        {
            double now = host.RealTime;
            var with = line.With;
            // The display can't wait at 0:00 for a start that is still to come: the clock is put on the card when it starts.
            bool toCome = with.StartedAt > now;
            line.ClockFrom = toCome ? with.StartedAt.Value : double.PositiveInfinity;
            var startedAt = toCome ? null : with.StartedAt;
            var card = (Text: Texts.PlainText(line.Text), with.Details, with.EndsAt, StartedAt: startedAt);
            if (line.Route == Route.Card && line.Shown.HasValue && line.Shown.Value.Equals(card)) return;
            line.NextLine = now + Limits.StatusGapSeconds;
            var result = host.Hud(id, card.Text, card.Details, Seconds(card.EndsAt - now), Seconds(now - card.StartedAt));
            if (result == "RanHere" || result == "Queued")
            {
                line.Shown = card;
                line.Route = Route.Card;
                line.Failures = 0;
                // The card has it: a banner would be the same a second time, and later the text is news again.
                line.BannerDue = false;
                line.LastBanner = null;
            }
            else if (result == "NotReadyYet") Later(line);
            else
            {
                line.NextLine = now + Limits.StatusRetrySeconds;
                line.Due = Again(line, result);
                if (line.Due) return;
                line.CardFailed = true;
                line.Failures = 0;
                ToBanners(id, line);
            }
        }

        // The seconds as the display takes them: never below 0 or above the clock's limit.
        private static double? Seconds(double? seconds) =>
            seconds.HasValue ? Math.Max(0, Math.Min(seconds.Value, Limits.StatusClockHours * 3600)) : (double?)null;

        private void Later(Line line)
        {
            line.Due = true;
            line.NextLine = host.RealTime + Limits.StatusRetrySeconds;
        }

        // This player reads banners from here on.
        private void ToBanners(uint id, Line line)
        {
            // A card left behind would come back beside the banners when the PC answers again.
            if (line.Shown != null && !TakeAway(id, line)) return;
            line.Route = Route.Banner;
            line.ClockFrom = double.PositiveInfinity;
            line.BannerDue = line.Text != null && !line.With.Quiet && line.Text != line.LastBanner;
            // Nobody saw this one as a banner, so the one before is news again.
            if (line.With.Quiet) line.LastBanner = null;
        }

        // False while another try is to come.
        private bool TakeAway(uint id, Line line)
        {
            line.NextLine = host.RealTime + Limits.StatusGapSeconds;
            var result = host.Hud(id, null, null, null, null);
            if (result == "NotReadyYet")
            {
                Later(line);
                return false;
            }
            if (result != "RanHere" && result != "Queued" && result != "NoToolkit" && result != "NoChannel" && result != "PeerTooOld")
            {
                line.NextLine = host.RealTime + Limits.StatusRetrySeconds;
                if (Again(line, result))
                {
                    line.Due = true;
                    return false;
                }
            }
            line.Shown = null;
            return true;
        }

        private void Banner(uint id, Line line)
        {
            var wanted = Wanted(id);
            if (OnSameScreen(id, wanted, newText: true))
            {
                line.BannerDue = false;
                line.LastBanner = line.Text;
                return;
            }
            double now = host.RealTime;
            var why = banners.Banner(wanted.Scope, id, BannerText(wanted, now, wanted.Text), "status");
            if (why == null)
            {
                line.LastBanner = line.Text;
                line.BannerDue = false;
                // A banner that has just said the time stands for the warning of that range.
                if (wanted.With.EndsAt.HasValue)
                {
                    long left = StatusClock.Seconds(wanted.With.EndsAt.Value - now, true);
                    if (left < Limits.MinuteBannerFrom) line.MinuteDone = true;
                    if (left < Limits.TenBannerFrom) line.TenDone = true;
                }
            }
            else
            {
                line.NextBanner = now + Limits.StatusRetrySeconds;
                line.BannerDue = Again(line, why);
            }
        }

        // The banners at a minute and at 10 seconds, for who has no clock to read.
        private void Warn(uint id, Line line)
        {
            double now = host.RealTime;
            long left = StatusClock.Seconds(line.With.EndsAt.Value - now, true);
            bool ten = !line.TenDone && left <= Limits.TenBanner && left >= Limits.TenBannerLast;
            if (!ten && (line.MinuteDone || left > Limits.MinuteBanner || left < Limits.MinuteBannerLast)) return;
            var wanted = Wanted(id);
            if (!OnSameScreen(id, wanted, newText: false))
            {
                var why = banners.Banner(wanted.Scope, id, BannerText(wanted, now, null), "status");
                if (why != null)
                {
                    line.NextBanner = now + Limits.StatusRetrySeconds;
                    if (Again(line, why)) return;
                }
            }
            line.MinuteDone = true;
            if (ten) line.TenDone = true;
        }

        // The text with the time left below it. What doesn't fit a banner becomes alone, or the time by itself without one.
        private static string BannerText(Entry wanted, double now, string alone)
        {
            if (!wanted.With.EndsAt.HasValue) return wanted.Text;
            double left = wanted.With.EndsAt.Value - now;
            if (StatusClock.Seconds(left, true) == 0) return wanted.Text;
            var words = StatusClock.InWords(left);
            var both = wanted.Text + "\n" + words;
            return Texts.PlainText(both).Length <= Limits.BannerChars && Encoding.UTF8.GetByteCount(both) <= Limits.BannerBytes
                ? both : alone ?? words;
        }

        // A banner is the whole PC's: split-screen players get the same text once, through the first of them.
        private bool OnSameScreen(uint id, Entry wanted, bool newText)
        {
            var pc = host.PlayerById(id)?.Pc;
            if (pc == null) return false;
            foreach (var p in host.Players())
            {
                if (p.Pc != pc || p.Id >= id) continue;
                // Somebody who reads the display got no banner.
                if (!players.TryGetValue(p.Id, out var theirs) || theirs.Route != Route.Banner) continue;
                var other = Wanted(p.Id);
                // A quiet text was never shown to them as a banner.
                if (newText && other != null && other.With.Quiet) continue;
                if (other == wanted || other != null && wanted != null && other.Text == wanted.Text
                    && Same(other.With.EndsAt, wanted.With.EndsAt, Limits.StatusNewEndSeconds)) return true;
            }
            return false;
        }

        // Counts a failure; false after the last try, which the log hears of.
        private bool Again(Line line, string why)
        {
            if (++line.Failures < Limits.StatusTries) return true;
            once.Log(LogLevel.Warning, "status", why, "a status text wasn't sent: " + why);
            return false;
        }

        public void Clear()
        {
            entries.Clear();
            players.Clear();
        }
    }
}
