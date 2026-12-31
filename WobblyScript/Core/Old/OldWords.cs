namespace WobblyScript.Core
{
    /// <summary>The words of 1.0 and 1.1.</summary>
    internal static class OldWords
    {
        public static string For(Refusal what)
        {
            switch (what)
            {
                case Refusal.BadPosition: return "bad position";
                case Refusal.TooFast: return "too fast";
                case Refusal.BannerRepeat: return "duplicate";
                case Refusal.BannerFull: return "queue full";
                default: return "vehicles can't be fixed";
            }
        }
    }
}
