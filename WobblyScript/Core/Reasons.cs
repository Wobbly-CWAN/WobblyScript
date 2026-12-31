namespace WobblyScript.Core
{
    /// <summary>
    /// Why a call did nothing, as a pack of 1.2 is told. Each is a short phrase that is true on its own, so that a script can
    /// show it to a player.
    /// </summary>
    internal static class Reasons
    {
        public const string BannerFull = "too many banners are waiting";
        public const string BannerRepeat = "that banner was just shown";
        public const string NotHost = "not the host";
        public const string NoVehicles = "vehicles can't be anchored";
        public const string OutOfRange = "position out of range";
        public const string PlayerLeft = "player left";
        public const string TooSoon = "too soon";
    }
}
