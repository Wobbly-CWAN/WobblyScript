namespace WobblyScript.Core
{
    /// <summary>The refusals whose words differ between a pack's API before 1.2 and from 1.2 on.</summary>
    internal enum Refusal { BadPosition, TooFast, VehiclesAnchored, BannerRepeat, BannerFull }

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
                default: return Reasons.NoVehicles;
            }
        }
    }
}
