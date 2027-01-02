using System.Globalization;
using System.Text;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>Banners and status lines, to everyone or to one player.</summary>
    internal static class BannerCalls
    {
        internal static DynValue BannerToAll(CallCtx c)
        {
            if (c.Args[0].UserData?.Object is PlayerRef)
                throw new ScriptRuntimeException(c.Name + "(text) is for everyone, use player:banner(text) for one");
            return Send(c, null, 0);
        }

        internal static DynValue StatusToAll(CallCtx c)
        {
            if (c.Args[0].UserData?.Object is PlayerRef)
                throw new ScriptRuntimeException(c.Name + "(text) is for everyone, use player:status(text) for one");
            c.NoMore(2);
            return Status(c, null);
        }

        // Banners get the text with its colour tags, the toolkit's line draws none: the limit counts what is read.
        internal static DynValue Status(CallCtx c, uint? target)
        {
            string text = null;
            if (!c.Args[0].IsNil())
            {
                text = c.ArgString(0).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
                var plain = Texts.PlainText(text);
                if (string.IsNullOrWhiteSpace(plain))
                    throw new ScriptRuntimeException(c.Name + ": the text is empty; " +
                        (target.HasValue ? "player:status(nil)" : "players.status(nil)") + " takes the line away");
                if (plain.Length > Limits.BannerChars)
                    throw new ScriptRuntimeException(c.Name + ": " + plain.Length.ToString("N0", CultureInfo.InvariantCulture) +
                        " characters, at most " + Limits.BannerChars + ". Shorten it");
                int bytes = Encoding.UTF8.GetByteCount(text);
                if (bytes > Limits.BannerBytes)
                    throw new ScriptRuntimeException(c.Name + ": the text is too long to send: " +
                        bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes with its colour tags, at most " +
                        Limits.BannerBytes.ToString("N0", CultureInfo.InvariantCulture) + ". Shorten it or use fewer colours");
            }
            var with = default(StatusLines.Options);
            if (!c.Args[1].IsNil())
            {
                if (text == null) throw new ScriptRuntimeException(c.Name + ": a text is missing, options need one");
                with = StatusOptions(c);
            }
            var why = c.Pack.Scheduler.Statuses.Set(c.Scope, target, text, with);
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
        }

        // The status line's options: ends_at or started_at, details and banner.
        private static StatusLines.Options StatusOptions(CallCtx c)
        {
            var with = default(StatusLines.Options);
            foreach (var pair in c.ArgTable(1).Pairs)
            {
                var key = pair.Key.Type == DataType.String ? pair.Key.String : null;
                if (key == "ends_at") with.EndsAt = Moment(c, key, pair.Value);
                else if (key == "started_at") with.StartedAt = Moment(c, key, pair.Value);
                else if (key == "details") with.Details = Details(c, pair.Value);
                else if (key == "banner")
                {
                    if (pair.Value.Type != DataType.Boolean) throw new ScriptRuntimeException(c.Name + ": banner must be true or false");
                    with.Quiet = !pair.Value.Boolean;
                }
                else throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
            }
            if (with.EndsAt.HasValue && with.StartedAt.HasValue)
                throw new ScriptRuntimeException(c.Name + ": ends_at and started_at can't both be set");
            return with;
        }

        private static double Moment(CallCtx c, string key, DynValue value)
        {
            if (value.Type != DataType.Number || double.IsNaN(value.Number) || double.IsInfinity(value.Number))
                throw new ScriptRuntimeException(c.Name + ": " + key + " must be a moment of time.now(), a finite number");
            if (System.Math.Abs(value.Number - c.Pack.Host.RealTime) > Limits.StatusClockHours * 3600)
                throw new ScriptRuntimeException(c.Name + ": " + key + " is more than " + Limits.StatusClockHours +
                    " hours away; it is a moment, such as time.now() + 60");
            return value.Number;
        }

        private static string Details(CallCtx c, DynValue value)
        {
            if (value.Type != DataType.String) throw new ScriptRuntimeException(c.Name + ": details must be a string");
            var plain = Texts.PlainText(value.String.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' '));
            if (string.IsNullOrWhiteSpace(plain))
                throw new ScriptRuntimeException(c.Name + ": details is empty; leave it out for none");
            if (plain.Length > Limits.StatusDetailsChars)
                throw new ScriptRuntimeException(c.Name + ": details has " + plain.Length.ToString("N0", CultureInfo.InvariantCulture) +
                    " characters, at most " + Limits.StatusDetailsChars + ". Shorten it");
            return plain;
        }

        /// <summary>The text and then the options, from argument <paramref name="first"/> on.</summary>
        internal static DynValue Send(CallCtx c, uint? target, int first)
        {
            var words = c.ArgString(first);
            // A banner may hold coloured text, whose tags must stay whole.
            var text = Texts.CutRich(words, Limits.BannerChars, Limits.BannerBytes);
            // CutRich gives null only for a text over the limit, whose own size is told then.
            int bytes = Encoding.UTF8.GetByteCount(text ?? words);
            if (bytes > Limits.BannerBytes)
                throw new ScriptRuntimeException(c.Name + ": that banner is too long to send: " +
                    bytes.ToString("N0", CultureInfo.InvariantCulture) + " bytes with its colour tags, at most " +
                    Limits.BannerBytes.ToString("N0", CultureInfo.InvariantCulture) + ". Shorten it or use fewer colours");
            return Show(c, target, text, ReplaceKey(c, first + 1));
        }

        private static DynValue Show(CallCtx c, uint? target, string text, string replace)
        {
            var why = target.HasValue && c.Pack.Host.PlayerById(target.Value) == null ? Reasons.PlayerLeft
                : c.Pack.Scheduler.Banners.Banner(c.Scope, target, text, replace);
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
        }

        // The banner's options: { replace = "key" } and nothing else.
        private static string ReplaceKey(CallCtx c, int at)
        {
            if (c.Args[at].IsNil()) return null;
            var t = c.ArgTable(at);
            foreach (var pair in t.Pairs)
                if (pair.Key.Type != DataType.String || pair.Key.String != "replace")
                    throw new ScriptRuntimeException(c.Name + ": unknown option " + Texts.Cut(pair.Key.ToPrintString(), Limits.TraceNameChars));
            var key = t.Get("replace");
            if (key.Type != DataType.String || key.String.Length < 1 || key.String.Length > Limits.MaxReplaceKey)
                throw new ScriptRuntimeException(c.Name + ": replace must be a string of 1 to " + Limits.MaxReplaceKey + " characters");
            return key.String;
        }
    }
}
