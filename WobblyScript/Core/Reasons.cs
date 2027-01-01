namespace WobblyScript.Core
{
    /// <summary>
    /// Why a call did nothing, as a script is told. Each is a short phrase that is true on its own, so that a script can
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
        public const string ModeRunning = "that game mode is running already";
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

        /// <summary>A word of the game's side as a script is told it; one that isn't listed is passed on.</summary>
        public static string FromGame(string why)
        {
            switch (why)
            {
                case "busy": return Busy;
                case "gone": return Gone;
                case "failed": return GameRefused;
                case "unavailable": return NotNow;
                default: return why;
            }
        }

        /// <summary>Why the toolkit didn't send something: its word, as a script is told it.</summary>
        public static string FromSend(string result)
        {
            switch (result)
            {
                case "NoPeer": return PlayerLeft;
                case "NotAuthority": return NotHost;
                case "Failed": return GameRefused;
                default: return NotNow;
            }
        }
    }
}
