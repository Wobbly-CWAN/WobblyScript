using System.Text;
using System.Text.RegularExpressions;
namespace WobblyScript.Core
{
    internal static class Texts
    {
        /// <summary>At most <paramref name="max"/> characters, the last one "…" when it was cut.</summary>
        public static string Cut(string s, int max) =>
            s == null || s.Length <= max ? s : s.Substring(0, max - 1) + "\u2026";

        private static readonly Regex NotInNames = new Regex("[<>\\p{Cc}]");

        /// <summary>A player's name as a script reads it, without what a banner would draw as markup.</summary>
        public static string CleanName(string name)
        {
            var plain = Clean(name ?? "");
            return plain.Length == 0 ? "Player" : plain;
        }

        /// <summary>Without what <see cref="CleanName"/> drops.</summary>
        public static string Clean(string text) => NotInNames.Replace(text, "").Trim();

        /// <summary>The noun with "a" or "an" before it.</summary>
        public static string A(string noun) => (noun.Length > 0 && "aeiou".IndexOf(noun[0]) >= 0 ? "an " : "a ") + noun;

        private const string Tag = "(?:<color=[^<>]{1,16}>|</color>)";
        private static readonly Regex ColorTag = new Regex("\\G" + Tag);
        private static readonly Regex ColorTags = new Regex(Tag);

        public static string PlainText(string s) => ColorTags.Replace(s, "");

        /// <summary>
        /// <see cref="Cut"/> for text with colour tags: the tags don't count, none is split, and one left open by the cut
        /// is closed. Null when the text still has more than <paramref name="most"/> characters with its tags. It reads no
        /// further than that, however long the text is.
        /// </summary>
        public static string CutRich(string s, int max, int most)
        {
            if (s == null || s.Length <= max) return s;
            int open = 0, shown = 0, keep = 0, keepOpen = 0;
            for (int i = 0; i < s.Length; )
            {
                if (i > most) return null;
                var tag = s[i] == '<' ? ColorTag.Match(s, i) : Match.Empty;
                if (tag.Success)
                {
                    if (tag.Length > 8) open++;     // longer than </color>
                    else if (open > 0) open--;
                    i += tag.Length;
                    continue;
                }
                if (shown == max)
                {
                    if (char.IsHighSurrogate(s[keep - 1])) keep--;
                    var cut = new StringBuilder(s, 0, keep, most).Append('\u2026');
                    while (keepOpen-- > 0) cut.Append("</color>");
                    return cut.Length <= most ? cut.ToString() : null;
                }
                i++;
                if (++shown != max - 1) continue;
                keep = i;
                keepOpen = open;
            }
            return s.Length <= most ? s : null;
        }
    }

