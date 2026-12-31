namespace WobblyScript.Core
{
    /// <summary>The refusals whose words differ between a pack's API before 1.2 and from 1.2 on.</summary>
    internal enum Refusal
    {
        BadPosition, TooFast, VehiclesAnchored, NotForVehicles, BannerRepeat, BannerFull, TooMany, Busy, Gone, Stopped, Unavailable,
        Refused, Failed,
    }

    internal static class Words
    {
        public static string For(PackRuntime pack, Refusal what)
        {
            if (pack.Old) return OldWords.For(what);
            switch (what)
            {
                case Refusal.BadPosition: return Reasons.OutOfRange;
                case Refusal.TooFast: return Reasons.TooSoon;
                case Refusal.BannerRepeat: return Reasons.BannerRepeat;
                case Refusal.BannerFull: return Reasons.BannerFull;
                case Refusal.TooMany: return Reasons.TooMany;
                case Refusal.Busy: return Reasons.Busy;
                case Refusal.Gone: return Reasons.Gone;
                case Refusal.Stopped: return Reasons.Stopped;
                case Refusal.Unavailable: return Reasons.NotNow;
                case Refusal.Refused:
                case Refusal.Failed: return Reasons.GameRefused;
                default: return Reasons.NoVehicles;
            }
        }

        /// <summary>A word of the game's side, which answers in the old words; one that 1.2 kept is passed on.</summary>
        public static string FromGame(PackRuntime pack, string why)
        {
            switch (why)
            {
                case "busy": return For(pack, Refusal.Busy);
                case "gone": return For(pack, Refusal.Gone);
                case "failed": return For(pack, Refusal.Failed);
                case "unavailable": return For(pack, Refusal.Unavailable);
                default: return why;
            }
        }
    }
}
