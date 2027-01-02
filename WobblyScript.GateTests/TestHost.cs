using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>A host in memory: players, a fake clock's time, recorded banners, feed lines and log.</summary>
    internal sealed class TestHost : IHost
    {
        public Clock Clock;
        /// <summary>Moved by the harness with each frame, also under the real clock.</summary>
        public double Time;
        public double GameTime { get; set; }
        public bool IsAuthority { get; set; } = true;
        public bool CheatsOn { get; set; }
        public MapKind Map { get; set; }
        public SessionKind Session { get; set; } = SessionKind.Offline;
        public readonly List<PlayerInfo> PlayerList = new List<PlayerInfo>();
        public readonly List<string> Logs = new List<string>();
        public readonly List<(double At, uint? Target, string Text)> Banners = new List<(double, uint?, string)>();
        public readonly List<string> Feeds = new List<string>();
        public readonly List<string> ModeKeys = new List<string>();
        public readonly List<TestScope> Scopes = new List<TestScope>();

        public TestHost() => AddPlayer(1, "Alice", true, primary: true);

        public void AddPlayer(uint id, string name, bool local, bool primary = false) =>
            PlayerList.Add(new PlayerInfo { Id = id, Name = name, IsLocal = local, IsPrimary = primary, HasPosition = true, X = id, Y = 2, Z = 3 });

        /// <summary>Puts a joined player on a PC, with everyone else who has its number.</summary>
        public void OnPc(uint id, uint pc)
        {
            int i = PlayerList.FindIndex(p => p.Id == id);
            var p = PlayerList[i];
            p.Pc = pc;
            PlayerList[i] = p;
        }

        public void RemovePlayer(uint id) => PlayerList.RemoveAll(p => p.Id == id);

        /// <summary>Puts a player somewhere, or takes their position away.</summary>
        public void Place(uint id, float x, float y, float z, bool hasPosition = true)
        {
            int i = PlayerList.FindIndex(p => p.Id == id);
            if (i < 0) return;
            var p = PlayerList[i];
            p.X = x;
            p.Y = y;
            p.Z = z;
            p.HasPosition = hasPosition;
            PlayerList[i] = p;
        }

        /// <summary>"id capability" of everyone who may.</summary>
        public readonly HashSet<string> Permissions = new HashSet<string>();
        public int PermissionCalls;
        public bool PermissionThrows;
        public bool HasPermission(uint id, string capability)
        {
            PermissionCalls++;
            if (PermissionThrows) throw new InvalidOperationException("no permissions here");
            return Permissions.Contains(id + " " + capability);
        }

        public void Log(LogLevel l, string msg) => Logs.Add(l + " " + msg);
        public double RealTime => Time;
        /// <summary>Players who haven't appeared in the world yet; everyone else has.</summary>
        public readonly HashSet<uint> Loading = new HashSet<uint>();
        /// <summary>"look" and "players", in the order of the calls.</summary>
        public readonly List<string> ArrivalCalls = new List<string>();
        public void LookForArrivals() => ArrivalCalls.Add("look");

        public IReadOnlyList<PlayerInfo> Players()
        {
            ArrivalCalls.Add("players");
            return PlayerList.Where(p => !Loading.Contains(p.Id)).ToList();
        }

        public PlayerInfo? PlayerById(uint id) => Loading.Contains(id) ? null : InSession(id);

        public PlayerInfo? InSession(uint id)
        {
            foreach (var p in PlayerList)
                if (p.Id == id) return p;
            return null;
        }

        // The feet are not the body: a metre lower, and facing east unless a case says otherwise.
        public readonly Dictionary<uint, ScriptPosition?> FeetAt = new Dictionary<uint, ScriptPosition?>();
        public bool FeetThrows;

        public ScriptPosition? Feet(uint id)
        {
            if (FeetThrows) throw new InvalidOperationException("no feet here");
            var p = PlayerById(id);
            if (p == null) return null;
            if (FeetAt.TryGetValue(id, out var at)) return at;
            return p.Value.HasPosition ? new ScriptPosition(p.Value.X, p.Value.Y - 1, p.Value.Z, 90) : (ScriptPosition?)null;
        }

        public string Banner(uint? target, string text)
        {
            Banners.Add((Time, target, text));
            return BannerRefusal ?? "Queued";
        }

        /// <summary>Each card and each taking away (a null text), with the line as the display read it at that moment, such as
        /// "1:20 left   Tag" and the details below. The display counts the clock on by itself: see <see cref="Screen"/>.</summary>
        public readonly List<(double At, uint Id, string Text)> Statuses = new List<(double, uint, string)>();
        /// <summary>The same calls as <see cref="Statuses"/>, as the toolkit got them.</summary>
        public readonly List<(double At, uint Id, string Text, string Details, double? Left, double? Passed)> Cards =
            new List<(double, uint, string, string, double?, double?)>();
        /// <summary>Players whose PC can't show the display, and those who can't say yet.</summary>
        public readonly HashSet<uint> NoToolkit = new HashSet<uint>(), NotReady = new HashSet<uint>();

        /// <summary>Calls of Hud.</summary>
        public int StatusCalls;
        public string StatusRefusal, BannerRefusal;

        public string HudReach(uint id) => NoToolkit.Contains(id) ? "No" : NotReady.Contains(id) ? "NotYet" : "Yes";

        public string Hud(uint id, string text, string details, double? left, double? passed)
        {
            StatusCalls++;
            if (text != null && NoToolkit.Contains(id)) return "NoToolkit";
            if (NotReady.Contains(id)) return "NotReadyYet";
            if (StatusRefusal != null) return StatusRefusal;
            Cards.Add((Time, id, text, details, left, passed));
            Statuses.Add((Time, id, text == null ? null : Reads(text, details, left, passed)));
            return "Queued";
        }

        /// <summary>What this player's display reads now, null without a card.</summary>
        public string Screen(uint id)
        {
            var i = Cards.FindLastIndex(c => c.Id == id);
            if (i < 0 || Cards[i].Text == null) return null;
            var c = Cards[i];
            return Reads(c.Text, c.Details, c.Left - (Time - c.At), c.Passed + (Time - c.At));
        }

        private static string Reads(string text, string details, double? left, double? passed)
        {
            if (left.HasValue) text = ClockText(left.Value, true) + " left   " + text;
            else if (passed.HasValue) text = ClockText(passed.Value, false) + "   " + text;
            return details == null ? text : text + "\n" + details;
        }

        // m:ss, from an hour h:mm:ss, as the toolkit writes it.
        private static string ClockText(double time, bool down)
        {
            long n = StatusClock.Seconds(time, down);
            return n < 3600 ? n / 60 + ":" + (n % 60).ToString("00")
                : n / 3600 + ":" + (n / 60 % 60).ToString("00") + ":" + (n % 60).ToString("00");
        }

        public void Feed(string text) => Feeds.Add(text);
        public void ModeChanged(string key) => ModeKeys.Add(key);

        /// <summary>The rig's frame, for <see cref="Controls"/>.</summary>
        public int Frame;
        /// <summary>Each change of who has control; no mode: free roam.</summary>
        public readonly List<(double At, int Frame, ModeDecl Mode, string Pack)> Controls = new List<(double, int, ModeDecl, string)>();
        private ModeDecl control;
        public Action<ModeDecl> Controlled;
        public void Control(ModeDecl mode, string pack)
        {
            if (mode == control) return;
            control = mode;
            Controls.Add((Time, Frame, mode, pack));
            Controlled?.Invoke(mode);
        }
        public readonly List<string> Answers = new List<string>();
        public void Answer(uint player, string text, bool error) => Answers.Add(player + (error ? " error: " : ": ") + text);

        /// <summary>What State answers, by id and state; nil when unset.</summary>
        public readonly Dictionary<(uint, PlayerState), bool?> States = new Dictionary<(uint, PlayerState), bool?>();
        public bool? State(uint id, PlayerState what) => States.TryGetValue((id, what), out var v) ? v : null;

        public readonly List<(uint Id, float X, float Y, float Z, float? Yaw)> Teleports = new List<(uint, float, float, float, float?)>();
        /// <summary>Answer before Teleport returns; else the answer waits in <see cref="Moves"/>.</summary>
        public bool TeleportsNow;
        public string TeleportStatus;
        public bool TeleportThrows;
        /// <summary>What each Teleport and Spots call takes on a fake clock.</summary>
        public double SlowMs;
        /// <summary>An answered "arrived" also puts the player there.</summary>
        public bool TeleportsMove;
        public readonly List<Action<string>> Moves = new List<Action<string>>();

        public void Teleport(uint id, float x, float y, float z, float? yaw, Action<string> done)
        {
            if (SlowMs > 0) Clock.Advance(SlowMs);
            if (TeleportThrows) throw new InvalidOperationException("no teleport here");
            Teleports.Add((id, x, y, z, yaw));
            HoldCalls.Add("teleport " + id);
            if (PlayerById(id) == null) done("TargetLeft");
            else if (TeleportsNow)
            {
                if (TeleportsMove && TeleportStatus == null) Place(id, x, y, z);
                done(TeleportStatus);
            }
            else Moves.Add(done);
        }

        /// <summary>Body identities by player id; a player without one here has none to read.</summary>
        public readonly Dictionary<uint, int> BodyIds = new Dictionary<uint, int>();
        public bool BodyIdThrows;
        public int? BodyId(uint id)
        {
            if (BodyIdThrows) throw new InvalidOperationException("no bodies here");
            return BodyIds.TryGetValue(id, out var body) ? body : (int?)null;
        }

        /// <summary>Players whose last body died: answered once by LastBodyDied.</summary>
        public readonly HashSet<uint> LastDied = new HashSet<uint>();
        public int LastDiedCalls;
        public bool LastDiedThrows;
        public bool LastBodyDied(uint id)
        {
            LastDiedCalls++;
            if (LastDiedThrows) throw new InvalidOperationException("no old bodies here");
            return LastDied.Remove(id);
        }

        public readonly List<(uint Id, Vec3? At, float? Yaw)> Respawns = new List<(uint, Vec3?, float?)>();
        /// <summary>One answer per respawn, given before Respawn returns; with none left the answer waits in <see cref="Moves"/>.</summary>
        public readonly Queue<string> RespawnAnswers = new Queue<string>();
        public bool RespawnThrows;
        public void Respawn(uint id, Vec3? at, float? yaw, Action<string> done)
        {
            if (RespawnThrows) throw new InvalidOperationException("no respawn here");
            Respawns.Add((id, at, yaw));
            if (RespawnAnswers.Count > 0) done(RespawnAnswers.Dequeue());
            else Moves.Add(done);
        }

        public readonly List<(uint Id, float Seconds, float Strength)> Shakes = new List<(uint, float, float)>();
        public bool ShakeOk = true;

        /// <summary>"keys off 2", "stand 2 90", "let go 2", in the order of the calls.</summary>
        public readonly List<string> HoldCalls = new List<string>();
        public string KeysOffAnswer = null, StandAnswer = null;
        /// <summary>What Look answers, by id; a player without one here has no body.</summary>
        public readonly Dictionary<uint, HoldLook> Looks = new Dictionary<uint, HoldLook>();

        public string KeysOff(uint id)
        {
            HoldCalls.Add("keys off " + id);
            return KeysOffAnswer;
        }

        public string Stand(uint id, float? yaw)
        {
            HoldCalls.Add("stand " + id + (yaw.HasValue ? " " + yaw.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""));
            return StandAnswer;
        }

        public void LetGo(uint id)
        {
            HoldCalls.Add("let go " + id);
            VehicleCalls.Add("let go " + id);
            VehiclesHeld.Remove(id);
        }
        public HoldLook? Look(uint id) => Looks.TryGetValue(id, out var look) ? look : (HoldLook?)null;

        /// <summary>"view 2 1 2 3 > 4 5 6", "view 2 watches 3", "view 2 own", in the order of the calls.</summary>
        public readonly List<string> ViewCalls = new List<string>();
        /// <summary>Why the next view can't be shown; the answer comes inside the call.</summary>
        public string ViewAnswer;
        /// <summary>The done of each view set, for an answer that comes later.</summary>
        public readonly List<Action<string>> ViewDone = new List<Action<string>>();
        /// <summary>Whose camera the game has taken: HasView says so until the view is set again.</summary>
        public readonly HashSet<uint> ViewTaken = new HashSet<uint>();
        /// <summary>The signs that stand, by their places.</summary>
        public readonly List<string> Signs = new List<string>();
        private readonly Dictionary<uint, SharedSigns<string>.Sign> looking = new Dictionary<uint, SharedSigns<string>.Sign>();
        private SharedSigns<string> signs;

        private SharedSigns<string> SignList => signs ?? (signs = new SharedSigns<string>(key => Signs.Remove(key)));

        public void SetView(uint id, View? view, Action<string> done)
        {
            var v = view.GetValueOrDefault();
            ViewCalls.Add("view " + id + (!view.HasValue ? " own" : v.Other.HasValue ? " watches " + v.Other : " " +
                string.Join(" ", new[] { v.From.X, v.From.Y, v.From.Z }) + " > " + string.Join(" ", new[] { v.At.X, v.At.Y, v.At.Z })));
            ViewTaken.Remove(id);
            if (view.HasValue && ViewAnswer != null)
            {
                var why = ViewAnswer;
                ViewAnswer = null;
                done(why);
                return;
            }
            if (view.HasValue) ViewDone.Add(done);
            Unlook(id);
            if (view.HasValue && !v.Other.HasValue)
                looking[id] = SignList.Take(v, _ =>
                {
                    Signs.Add(v.Key);
                    return v.Key;
                });
        }

        public int ViewLooks;
        public bool HasView(uint id)
        {
            ViewLooks++;
            return !ViewTaken.Contains(id);
        }

        private void Unlook(uint id)
        {
            if (!looking.TryGetValue(id, out var sign)) return;
            looking.Remove(id);
            SignList.Give(sign, RealTime);
        }

        /// <summary>The game's side of a frame: whoever left looks from no sign, and unused signs go.</summary>
        public void PumpViews()
        {
            foreach (var id in looking.Keys.Where(id => PlayerById(id) == null).ToList()) Unlook(id);
            SignList.Pump(RealTime);
        }

        // Vehicles. "prepare 3", "let go 2", "seat 2 3", "seat 2 1>3", "free 3 fly", "hold vehicle 2", in the order of the calls.
        public readonly List<string> VehicleCalls = new List<string>();
        /// <summary>The key each player drives, by id.</summary>
        public readonly Dictionary<uint, long> Driving = new Dictionary<uint, long>();
        /// <summary>One answer per seat; with none left the answer is null.</summary>
        public readonly Queue<string> SeatAnswers = new Queue<string>();
        public readonly HashSet<long> Airborne = new HashSet<long>();
        public readonly HashSet<uint> VehiclesHeld = new HashSet<uint>();
        public string PrepareAnswer = null, HoldVehicleAnswer = null;
        public bool Ahead = true;

        /// <summary>"keep 1", "leave 1", in the order of the calls.</summary>
        public readonly List<string> PlaceCalls = new List<string>();
        public bool? PlaceAnswer = true;
        /// <summary>The ground at or under a point; unset: none anywhere.</summary>
        public Func<float, float, float, float?> Ground;
        private long places;

        /// <summary>What <c>world.ground</c> finds at a point; unset: no ground anywhere.</summary>
        public Func<float, float, float, (string Why, float Height)> GroundRule;
        public string FindGround(float x, float y, float z, out float height)
        {
            var found = GroundRule?.Invoke(x, y, z) ?? ("no ground", 0f);
            height = found.Height;
            return found.Why;
        }

        /// <summary>The places kept loaded and not left yet.</summary>
        public readonly Dictionary<long, Vec3> KeptPlaces = new Dictionary<long, Vec3>();
        public long KeepPlace(float x, float y, float z)
        {
            PlaceCalls.Add("keep " + ++places);
            KeptPlaces[places] = new Vec3 { X = x, Y = y, Z = z };
            return places;
        }

        public bool? PlaceReady(long place) => PlaceAnswer;

        public void LeavePlace(long place)
        {
            if (place != 0) PlaceCalls.Add("leave " + place);
            KeptPlaces.Remove(place);
        }

        // The traffic: the cars that drive, and who sits in each.
        public sealed class TestCar { public uint? Player; }
        public bool HasTraffic = true, TrafficOn = true;
        public readonly List<TestCar> Cars = new List<TestCar>();
        /// <summary>Every call of <see cref="SetTraffic"/>, "off" or "on".</summary>
        public readonly List<string> TrafficCalls = new List<string>();

        /// <summary>A car the game makes, which it does only while the traffic is on; else null.</summary>
        public TestCar NewCar(uint? player = null)
        {
            if (!HasTraffic || !TrafficOn) return null;
            var car = new TestCar { Player = player };
            Cars.Add(car);
            return car;
        }

        public bool SetTraffic(bool on)
        {
            TrafficCalls.Add(on ? "on" : "off");
            if (!HasTraffic) return false;
            TrafficOn = on;
            if (!on) Cars.RemoveAll(c => c.Player == null);
            return true;
        }

        public float? GroundAt(float x, float y, float z) => Ground?.Invoke(x, y, z);

        public long? Drives(uint id) => Driving.TryGetValue(id, out var key) ? key : (long?)null;
        public bool InTheAir(long key) => Airborne.Contains(key);
        public bool LooksAhead(long key) => Ahead;
        public void Free(long key, bool fly) => VehicleCalls.Add("free " + key + (fly ? " fly" : ""));
        public bool VehicleHeld(uint id) => VehiclesHeld.Contains(id);

        public string Prepare(long key)
        {
            VehicleCalls.Add("prepare " + key);
            return PrepareAnswer;
        }

        /// <summary>Seats are answered by <see cref="AnswerSeats"/>, not before Seat returns.</summary>
        public bool HoldSeats;
        private readonly List<Action> seats = new List<Action>();

        public void Seat(uint id, long? from, long key, Action<string> done)
        {
            VehicleCalls.Add("seat " + id + " " + (from.HasValue ? from + ">" : "") + key);
            var why = SeatAnswers.Count > 0 ? SeatAnswers.Dequeue() : null;
            Action answer = () =>
            {
                // A seat that failed got them out all the same; one that was taken is refused before that.
                if (why != "seat taken") Sit(id, why == null);
                if (why == null)
                {
                    Driving[id] = key;
                    var v = Objects[key];
                    Place(id, v.X, v.Y + 1, v.Z);
                }
                done(why);
            };
            if (HoldSeats) seats.Add(answer);
            else answer();
        }

        public void AnswerSeats()
        {
            var due = seats.ToList();
            seats.Clear();
            foreach (var answer in due) answer();
        }

        /// <summary>Whether the new kind can be where the old vehicle is.</summary>
        public bool Fits = true;
        /// <summary>The answer to a change, by the place (null: here) and whether air is asked for; unset: it works.</summary>
        public Func<Vec3?, bool, string> ChangeRule;
        /// <summary>Every try: "2 1>3 here room", or "2 1>3 at 20 0 0".</summary>
        public readonly List<string> ChangeTries = new List<string>();

        public bool FitsHere(long from, SpawnRow next, Vec3? place) => Fits;

        /// <summary>Every turn of a waiting vehicle: "turn 2 90".</summary>
        public readonly List<string> Turns = new List<string>();

        public void Turn(long key, float yaw)
        {
            Turns.Add("turn " + key + " " + Inv(yaw));
            Objects[key].Yaw = yaw;
        }

        public string Change(uint id, long from, long to, Vec3? place, float yaw, bool room, Action<string> done)
        {
            var where = place.HasValue ? "at " + Inv(place.Value.X) + " " + Inv(place.Value.Y) + " " + Inv(place.Value.Z) : "here";
            ChangeTries.Add(id + " " + from + ">" + to + " " + where + (room ? " room" : ""));
            var why = ChangeRule?.Invoke(place, room);
            if (why != null) return why;
            VehicleCalls.Add("change " + id + " " + from + ">" + to + " " + where);
            var at = place ?? new Vec3 { X = (float)Objects[from].X, Y = (float)Objects[from].Y, Z = (float)Objects[from].Z };
            var v = Objects[to];
            v.X = at.X;
            v.Y = at.Y;
            v.Z = at.Z;
            var answer = SeatAnswers.Count > 0 ? SeatAnswers.Dequeue() : null;
            Action tell = () =>
            {
                Sit(id, answer == null);
                if (answer == null)
                {
                    Driving[id] = to;
                    Place(id, v.X, v.Y + 1, v.Z);
                }
                done(answer);
            };
            if (HoldSeats) seats.Add(tell);
            else tell();
            return null;
        }

        private static string Inv(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public void Sit(uint id, bool seated)
        {
            States[(id, PlayerState.Seated)] = seated;
            Looks[id] = new HoldLook(seated, false, false);
            if (!seated) Driving.Remove(id);
        }

        public string HoldVehicle(uint id)
        {
            VehicleCalls.Add("hold vehicle " + id);
            if (HoldVehicleAnswer == null) VehiclesHeld.Add(id);
            return HoldVehicleAnswer;
        }

        // The clock and the weather. A lock is another mod's: the call goes through and the value stays.
        public double? HourNow = 12;
        public bool HourLocked, WeatherLocked;
        public List<string> WeatherList = new List<string> { "clear", "rain", "storm" };
        public int WeatherNow;
        public readonly List<double> HourSets = new List<double>();
        public readonly List<int> WeatherSets = new List<int>();
        public double? Hour() => HourNow;
        public bool HourFails, WeatherFails;
        // The game's day: one more when the clock passes midnight, or is put past it from before. A day is 2400 s.
        public int DayNow;
        public bool DayReads = true;
        public double ClockRateNow = 0.01;
        public int? Day() => HourNow.HasValue && DayReads ? DayNow : (int?)null;
        private static bool Late(double hour) => (hour + 18) % 24 >= 18;
        public bool SetHour(double hour, bool newDay = true)
        {
            if (!HourNow.HasValue || HourFails) return false;
            HourSets.Add(hour);
            if (HourLocked) return true;
            if (newDay && Late(hour) && !Late(HourNow.Value)) DayNow++;
            HourNow = hour;
            return true;
        }
        /// <summary>Real time passes and the clock runs, for less than a day.</summary>
        public void Pass(double seconds)
        {
            Time += seconds;
            if (!HourNow.HasValue) return;
            double hour = HourNow.Value + seconds * ClockRateNow;
            if (!Late(HourNow.Value) && hour >= 24) DayNow++;
            HourNow = hour % 24;
        }
        // A save of the game: what it got instead of the current values.
        public event Action BeforeSave;
        public (double? Hour, int? Weather) Saved;
        public void SetSaved(double? hour, int? weather) => Saved = (hour, weather);
        public void Save()
        {
            Saved = default;
            BeforeSave?.Invoke();
        }
        public IReadOnlyList<string> Weathers() => WeatherList;
        public int Weather() => WeatherNow;
        public bool SetWeather(int index)
        {
            if (WeatherFails) return false;
            WeatherSets.Add(index);
            if (!WeatherLocked) WeatherNow = index;
            return true;
        }
        public bool Shake(uint id, float seconds, float strength)
        {
            Shakes.Add((id, seconds, strength));
            return ShakeOk;
        }

        public sealed class TestObject
        {
            public long Key;
            public SpawnRow Row;
            public float X, Y, Z, Yaw;
            public bool Fixed, Alive = true, InUse;
            /// <summary>The player holding it; <see cref="HeldOther"/> for a hold that isn't a player's hands.</summary>
            public uint? HeldBy;
            public bool HeldOther;
            /// <summary>The spawn's answer is still held.</summary>
            public bool Pending;
        }

        /// <summary>Every object SpawnObject made, gone ones included.</summary>
        public readonly Dictionary<long, TestObject> Objects = new Dictionary<long, TestObject>();
        /// <summary>One answer per spawn (null, "blocked" or "failed"); with none left the answer is null.</summary>
        public readonly Queue<string> SpawnAnswers = new Queue<string>();
        /// <summary>Spawns are answered by <see cref="AnswerSpawns"/>, not before SpawnObject returns.</summary>
        public bool HoldSpawns;
        /// <summary>Asked for each spawn: why the thing can't appear at x, y, z, such as "failed" where that part of the map isn't
        /// loaded, or null.</summary>
        public Func<SpawnRow, float, float, float, string> SpawnRule;
        /// <summary>Null: every prefab is known.</summary>
        public HashSet<string> KnownPrefabs;
        public bool Available = true, BlockMoves, SpawnThrows;
        /// <summary>What FixObject answers instead of doing it.</summary>
        public string FixAnswer;
        public readonly List<(long Key, float X, float Y, float Z, float? Yaw)> ObjectMoves = new List<(long, float, float, float, float?)>();
        public readonly List<long> Removes = new List<long>();
        private readonly List<Action> held = new List<Action>();
        private long keys;

        public bool PrefabKnownThrows;
        public bool PrefabKnown(string prefab) => PrefabKnownThrows ? throw new InvalidOperationException("no network")
            : KnownPrefabs == null || KnownPrefabs.Contains(prefab);
        public bool ObjectsAvailable => Available;

        public long SpawnObject(SpawnRow row, float x, float y, float z, float yaw, bool fixedInPlace, Action<string> done)
        {
            if (SpawnThrows) throw new InvalidOperationException("no spawning here");
            var o = new TestObject
            {
                Key = ++keys, Row = row, X = x, Y = y, Z = z, Yaw = yaw, Pending = true,
                Fixed = fixedInPlace,
            };
            Objects[o.Key] = o;
            var why = SpawnAnswers.Count > 0 ? SpawnAnswers.Dequeue() : null;
            why = SpawnRule?.Invoke(row, x, y, z) ?? why;
            Action answer = () =>
            {
                o.Pending = false;
                if (why != null) o.Alive = false;
                done(why);      // even for one removed meanwhile: the runtime has to ignore it
            };
            if (HoldSpawns) held.Add(answer);
            else answer();
            return o.Key;
        }

        /// <summary>The numbers put on boards, and whether a board can't take one yet.</summary>
        public readonly List<(long Key, int Number)> Numbers = new List<(long, int)>();
        public bool BoardsNotReady;
        public bool ShowNumber(long key, sbyte number)
        {
            if (BoardsNotReady || Live(key) == null) return false;
            Numbers.Add((key, number));
            return true;
        }

        public void AnswerSpawns()
        {
            var due = held.ToList();
            held.Clear();
            foreach (var answer in due) answer();
        }

        private TestObject Live(long key) => Objects.TryGetValue(key, out var o) && o.Alive && !o.Pending ? o : null;

        /// <summary>The game took it.</summary>
        public void Lose(long key) => Objects[key].Alive = false;

        public bool ObjectPositionFailsOnce;
        public Vec3? ObjectPosition(long key)
        {
            if (ObjectPositionFailsOnce)
            {
                ObjectPositionFailsOnce = false;
                throw new InvalidOperationException("no transform");
            }
            var o = Live(key);
            return o == null ? (Vec3?)null : new Vec3 { X = o.X, Y = o.Y, Z = o.Z };
        }

        public float? ObjectYaw(long key) => Live(key)?.Yaw;

        public int HeldReads;
        public bool ObjectHeld(long key, out uint? by)
        {
            HeldReads++;
            var o = Live(key);
            by = o?.HeldBy;
            return o != null && (o.HeldBy.HasValue || o.HeldOther);
        }

        public string MoveObject(long key, float x, float y, float z, float? yaw)
        {
            var o = Live(key);
            if (o == null) return "gone";
            ObjectMoves.Add((key, x, y, z, yaw));
            if (o.InUse) return "busy";
            if (BlockMoves) return "blocked";
            o.X = x;
            o.Y = y;
            o.Z = z;
            o.Yaw = yaw ?? o.Yaw;
            return null;
        }

        public string FixObject(long key, bool fix)
        {
            var o = Live(key);
            if (o == null) return "gone";
            if (FixAnswer != null) return FixAnswer;
            o.Fixed = fix;
            return null;
        }

        public bool RemoveObject(long key)
        {
            Removes.Add(key);
            if (!Objects.TryGetValue(key, out var o)) return true;
            if (o.InUse) return false;
            o.Alive = false;
            return true;
        }

        public int AliveObjects => Objects.Values.Count(o => o.Alive);

        public sealed class TestPiece
        {
            public long Key;
            public SpawnRow Row;
            public PieceAt At;
            public Rgb? Color;
            public bool Alive = true, Pending;
        }

        /// <summary>Every piece SpawnPiece made, gone ones included.</summary>
        public readonly Dictionary<long, TestPiece> Pieces = new Dictionary<long, TestPiece>();
        /// <summary>One answer per spawn (null, "loading" or "failed"); with none left the answer is null.</summary>
        public readonly Queue<string> PieceAnswers = new Queue<string>();
        /// <summary>Asked for each spawn: why no piece can appear there, or null.</summary>
        public Func<PieceAt, string> PieceRule;
        /// <summary>Spawns are answered by <see cref="AnswerPieces"/>, not before SpawnPiece returns.</summary>
        public bool HoldPieces, PiecesTakeNoColor, RefusePieceRemoves;
        /// <summary>What each call takes on a fake clock.</summary>
        public double PieceMs;
        public int PieceSpawns, PieceMoves, PieceRemoves, PiecePaints;
        private readonly List<Action> heldPieces = new List<Action>();

        private void PieceCall()
        {
            if (PieceMs > 0) Clock.Advance(PieceMs);
        }

        public int PieceCalls => PieceSpawns + PieceMoves + PieceRemoves + PiecePaints;
        public List<TestPiece> AlivePieces => Pieces.Values.Where(p => p.Alive).ToList();

        public long SpawnPiece(SpawnRow row, PieceAt at, Rgb? color, Action<string> done)
        {
            PieceCall();
            PieceSpawns++;
            var piece = new TestPiece { Key = ++keys, Row = row, At = at, Color = PiecesTakeNoColor ? null : color, Pending = true };
            Pieces[piece.Key] = piece;
            var why = PieceAnswers.Count > 0 ? PieceAnswers.Dequeue() : null;
            why = PieceRule?.Invoke(at) ?? why;
            Action answer = () =>
            {
                piece.Pending = false;
                if (why != null) piece.Alive = false;
                done(why);      // even for one removed meanwhile: the runtime has to ignore it
            };
            if (HoldPieces) heldPieces.Add(answer);
            else answer();
            return piece.Key;
        }

        /// <summary>Answers the first so many held spawns.</summary>
        public void AnswerPieces(int most = int.MaxValue)
        {
            var due = heldPieces.Take(most).ToList();
            heldPieces.RemoveRange(0, due.Count);
            foreach (var answer in due) answer();
        }

        private TestPiece LivePiece(long key) => Pieces.TryGetValue(key, out var p) && p.Alive && !p.Pending ? p : null;

        public bool MovePiece(long key, PieceAt at)
        {
            PieceCall();
            var piece = LivePiece(key);
            if (piece == null) return false;
            PieceMoves++;
            piece.At = at;
            return true;
        }

        public bool PaintPiece(long key, Rgb color)
        {
            PieceCall();
            var piece = LivePiece(key);
            if (piece == null) return false;
            PiecePaints++;
            if (PiecesTakeNoColor) return false;
            piece.Color = color;
            return true;
        }

        public bool HasPiece(long key) => LivePiece(key) != null;

        public sealed class TestColumn
        {
            public long Key;
            public Vec3 At;
            public ColumnLook Look;
            public readonly Dictionary<uint, ColumnLook> Own = new Dictionary<uint, ColumnLook>();
            public bool Alive = true;
            public Action<string> Gone;
        }

        /// <summary>On purpose not the toolkit's number.</summary>
        public int MostColumns = 20;
        /// <summary>How many other mods have up.</summary>
        public int OtherColumns;
        /// <summary>Every column AddColumn made, gone ones included.</summary>
        public readonly Dictionary<long, TestColumn> Columns = new Dictionary<long, TestColumn>();
        public readonly Queue<string> ColumnRefusals = new Queue<string>();
        public List<TestColumn> AliveColumns => Columns.Values.Where(c => c.Alive).OrderBy(c => c.Key).ToList();

        public long AddColumn(Vec3 at, ColumnLook look, Action<string> gone, out string why)
        {
            why = ColumnRefusals.Count > 0 ? ColumnRefusals.Dequeue() : ColumnsFree == 0 ? "TooMany" : null;
            if (why != null) return 0;
            var column = new TestColumn { Key = ++keys, At = at, Look = look, Gone = gone };
            Columns[column.Key] = column;
            return column.Key;
        }

        public bool SetColumnLook(long key, uint? player, ColumnLook? look)
        {
            if (!Columns.TryGetValue(key, out var column) || !column.Alive) return false;
            if (!player.HasValue) column.Look = look.Value;
            else if (InSession(player.Value) == null) return false;
            else if (look.HasValue) column.Own[player.Value] = look.Value;
            else column.Own.Remove(player.Value);
            return true;
        }

        /// <summary>Every ding sent, and a switch that makes DingColumn refuse.</summary>
        public readonly List<(long Key, uint Player)> Dings = new List<(long Key, uint Player)>();
        public bool RefuseDings;

        public bool DingColumn(long key, uint player)
        {
            if (RefuseDings || !Columns.TryGetValue(key, out var column) || !column.Alive || InSession(player) == null) return false;
            Dings.Add((key, player));
            return true;
        }

        public void RemoveColumn(long key)
        {
            if (Columns.TryGetValue(key, out var column)) column.Alive = false;
        }

        public int ColumnsFree => Math.Max(0, MostColumns - OtherColumns - AliveColumns.Count);

        /// <summary>The game takes one for good.</summary>
        public void EndColumn(long key, string why)
        {
            var column = Columns[key];
            column.Alive = false;
            column.Gone(why);
        }

        public bool RemovePiece(long key)
        {
            PieceCall();
            PieceRemoves++;
            if (!Pieces.TryGetValue(key, out var piece)) return true;
            if (RefusePieceRemoves) return false;
            piece.Alive = false;
            return true;
        }

        public readonly List<Vec3> FreeSpots = new List<Vec3>();
        public int SpotCalls, SpotsAsked;
        public bool SpotsThrow;
        public List<Vec3> Spots(uint id, int count)
        {
            if (SlowMs > 0) Clock.Advance(SlowMs);
            if (SpotsThrow) throw new InvalidOperationException("no physics here");
            SpotCalls++;
            SpotsAsked = count;
            return FreeSpots.Take(count).ToList();
        }

        public readonly List<Vec3> NearSpots = new List<Vec3>();
        public readonly List<(Vec3 At, int Count)> NearAsked = new List<(Vec3, int)>();
        public List<Vec3> SpotsNear(Vec3 at, int count)
        {
            if (SpotsThrow) throw new InvalidOperationException("no physics here");
            NearAsked.Add((at, count));
            return NearSpots.Take(count).ToList();
        }

        /// <summary>Bodies by player id; a player without one here has none.</summary>
        public readonly Dictionary<uint, BodyColour> Bodies = new Dictionary<uint, BodyColour>();
        public readonly List<(double At, uint Id, Rgb Colour, bool Smooth)> Paints = new List<(double, uint, Rgb, bool)>();
        public bool BodyThrows;
        /// <summary>How many more SetBody calls throw.</summary>
        public int SetBodyFails;
        private int bodies;

        public void NewBody(uint id)
        {
            Bodies[id] = new BodyColour { BodyId = ++bodies, Now = new Rgb(1, 1, 1), Default = new Rgb(1, 1, 1) };
            if (Outfits.TryGetValue(id, out var o))     // the game dresses a new body from the save
            {
                o.Worn = o.Saved;
                o.BodyId = bodies;
            }
        }

        public sealed class TestOutfit { public int BodyId; public bool Worn, Saved, Parachute; }
        /// <summary>Clothes by player id; a player with a body and none here wears nothing.</summary>
        public readonly Dictionary<uint, TestOutfit> Outfits = new Dictionary<uint, TestOutfit>();
        public readonly List<(double At, uint Id)> TakeOffs = new List<(double, uint)>(), GiveBacks = new List<(double, uint)>();
        /// <summary>Outfit() throws.</summary>
        public bool OutfitThrows;
        /// <summary>How many more TakeOffOutfit calls throw, after taking the clothes off.</summary>
        public int TakeOffFails;

        public void Dress(uint id) => Outfits[id] = new TestOutfit { Worn = true, Saved = true };

        public OutfitState? Outfit(uint id)
        {
            if (OutfitThrows) throw new InvalidOperationException("no clothes here");
            if (!Bodies.ContainsKey(id)) return null;
            return Outfits.TryGetValue(id, out var o)
                ? new OutfitState { BodyId = o.BodyId, Wearing = o.Worn, Parachute = o.Parachute }
                : new OutfitState();
        }

        public void TakeOffOutfit(uint id)
        {
            if (Outfits.TryGetValue(id, out var o)) o.Worn = false;
            if (TakeOffFails > 0)
            {
                TakeOffFails--;
                throw new InvalidOperationException("half undressed");
            }
            TakeOffs.Add((Time, id));
        }

        public void GiveBackOutfit(uint id)
        {
            GiveBacks.Add((Time, id));
            if (Bodies.ContainsKey(id) && Outfits.TryGetValue(id, out var o)) o.Worn = o.Saved;
        }

        // player:hide_icon. Every message is noted: "block", "link", "name", "unname", "forget", "putback", "host off", "host on".
        public readonly List<(double At, string What, uint Id, uint Pc, ulong Stamp)> IconSends =
            new List<(double, string, uint, uint, ulong)>();
        /// <summary>False as on a game version without one of the messages.</summary>
        public bool IconsOk = true;
        /// <summary>Every send to one of these PCs throws.</summary>
        public readonly HashSet<uint> IconThrows = new HashSet<uint>();
        /// <summary>How many more LinkIcon calls with a body return false.</summary>
        public int LinkFails;

        private void IconSend(string what, uint id, uint pc = 0, ulong stamp = 0)
        {
            if (IconThrows.Contains(pc)) throw new InvalidOperationException("no line to PC " + pc);
            IconSends.Add((Time, what, id, pc, stamp));
        }

        public bool IconsAvailable(uint id) => IconsOk;
        public List<(uint Id, uint? Pc, bool There)> IconPlayers() =>
            PlayerList.Select(p => (p.Id, p.IsLocal ? null : p.Pc, !Loading.Contains(p.Id))).ToList();
        public ulong NetClock() => 1_000_000 + (ulong)Math.Round(Time * 1000);

        public bool BlockIcon(uint id, uint pc, ulong stamp)
        {
            IconSend("block", id, pc, stamp);
            return true;
        }

        public bool LinkIcon(uint id, uint pc, ulong stamp)
        {
            if (!BodyIds.ContainsKey(id)) return false;
            if (LinkFails > 0)
            {
                LinkFails--;
                return false;
            }
            IconSend("link", id, pc, stamp);
            return true;
        }

        public bool SendName(uint id, uint pc, bool shown)
        {
            IconSend(shown ? "name" : "unname", id, pc);
            return true;
        }

        public void ForgetLink(uint id) => IconSend("forget", id);
        public void PutBackLink(uint id) => IconSend("putback", id);
        public void IconOnHost(uint id, bool visible) => IconSend(visible ? "host on" : "host off", id);

        /// <summary>The stored settings, by &lt;pack&gt;/&lt;id&gt;.</summary>
        public readonly Dictionary<string, string> Settings = new Dictionary<string, string>();
        public string Setting(string pack, string id) => Settings.TryGetValue(pack + "/" + id, out var v) ? v : null;

        public BodyColour? Body(uint id)
        {
            if (BodyThrows) throw new InvalidOperationException("no colours here");
            return Bodies.TryGetValue(id, out var b) ? b : (BodyColour?)null;
        }

        public void SetBody(uint id, Rgb colour, bool smooth)
        {
            if (SetBodyFails > 0)       // after the host's own body changed, as when a listener of the game's throws
            {
                SetBodyFails--;
                if (Bodies.TryGetValue(id, out var half)) { half.Now = colour; Bodies[id] = half; }
                throw new InvalidOperationException("half painted");
            }
            Paints.Add((Time, id, colour, smooth));
            if (!Bodies.TryGetValue(id, out var b)) return;
            b.Now = colour;
            Bodies[id] = b;
        }

        public IHostScope BeginScope(string name)
        {
            var s = new TestScope { Name = name };
            Scopes.Add(s);
            return s;
        }

        // Saved data.
        public readonly Dictionary<uint, Account> Accounts = new Dictionary<uint, Account>();
        public readonly Dictionary<string, TestFile> Files = new Dictionary<string, TestFile>(StringComparer.Ordinal);
        public Account AccountOf(uint id) => Accounts.TryGetValue(id, out var account) ? account : default;
        public string PcKey { get; set; } = "0123456789abcdef|test-pc|tester";

        /// <summary>A world without files, like an arcade mode.</summary>
        public bool NoFiles;

        /// <summary>Changes a file the host makes, before it's first used.</summary>
        public Action<TestFile> NewFile;

        public IWorldFile WorldFile(string name)
        {
            if (NoFiles) return null;
            if (!Files.TryGetValue(name, out var file))
            {
                Files[name] = file = new TestFile();
                NewFile?.Invoke(file);
            }
            return file;
        }

        public bool Logged(string part) => Logs.Any(l => l.Contains(part));
        public int LogCount(string part) => Logs.Count(l => l.Contains(part));
    }

    /// <summary>A world's file in memory.</summary>
    internal sealed class TestFile : IWorldFile
    {
        /// <summary>Every text taken over, in order.</summary>
        public readonly List<string> Saves = new List<string>();
        public bool IsLoaded { get; set; } = true;
        public bool CanSave { get; set; } = true;
        public string Text { get; set; }
        public string Trouble { get; set; }
        /// <summary>So many saves are answered with false.</summary>
        public int Refuse;

        public bool Save(IReadOnlyList<string> pieces)
        {
            if (!CanSave || Refuse-- > 0) return false;
            Saves.Add(Text = string.Concat(pieces));
            return true;
        }

        public bool FlushFails;
        public bool Flush() => CanSave && !FlushFails;

        /// <summary>The world is loaded again: the text is what was taken over, and the last load's trouble is gone.</summary>
        public void Reopen()
        {
            IsLoaded = CanSave = true;
            Trouble = null;
        }
    }

    internal sealed class TestScope : IHostScope
    {
        public string Name;
        public int EndCalls;
        private readonly List<Action> ends = new List<Action>();

        public void OnEnd(Action a) => ends.Add(a);

        public void End()
        {
            EndCalls++;
            for (int i = ends.Count - 1; i >= 0; i--) ends[i]();
            ends.Clear();
        }
    }

    /// <summary>Modules only the tests register.</summary>
    internal sealed class TestModules
    {
        /// <summary>The objects test.spawn made and hasn't removed.</summary>
        public readonly List<int> Spawned = new List<int>();
        private int next;

        public static TestModules Register(ModuleRegistry reg)
        {
            var t = new TestModules();
            var boom = Def("test.boom");
            boom.Functions["go"] = new ModuleFn(c => throw new InvalidOperationException("boom"), ModuleFn.Any);
            var cs = Def("test.cs");
            cs.Needs = SessionNeeds.CustomServers;
            cs.Functions["hello"] = new ModuleFn(c => MoonSharp.Interpreter.DynValue.Nil, ModuleFn.Any);
            var spawn = Def("test.spawn");
            spawn.Functions["spawn"] = new ModuleFn(c =>
            {
                int id = ++t.next;
                t.Spawned.Add(id);
                c.Scope.OnEnd(() => t.Spawned.Remove(id));
                return MoonSharp.Interpreter.DynValue.NewNumber(id);
            }, ModuleFn.Any);
            var client = Def("test.client");
            client.Side = Side.Client;
            client.Functions["hello"] = new ModuleFn(c => MoonSharp.Interpreter.DynValue.Nil, ModuleFn.Any);
            // Calls a script function from C#, as a module with a callback does.
            var call = Def("test.call");
            call.Functions["go"] = new ModuleFn(c => c.Exec.Call(c.Args[0]), ModuleFn.Any);
            foreach (var d in new[] { boom, cs, spawn, client, call }) reg.Register(d);
            return t;
        }

        private static ModuleDef Def(string name) => new ModuleDef { Name = name, Major = 1, Owner = "wobblyscript-tests" };
    }
}
