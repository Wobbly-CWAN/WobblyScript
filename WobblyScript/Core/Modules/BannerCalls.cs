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
            c.NoMore(1);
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
            var why = c.Pack.Scheduler.Statuses.Set(c.Scope, target, text);
            return why == null ? DynValue.True : DynValue.NewTuple(DynValue.False, DynValue.NewString(why));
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