    /// <summary>Every fixed limit of the runtime, in one place.</summary>
    internal static class Limits
    {
        public const int MaxFileBytes = 262_144;
        public const int MaxPackBytes = 1_048_576;
        public const int MaxFiles = 64;
        public const int MaxManifestBytes = 16_384;
        public const int MaxNesting = 200;
        public const int CompileStackBytes = 67_108_864;
        public const int CompileTimeoutMs = 10_000;
        /// <summary>Collections are off while a group of packs compiles (CompileHold), so what they leave behind piles up: growth
        /// of more than this gets another collection before the next pack.</summary>
        public const long CompileRecollectBytes = 209_715_200;
        public const int SliceInstructions = 50_000;
        public const long CallInstructions = 2_000_000;
        public const int ResumeMs = 100;
        /// <summary>For a pack's main chunk and a mode's on_start: the first ones of a session are mostly .NET compiling MoonSharp
        /// and this mod, which took Tag's on_start past 40 ms on a fast PC.</summary>
        public const int StartResumeMs = 250;
        public const int StackBytes = 262_144;
        /// <summary>What a script error may use on top of StackBytes while it crosses nested calls.</summary>
        public const int UnwindBytes = 131_072;
        /// <summary>Kept free under the cap: UnwindBytes, one level's rethrows, the pattern matcher and .NET itself.</summary>
        public const int StackReserveBytes = 262_144;
        public const int MinStackBytes = 65_536;
        public const long ResumeAllocBytes = 67_108_864;
        public const int MeterProbeBytes = 8_388_608;
        public const double PackFrameMs = 2.0;
        public const double AllFrameMs = 4.0;
        public const long PackFrameAllocBytes = 134_217_728;
        public const int MaxString = 4_194_304;
        public const int MaxSort = 50_000;
        public const int MaxUnpack = 8_000;
        public const int MaxShift = 100_000;
        public const int MaxConcatItems = 1_000_000;
        public const int MaxPatternSubject = 65_536;
        public const int MaxPattern = 512;
        /// <summary>KopiLua's matcher can't be stopped mid-call: #subject x (#pattern + 400) bounds its steps (about 15 ns each).</summary>
        public const long MaxPatternWork = 8_000_000;
        public const int PatternWorkPerChar = 400;
        /// <summary>A plain find compares the pattern at every place of the subject at worst, about 2 ns a character on Mono.
        /// This is the 65,536 x 512 that a find without the plain flag could already ask for.</summary>
        public const long MaxPlainWork = 33_554_432;
        /// <summary>%b scans to the end of the subject from every start: quadratic.</summary>
        public const int MaxBalanceSubject = 4_096;
        public const int MaxCoroutines = 16;
        /// <summary>The functions of a pack paused in <c>task.wait</c>: per pack, over all packs, and of joined players'
        /// commands per pack. The Fallback ones hold where the small stacks don't work.</summary>
        public const int MaxPaused = 256, MaxPausedAll = 512, RemotePaused = 128;
        public const int FallbackPaused = MaxCoroutines, FallbackPausedAll = 64, FallbackRemotePaused = 8;
        /// <summary>The coroutines a pack makes itself with <c>coroutine.create</c> and <c>wrap</c>.</summary>
        public const int MaxOwnCoroutines = 64;
        /// <summary>The share of those that joined players' commands can fill.</summary>
        public const int RemoteCoroutines = 32;
        /// <summary>A pack at its limit forces a collection at most this often, for all packs together.</summary>
        public const double CoroutineCollectSeconds = 10;
        /// <summary>And no sooner than this for a pack whose coroutines the last one didn't free.</summary>
        public const double CoroutineHeldSeconds = 30;
        /// <summary>The stacks of a script's coroutine, the depth from which a tail call reuses its frame (half the
        /// smaller one), and how many ended coroutines a pack keeps for reuse.</summary>
        public const int ValueSlots = 16_384, CallSlots = 4_096, TailCallDepth = 2_048, PoolSize = 8;
        /// <summary>Not a design limit (what timers run is held by the frame budget): a backstop against an endless loop making them.</summary>
        public const int MaxTimers = 10_000;
        /// <summary>The same for a pack, where every player may have their own.</summary>
        public const int MaxConnections = 1_024;
        /// <summary>
        /// Events that set each other off without a wait. Without an end, such a loop takes its share of every frame for as long
        /// as the pack runs.
        /// </summary>
        public const int MaxEventChain = 1_000;
        /// <summary>
        /// Linked changes set off by one another: the mod's setters nest on the C# stack, and an overflow there ends the game.
        /// </summary>
        public const int MaxLinkDepth = 32;
        /// <summary>Linked changes in one call: the game stands still until it returns, and nothing can interrupt C#.</summary>
        public const int MaxLinkedSets = 4_096;
        public const int MaxModes = 16;
        /// <summary>What a manifest says about a mode: its short name, players, needs and maps.</summary>
        public const int MaxShortName = 16, MaxModePlayers = 16;
        public const int MaxNeeds = 32, MaxNeedText = 64, MaxNeedPart = 32, MaxNeedLeast = 100, MaxAbout = 100, MaxNeedValues = 16;
        /// <summary>The maps a pack brings along for one mode, and the characters of a map's id there.</summary>
        public const int MaxModeMaps = 16, MaxMapIdText = 32;
        /// <summary>The characters of the map that <c>modes.start</c> passes on.</summary>
        public const int MaxMapText = 80;
        /// <summary>How often the traffic that a script turned off is looked at.</summary>
        public const double TrafficLookSeconds = 1;
        public const int MaxCommands = 32;
        public const int MaxHelpChars = 200;
        public const int AnswerChars = 200;
        /// <summary>What one <c>cmd</c> may pass to a command, after its name.</summary>
        public const int MaxCommandWords = 16;
        public const int MaxWordChars = 200;
        /// <summary>
        /// A joined player's commands in FaultWindowSeconds that ran out of time, memory or stack, before their cmd to
        /// that pack is refused.
        /// </summary>
        public const int RemoteFailures = 3;
        public const int RemoteShutOutSeconds = 60;
        /// <summary>What joined players' commands may have waiting per pack, together: the rest stays the pack's own.</summary>
        public const int RemoteTimers = 128;
        /// <summary>Files being required inside one another.</summary>
        public const int MaxRequireDepth = 8;
        public const int MaxModuleName = 64;
        public const int MaxLuaFunctions = 16;
        public const int MaxGrants = 16;
        public const int MaxPackSettings = 12;
        public const int MaxSettingName = 40;
        public const int MaxSettingValues = 12;
        public const int MaxSettingValue = 32;
        /// <summary>How far from zero a number setting's min, max, step and default may be.</summary>
        public const int MaxSettingNumber = 1000000;
        /// <summary>Different names one pack may ask <c>player:has_perm</c> about: the toolkit remembers every unknown one.</summary>
        public const int MaxPermNames = 32;
        /// <summary>What one call of another mod's module may pass in; see <see cref="MaxGivenValues"/> for what it gives back.</summary>
        public const int MaxValueDepth = 8;
        public const int MaxTableKeys = 512;
        public const int MaxValues = 4_096;
        public const int MaxValueChars = 262_144;
        /// <summary>What a module's function or property may give back, in one table or all together: lists of a map's things.</summary>
        public const int MaxGivenValues = 16_384;
        /// <summary>A module call over this is reported, and counts towards the pack's fault.</summary>
        public const int SlowCallMs = 50;
        /// <summary>At most this much of a resume's longest module call doesn't count against its time.</summary>
        public const int MaxExcusedMs = 250;
        public const int FaultSlowCalls = 10;
        /// <summary>Handles to modules' objects per pack; the dead ones are dropped at most once per gap.</summary>
        public const int MaxHandles = 1_024;
        public const int HandleSweepSeconds = 1;
        /// <summary>Parts of one module, and members of one thing or part.</summary>
        public const int MaxParts = 64, MaxMembers = 256;
        /// <summary>Changed properties one pack holds, to put them back.</summary>
        public const int MaxHolds = 16_384;
        /// <summary>Queued work per pack, timer callbacks aside, beyond which script callbacks and module events aren't queued.</summary>
        public const int MaxQueue = 256;
        public const int MaxScopeUndos = 1_024;
        /// <summary>A pack's script log: what a quiet pack can write at once, and how fast that allowance comes back.</summary>
        public const int LogBurstLines = 100;
        public const int LogLinesPerSecond = 20;
        public const int LogLineChars = 500;
        /// <summary>A repeating timer or a connection that fails so often in a row is stopped.</summary>
        public const int ErrorsInARow = 5;
        /// <summary>Errors in a row about so many players stop a connection for everyone, so that two can't.</summary>
        public const int ErrorPlayers = 3;
        /// <summary>The different error texts of one place (a timer, a connection, a line that spawns) that are logged in
        /// full; the rest are only counted. And how often the host's feed names the same place as stopped.</summary>
        public const int ErrorTexts = 10;
        public const double StoppedFeedSeconds = 60;
        public const int FaultAborts = 3;
        /// <summary>A call the clock cut off after fewer instructions than this didn't use the time itself: the PC stalled.
        /// Tag's tick is about 1,100 with 4 players and 4,000 with 16.</summary>
        public const int StallInstructions = 10_000;
        /// <summary>Stalls in FaultWindowSeconds that fault the pack: a built-in like string.find can use the time in one instruction.</summary>
        public const int FaultStalls = 10;
        public const int FaultWindowSeconds = 60;
        public const int ErrorSummarySeconds = 10;
        /// <summary>A pack's errors kept for <c>ws errors</c>.</summary>
        public const int KeptErrors = 20;
        public const int DevPollSeconds = 1;
        public const int HeapCheckSeconds = 5;
        public const long HeapGrowthBytes = 536_870_912;
        public const long HeapCheckAllocBytes = 268_435_456;
        public const int HeapForcedGapSeconds = 1;
        /// <summary>A pack's reason on the Mods page, the feed and the log.</summary>
        public const int ReasonChars = 300;
        /// <summary>Old names of 1.1 the log gets from one pack, then only their number.</summary>
        public const int OldNameLines = 20;
        /// <summary>Modules' warnings a pack passes on: some at once, then one per gap. The rest are dropped.</summary>
        public const int WarnBurst = 5, WarnGapSeconds = 10;
        public const int TraceNameChars = 100;
        /// <summary>What a mod prints for one of its things.</summary>
        public const int MaxPrintChars = 100;
        public const int BannerChars = 200;
        /// <summary>A banner in bytes of UTF-8, colour tags included. The game's Crossplay exe splits every message over
        /// 1,170 bytes and sends the pieces unordered, and nobody has shown that a split banner arrives whole.</summary>
        public const int BannerBytes = 1_000;
        /// <summary>The toolkit cuts a banner here and counts colour tags, so the cut can fall inside one.</summary>
        public const int ToolkitBannerChars = 200;
        public const int BannerGapSeconds = 4;
        public const int BannerQueue = 3;
        public const int BannerDuplicateSeconds = 10;
        public const int MaxReplaceKey = 32;
        /// <summary>Between two modes that scripts start, over all packs.</summary>
        public const double ModeStartSeconds = 2;
        /// <summary>How long after a mode's end it keeps control, for the next one.</summary>
        public const double ControlGapSeconds = 1;
        /// <summary>How many Ticks a start from free roam waits, so that other mods have stepped back.</summary>
        public const int ControlTicks = 2;
        /// <summary>Between two tries to take control that was refused.</summary>
        public const double ControlRetrySeconds = 5;
        public const double StatusGapSeconds = 0.5, StatusRetrySeconds = 1;
        public const int StatusDetailsChars = 80;
        /// <summary>How far from now a status clock's moment may be.</summary>
        public const int StatusClockHours = 24;
        /// <summary>A status clock's moment that moved less than this is the same one; an end that moved more than the other is
        /// a new one, with its own warnings.</summary>
        public const double StatusSameMomentSeconds = 0.05, StatusNewEndSeconds = 1;
        /// <summary>The banners "1 minute left" and "10 seconds left": due at so many seconds, not sent below the second
        /// number, and not at all when the clock was first seen with less than the third.</summary>
        public const int MinuteBanner = 60, MinuteBannerLast = 50, MinuteBannerFrom = 75;
        public const int TenBanner = 10, TenBannerLast = 3, TenBannerFrom = 15;
        public const int StatusTries = 5;
        /// <summary>A player's first status banner waits this long after they appeared: a moment to look.</summary>
        public const int StatusFirstBannerSeconds = 1;
        /// <summary>A joined player has appeared once their input was seen at this many different times. The game also
        /// sets that time once when it resets their controls, so one change after the first isn't enough.</summary>
        public const int ArrivedInputs = 3;
        /// <summary>Whoever shows no sign counts after this long: three times the longest load measured.</summary>
        public const int ArrivedAtLatestSeconds = 45;
        /// <summary>Moves of one pack that wait or are under way.</summary>
        public const int MaxPendingMoves = 64;
        /// <summary>The wire clamps positions at 2000 on each axis.</summary>
        public const int MaxCoordinate = 1990;
        public const int MaxSpots = 16;
        /// <summary>Free-place searches of one pack: this many at once, then so many a second.</summary>
        public const int SpotsBurst = 4, SpotsPerSecond = 1;
        public const double TintCheckSeconds = 0.5;
        /// <summary>
        /// <c>player:anchor</c>: how often a held player is looked at; without a place, the feet are still below this
        /// between two looks and the place is where they are after so long anyway.
        /// </summary>
        public const double HoldCheckSeconds = 0.5, HoldStillMeters = 0.1, HoldSettleSeconds = 5;
        /// <summary>Further than the slack they're put back, at most so often; further than "gone", that's the new place.</summary>
        public const double HoldSlackMeters = 1, HoldGoneMeters = 15, HoldPutBackSeconds = 2;
        public const double HoldRemindSeconds = 60;
        public const double TintGapSeconds = 0.25;
        public const int TintTries = 5;
        public const double OutfitCheckSeconds = 0.5;
        public const double OutfitGapSeconds = 0.5;
        public const int OutfitTries = 5;
        /// <summary>Spawned things alive or on the way, per pack and over all packs; vehicles have their own.</summary>
        public const int MaxObjects = 150, MaxObjectsAll = 300, MaxVehicles = 32, MaxVehiclesAll = 48;
        /// <summary>Pieces over all packs; new ones a frame; the time all work on them may take in a frame, at least one step;
        /// how long after the call <c>done</c> says no; and how often it is looked at whether they are still there.</summary>
        public const int MaxPieces = 600, PiecesPerFrame = 16;
        public const double PiecesFrameMs = 2, PiecesDoneSeconds = 10, PiecesLookSeconds = 1;
        /// <summary>Live objects and places of pieces one joined player's cmd may have made, per pack.</summary>
        public const int RemoteObjects = 8;
        public const int SpawnBurst = 32, SpawnsPerSecond = 10, MovesPerSecond = 16;
        public const int MaxAreas = 128;
        /// <summary>How often objects and areas are looked at.</summary>
        public const double LookSeconds = 0.1;
        /// <summary>A longer step between two looks is a jump, and no area on the way counts as crossed.</summary>
        public const double MaxPathMeters = 15;
        /// <summary>How long after letting go a player still counts as who brought a thing.</summary>
        public const double HeldSeconds = 10;
        public const double LeavingRetrySeconds = 1;
        /// <summary>A thing that comes back: between a refusal and the next try, how many tries start per look over all
        /// packs, and how long it is away before the host is told.</summary>
        public const double RespawnRetrySeconds = 1;
        /// <summary>The same once the host was told that its place is blocked: the toolkit logs a line for each such try.</summary>
        public const double RespawnBlockedSeconds = 10;
        public const int RespawnsPerLook = 4;
        public const double RespawnTellSeconds = 10;
        public const double RespawnGapSeconds = 1;
        public const float MinShakeSeconds = 0.1f, MaxShakeSeconds = 5f, MaxShakeStrength = 0.5f;
        /// <summary>How often the clock and the weather that a mode changed are looked at.</summary>
        public const double WorldLookSeconds = 0.5;
        /// <summary>How far, in hours, the clock may be from the hour asked for before the change counts as refused.</summary>
        public const double HourTolerance = 0.25;
        public const double MinAreaSize = 0.5, MaxAreaRadius = 2000, MaxAreaSize = 4000, DefaultAreaHeight = 4;

