namespace WobblyScript.Core
{
    /// <summary>The refusals whose words differ between a pack's API before 1.2 and from 1.2 on.</summary>
    internal enum Refusal { BadPosition, TooFast, VehiclesAnchored }

    internal static class Words
    {
        public static string For(PackRuntime pack, Refusal what)
        {
            if (pack.Old) return OldWords.For(what);
            switch (what)
            {
                case Refusal.BadPosition: return "position out of range";
                case Refusal.TooFast: return "too soon";
                default: return "vehicles can't be anchored";
            }
        }
    }
}
