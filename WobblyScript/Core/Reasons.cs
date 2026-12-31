namespace WobblyScript.Core
{
    /// <summary>
    /// Why a call did nothing, as a pack of 1.2 is told. Each is a short phrase that is true on its own, so that a script can
    /// show it to a player.
    /// </summary>
    internal static class Reasons
    {
        public const string Gone = "it's gone";
        public const string NoMode = "no game mode of this pack is running";
        public const string NoPosition = "no position";
        public const string NotAllowed = "not allowed";
        public const string NotNow = "not available right now";
        public const string OtherVersion = "not in this game version";
        public const string NotHost = "not the host";
        public const string PlayerLeft = "player left";
        public const string OutOfRange = "position out of range";
        public const string Busy = "still busy, try again in a moment";
        public const string BannerRepeat = "that banner was just shown";
        public const string GameRefused = "the game didn't do it";
        public const string Stopped = "the mode or script has ended";
        public const string TooMany = "too many at once";
        public const string BannerFull = "too many banners are waiting";
        public const string TooSoon = "too soon";
        public const string NoVehicles = "vehicles can't be anchored";
        public const string NewerMove = "a newer move took its place";

        public const string TooFast = "too fast";
        public const string TooMuchData = "too much data";
        public const string CheatsOff = "cheats off";
        public const string NeedsMods = "needs mods";
        public const string SaidNo = "said no";
        public const string NoAnswer = "no answer";
        public const string NotEnoughMoney = "not enough money";
        public const string StillAsked = "still being asked";
    }
}