        /// <summary>This runtime's version, checked against a manifest's "wobblyscript".</summary>
        public static readonly System.Version RuntimeVersion = new System.Version(1, 3, 0);

        /// <summary>Where the author of a pack from before 1.2 reads what changed.</summary>
        public const string ChangesUrl = "https://wobbly-cwan.github.io/mod-development/reference/wobblyscript/lua/from-1.1.html";

        /// <summary>Moves of one player that wait or are under way, over all packs.</summary>
        public const int MaxMovesPerPlayer = 8;
        /// <summary>A move that the game answers busy is asked again this much later, until it has waited so long.</summary>
        public const double MoveAgainSeconds = 0.25, MoveWaitSeconds = 15;

        /// <summary>How often a camera that a script set is looked at, and how long a sign stays after its last user.</summary>
        public const double CameraCheckSeconds = 0.5, CameraSignStaysSeconds = 1;
        /// <summary>Different places of a fixed camera that one pack may ask for in a second.</summary>
        public const int CameraPlacesPerSecond = 5;
        public const double MinCameraLookMeters = 0.1;

        /// <summary><c>player:drive</c>: how long one may take, and how often it looks for a body while there is none.</summary>
        public const double DriveSeconds = 15, DriveBodySeconds = 0.5;
        /// <summary>From a vehicle's arrival to the seat; the wait for a pilot to look ahead; until the old vehicle goes.</summary>
        public const double DriveSettleSeconds = 0.5, DriveCameraSeconds = 1, DriveDiscardSeconds = 1;
        public const int DriveTries = 3;
        /// <summary>
        /// How far apart vehicles appear when the place is taken, to the side and back. Land fits the sports car; sea and
        /// air are guesses.
        /// </summary>
        public const double DriveSideLand = 6, DriveBackLand = 11, DriveSideSea = 8, DriveBackSea = 14, DriveSideAir = 14, DriveBackAir = 14;
        /// <summary>The places looked at: so many beside each other, in so many rows.</summary>
        public const int DriveColumns = 7, DriveRows = 6;
        /// <summary>The room a player takes from a place, and the height above or below it from which they don't.</summary>
        public const double DrivePlayerMeters = 0.5, DriveHeightMeters = 3;
        public const float DriveAboveMeters = 5;
        /// <summary>A drive that keeps the speed: how far over the driver the new vehicle waits; how long "here" is tried and the
        /// whole change; how often; and how long it asks for air around it.</summary>
        public const float DriveParkMeters = 40;
        public const double DriveHereSeconds = 3, DriveMovingSeconds = 8, DriveChangeEvery = 0.1, DriveRoomSeconds = 1;
        /// <summary>How far off a waiting vehicle may face before it's turned.</summary>
        public const double DriveAimDegrees = 15;

