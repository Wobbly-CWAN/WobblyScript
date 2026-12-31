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
                case Refusal.VehiclesAnchored: return "vehicles can't be fixed";
                case Refusal.NotForVehicles: return "not for vehicles";
                case Refusal.TooMany: return "too many";
                case Refusal.Busy: return "busy";
                case Refusal.Gone: return "gone";
                case Refusal.Stopped: return "stopped";
                case Refusal.Unavailable: return "unavailable";
                case Refusal.Refused: return "refused";
                default: return "failed";
            }
        }
    }
}