        // Saved data.
        /// <summary>Characters of one value as JSON, of one person's keys and values, and of a whole pack's in a world.</summary>
        public const int StoredValueChars = 262_144, StoredPersonChars = 262_144, StoredPackChars = 8_388_608;
        public const int StoredKeyChars = 100, StoredDepth = 8;
        /// <summary>Table entries walked in one set.</summary>
        public const int StoredSteps = 65_536;
        public const double StoredWarnShare = 0.8;
        /// <summary>A pack's script waits this long for its saved data to load.</summary>
        public const double StorageReadySeconds = 5;

        /// <summary>Between two numbers sent to one number board.</summary>
        public const double BoardNumberSeconds = 0.2;

        /// <summary>Between two dings of one light column for one player.</summary>
        public const double DingSeconds = 0.2;

        // player:hide_icon. The lead is what was measured in the game: don't shorten it.
        /// <summary>How far ahead of the session clock the "no character" message is stamped.</summary>
        public const ulong IconLeadMs = 30_000;
        public const double IconBlockSeconds = 2, IconTrySeconds = 0.2;
        public const int IconShowTries = 5;
        /// <summary>A PC first seen less than this before a show gets it again, after each of the resend times.</summary>
        public const double IconNewPcSeconds = 30;
        public static readonly double[] IconResendSeconds = { 6, 15 };
        /// <summary>After a new body the empty name goes again: the other PC may still have the old body.</summary>
        public static readonly double[] IconNameSeconds = { 0.25, 0.5, 1 };
    }
}
