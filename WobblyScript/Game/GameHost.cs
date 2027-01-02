using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ModdingToolkit;
using UnityEngine;
using WobblyScript.Core;
using LogLevel = WobblyScript.Core.LogLevel;

namespace WobblyScript
{
    /// <summary>The game behind the runtime, through the toolkit.</summary>
    internal sealed class GameHost : IHost
    {
        private readonly WobblyScriptPlugin plugin;
        private readonly IPlayerMover mover;
        private readonly Holding holding;
        private readonly OwnSeats seats;
        private readonly PlaceHolds places;
        private readonly Arrivals arrivals = new Arrivals();
        private readonly ModeHold modeHold;

        public GameHost(WobblyScriptPlugin plugin)
        {
            this.plugin = plugin;
            mover = new OwnMover(plugin, Log);
            holding = new Holding(this);
            Cameras = new CameraSigns(this);
            seats = new OwnSeats(this, plugin, holding.Vehicles);
            places = new PlaceHolds(this);
            Objects = new WorldObjects(Log);
            Pieces = new WorldPieces(Log);
            Columns = new WorldLightColumns(plugin, Log);
            Guarded("hooking the game's save", () => WorldClock.OnSave(Saving), false);
            modeHold = new ModeHold(new ToolkitControl(plugin), Feed, () => RealTime);
            ModGameMode.Changed += Heard;
        }

        /// <summary>The spawned things.</summary>
        internal WorldObjects Objects { get; }
        internal WorldPieces Pieces { get; }
        internal WorldLightColumns Columns { get; }

        public void Log(LogLevel l, string msg)
        {
            var log = plugin.LogSource;
            if (l == LogLevel.Error) log.LogError(msg);
            else if (l == LogLevel.Warning) log.LogWarning(msg);
            else log.LogInfo(msg);
        }

        public double RealTime => Time.unscaledTimeAsDouble;
        public double GameTime => Time.timeAsDouble;
        public bool IsAuthority => Net.IsAuthority;
        public bool CheatsOn => ModCheats.On;
        public SessionKind Session => plugin.Flow.Kind ?? SessionKind.Vanilla;

        public MapKind Map
        {
            get
            {
                switch (ModWorld.Kind)
                {
                    case WorldKind.Island: return MapKind.Island;
                    case WorldKind.Space: return MapKind.Space;
                    case WorldKind.ArcadeLobby: return MapKind.ArcadeLobby;
                    case WorldKind.Arcade: return MapKind.Arcade;
                    case WorldKind.Empty: return MapKind.Empty;
                    default: return MapKind.Other;
                }
            }
        }

        public IReadOnlyList<PlayerInfo> Players()
        {
            var list = new List<PlayerInfo>();
            foreach (var p in Net.Players)
                if (p.IsValid && arrivals.Has(p.NetworkId)) list.Add(Info(p));
            return list;
        }

        public PlayerInfo? PlayerById(uint id) => arrivals.Has(id) ? InSession(id) : null;

        public PlayerInfo? InSession(uint id)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid ? Info(p) : (PlayerInfo?)null;
        }

        public void LookForArrivals()
        {
            var all = new List<ArrivalLook>();
            var others = new HashSet<uint>();
            foreach (var p in Net.Players)
            {
                if (!p.IsValid) continue;
                var look = new ArrivalLook
                {
                    Id = p.NetworkId, IsPrimary = p.IsPrimary, IsLocal = p.IsLocal, HasBody = Look(p.NetworkId).HasValue,
                };
                ReadInput(p, ref look);
                all.Add(look);
                if (!p.IsPrimary) others.Add(look.Id);
            }
            foreach (var id in bodyNotes.Keys.Where(id => all.All(p => p.Id != id)).ToList())
                bodyNotes.Remove(id);
            foreach (var (id, after, by) in arrivals.Look(all, RealTime))
                if (others.Contains(id))
                    Log(LogLevel.Info, "player " + id + " appeared " + after.ToString("0.0", CultureInfo.InvariantCulture) +
                        " s after joining (" + by + ")");
        }

        private bool inputWarned;

        private void ReadInput(ModPlayer p, ref ArrivalLook look)
        {
            try { look.InputAt = Bodies.InputAt(p); }
            catch (Exception e)
            {
                look.InputUnknown = true;
                if (inputWarned) return;
                inputWarned = true;
                Log(LogLevel.Warning, "a player counts as there as soon as they have a body: reading their input failed: " +
                    e.GetType().Name + ": " + e.Message);
            }
        }

        /// <summary>For a new world: everyone is judged again.</summary>
        public void ForgetArrivals()
        {
            arrivals.Clear();
            bodyNotes.Clear();
        }

        public ScriptPosition? Feet(uint id) => Bodies.Feet(Net.PlayerById(id));

        public bool HasPermission(uint id, string capability)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid && ModPermissions.Can(p, capability).State == ModPermissionState.Yes;
        }

        private static PlayerInfo Info(ModPlayer p)
        {
            var info = new PlayerInfo
            {
                Id = p.NetworkId, Name = p.Name, IsLocal = p.IsLocal, IsPrimary = p.IsPrimary,
                Pc = p.IsLocal ? (uint?)null : p.ConnectionId,
            };
            var position = p.Position;
            if (position.HasValue)
            {
                info.HasPosition = true;
                info.X = position.Value.x;
                info.Y = position.Value.y;
                info.Z = position.Value.z;
            }
            return info;
        }

        public bool? State(uint id, PlayerState what)
        {
            var p = Net.PlayerById(id);
            if (p == null || !p.IsValid) return null;
            switch (what)
            {
                case PlayerState.Dead: return p.IsDead;
                case PlayerState.KnockedOut: return p.IsKnockedOut;
                case PlayerState.Seated: return p.IsSeated;
                default: return p.InWater;
            }
        }

        public void Teleport(uint id, float x, float y, float z, float? yaw, Action<string> done)
        {
            var p = Net.PlayerById(id);
            if (p == null)
            {
                done(ModMoveStatus.TargetLeft.ToString());
                return;
            }
            mover.Teleport(p, new Vector3(x, y, z), yaw, done);
        }

        private bool bodyIdWarned;

        public int? BodyId(uint id)
        {
            try { return Bodies.Id(Net.PlayerById(id)); }
            catch (Exception e)
            {
                if (!bodyIdWarned)
                {
                    bodyIdWarned = true;
                    Log(LogLevel.Warning, "player_respawned is off: reading a player's body failed: " + e.GetType().Name + ": " + e.Message);
                }
                return null;
            }
        }

        private readonly Dictionary<uint, Bodies.Note> bodyNotes = new Dictionary<uint, Bodies.Note>();
        private bool deathWarned;

        public bool LastBodyDied(uint id)
        {
            try
            {
                bodyNotes.TryGetValue(id, out var note);
                try { return Bodies.LastDied(Net.PlayerById(id), ref note); }
                finally { if (note != null) bodyNotes[id] = note; }
            }
            catch (Exception e)
            {
                if (!deathWarned)
                {
                    deathWarned = true;
                    Log(LogLevel.Warning, "a death without a delay isn't noticed: reading a player's body failed: " +
                        e.GetType().Name + ": " + e.Message);
                }
                return false;
            }
        }

        public bool PrefabKnown(string prefab) => ModWorldObjects.IsKnown(prefab);
        public bool ObjectsAvailable => ModWorldObjects.Available;
        public long SpawnObject(SpawnRow row, float x, float y, float z, float yaw, bool fixedInPlace, Action<string> done) =>
            Objects.Spawn(row, x, y, z, yaw, fixedInPlace, done);
        public bool ShowNumber(long key, sbyte number) => Objects.ShowNumber(key, number);
        public Vec3? ObjectPosition(long key) => Objects.Position(key);
        public float? ObjectYaw(long key) => Objects.Yaw(key);
        public bool ObjectHeld(long key, out uint? by) => Objects.Held(key, out by);
        public string MoveObject(long key, float x, float y, float z, float? yaw) => Objects.Move(key, x, y, z, yaw);
        public string FixObject(long key, bool fix) => Objects.Fix(key, fix);
        public bool RemoveObject(long key) => Objects.Remove(key);
        public long SpawnPiece(SpawnRow row, PieceAt at, Rgb? color, Action<string> done) => Pieces.Spawn(row, at, color, done);
        public bool MovePiece(long key, PieceAt at) => Pieces.Move(key, at);
        public bool PaintPiece(long key, Rgb color) => Pieces.Paint(key, color);
        public bool HasPiece(long key) => Pieces.Has(key);
        public bool RemovePiece(long key) => Pieces.Remove(key);
        public long AddColumn(Vec3 at, ColumnLook look, Action<string> gone, out string why) => Columns.Add(at, look, gone, out why);
        public bool SetColumnLook(long key, uint? player, ColumnLook? look) => Columns.SetLook(key, player, look);
        public bool DingColumn(long key, uint player) => Columns.Ding(key, player);
        public void RemoveColumn(long key) => Columns.Remove(key);
        public int ColumnsFree => Columns.Free;

        public string KeysOff(uint id) => holding.KeysOff(id);
        public string Stand(uint id, float? yaw) => holding.Stand(id, yaw);
        public void LetGo(uint id) => holding.LetGo(id);
        public HoldLook? Look(uint id) => holding.Look(id);

        internal CameraSigns Cameras { get; }
        public void SetView(uint id, View? view, Action<string> done) => Cameras.SetView(id, view, done);
        public bool HasView(uint id) => Cameras.HasView(id);

        // Vehicles.

        public long KeepPlace(float x, float y, float z) => places.Keep(new Vector3(x, y, z));
        public bool? PlaceReady(long place) => places.Ready(place);
        public void LeavePlace(long place) => places.Leave(place);
        public float? GroundAt(float x, float y, float z) => places.GroundAt(new Vector3(x, y, z));

        public string FindGround(float x, float y, float z, out float height)
        {
            float found = 0f;
            var why = Guarded("finding the ground", () => Ground.Find(new Vector3(x, y, z), Objects.Arrivals(), out found), "unavailable");
            height = found;
            return why;
        }

        public long? Drives(uint id)
        {
            var vehicle = holding.Vehicles.Driven(id);
            long key = vehicle ? Objects.KeyOf(vehicle) : 0;
            return key == 0 ? (long?)null : key;
        }

        public string Prepare(long key)
        {
            var vehicle = Objects.GameObjectOf(key);
            return vehicle ? holding.Vehicles.Prepare(vehicle, key) : "gone";
        }

        public bool InTheAir(long key)
        {
            var vehicle = Objects.GameObjectOf(key);
            return vehicle && holding.Vehicles.InTheAir(vehicle);
        }

        public void Seat(uint id, long? from, long key, Action<string> done)
        {
            var p = Net.PlayerById(id);
            var to = Objects.GameObjectOf(key);
            var old = from.HasValue ? Objects.GameObjectOf(from.Value) : null;
            if (p == null || !p.IsValid) done("player left");
            else if (!to) done("gone");
            else if (old) seats.Swap(old, to, done);
            else seats.Enter(p, to, done);
        }

        public bool FitsHere(long from, long to, Vec3? place)
        {
            var old = Objects.GameObjectOf(from);
            var was = Objects.RowOf(from);
            var next = Objects.RowOf(to);
            return old && was.HasValue && next.HasValue &&
                Guarded("looking whether a vehicle can change here", () => Fits(old, was.Value, next.Value, place), false);
        }

        // Where the new kind can be, by where the old vehicle is now.
        private static bool Fits(GameObject old, SpawnRow was, SpawnRow next, Vec3? place)
        {
            const float high = 10f;
            bool air = next.Group == "air vehicles", flying = false, here;
            if (VehicleRoom.InWater(old))
                here = next.Group == "sea vehicles" || next.Id == "sea_plane" || next.Id == "hover_craft" ||
                    next.Id == "flying_car" || next.Id == "hamster_ball";
            else
            {
                if (was.Group == "air vehicles")
                {
                    var own = new HashSet<int>();
                    VehicleRoom.Ids(old, own);
                    flying = VehicleRoom.HighUp(old.transform.position, high, own);
                }
                here = flying ? air || next.Id == "flying_car" : next.Group != "sea vehicles";
            }
            // From land or water up into the air: where the place is, if that is high.
            if (here && air && !flying && place.HasValue)
                here = !VehicleRoom.HighUp(new Vector3(place.Value.X, place.Value.Y, place.Value.Z), high, null);
            return here;
        }

        public string Change(uint id, long from, long to, Vec3? place, float yaw, bool room, Action<string> done)
        {
            var p = Net.PlayerById(id);
            var old = Objects.GameObjectOf(from);
            var next = Objects.GameObjectOf(to);
            var since = holding.Vehicles.Since(to);
            var at = place.HasValue ? new Vector3(place.Value.X, place.Value.Y, place.Value.Z) : (Vector3?)null;
            string how = null;
            var why = p == null || !p.IsValid || !old ? "not driving"
                : !next ? "gone"
                : seats.Change(p, old, next, to, at, yaw, room, done, out how);
            // Asked again every 0.1 s: said once until the reason changes.
            if (why == null || holding.Vehicles.News(to, why))
                Log(LogLevel.Info, "drive: P" + id + " from " + Objects.RowOf(from)?.Id + " to " + Objects.RowOf(to)?.Id +
                    (why == null ? " " + how : ": " + why) +
                    (since.HasValue ? ", after " + (RealTime - since.Value).ToString("0.0", CultureInfo.InvariantCulture) + " s" : ""));
            return why;
        }

        public bool LooksAhead(long key)
        {
            var vehicle = Objects.GameObjectOf(key);
            return !vehicle || holding.Vehicles.LooksAhead(vehicle);
        }

        public void Free(long key, bool fly) => holding.Vehicles.Free(key, fly);
        public string HoldVehicle(uint id) => holding.Vehicles.Hold(id);
        public bool VehicleHeld(uint id) => holding.Vehicles.IsHeld(id);

        /// <summary>Called once a frame.</summary>
        public void PumpVehicles()
        {
            places.Pump();
            seats.Tick();
            holding.Vehicles.Pump();
        }

        /// <summary>The world is going.</summary>
        public void ClearVehicles()
        {
            places.Clear();
            seats.Clear();
            holding.Vehicles.Clear();
        }

        /// <summary>With the plugin.</summary>
        public void Destroy()
        {
            ModGameMode.Changed -= Heard;
            modeHold.Want(null, null);
            places.Clear();
            holding.Destroy();
        }

        // Game calls that a version may lack, each logged once when it throws.
        private readonly HashSet<string> gameFailed = new HashSet<string>(StringComparer.Ordinal);

        internal T Guarded<T>(string what, Func<T> call, T otherwise)
        {
            try { return call(); }
            catch (Exception e)
            {
                if (gameFailed.Add(what)) Log(LogLevel.Warning, what + " failed: " + e.GetType().Name + ": " + e.Message);
                return otherwise;
            }
        }

        internal void Guarded(string what, Action call) => Guarded(what, () =>
        {
            call();
            return true;
        }, false);

        // The clock and the weather: WorldClock's calls.
        public double? Hour() => Guarded("reading the hour", WorldClock.Hour, null);
        public bool SetHour(double hour, bool newDay = true) => Guarded("setting the hour", () => WorldClock.SetHour(hour, newDay), false);
        public int? Day() => Guarded("reading the day", WorldClock.Day, null);
        public IReadOnlyList<string> Weathers() => Guarded("reading the weathers", WorldClock.Weathers, Array.Empty<string>());
        public int Weather() => Guarded("reading the weather", WorldClock.Weather, -1);
        public bool SetWeather(int index) => Guarded("setting the weather", () => WorldClock.SetWeather(index), false);
        public bool SetTraffic(bool on) => Guarded("setting the traffic", () => Traffic.Set(on), false);
        public event Action BeforeSave;
        public void SetSaved(double? hour, int? weather) =>
            Guarded("saving the hour and weather", () => WorldClock.SetSaved(hour, weather), false);

        // Inside the game's SaveAll: nothing may be thrown into it.
        private void Saving() => Guarded("before the game's save", () =>
        {
            BeforeSave?.Invoke();
            return true;
        }, false);

        public void Respawn(uint id, Vec3? at, float? yaw, Action<string> done)
        {
            var p = Net.PlayerById(id);
            if (p == null)
            {
                done(ModMoveStatus.TargetLeft.ToString());
                return;
            }
            Action<ModMoveResult> answer = r => done(r.Status == ModMoveStatus.Done ? null : r.Status.ToString());
            if (!at.HasValue) p.Respawn(plugin, answer);
            else p.Respawn(plugin, new Vector3(at.Value.X, at.Value.Y, at.Value.Z),
                yaw.HasValue ? Quaternion.Euler(0f, yaw.Value, 0f) : (Quaternion?)null, answer);
        }

        public bool Shake(uint id, float seconds, float strength)
        {
            var p = Net.PlayerById(id);
            return p != null && p.IsValid && p.ShakeCamera(seconds, strength);
        }

        public List<Vec3> Spots(uint id, int count)
        {
            var p = Net.PlayerById(id);
            var position = p != null && p.IsValid ? p.Position : null;
            return position.HasValue ? OpenSpots.Find(position.Value, count) : new List<Vec3>();
        }

        // Find wants the middle of a body, and this is the floor.
        public List<Vec3> SpotsNear(Vec3 at, int count) => OpenSpots.Find(new Vector3(at.X, at.Y + 1f, at.Z), count);

        public BodyColour? Body(uint id) => Bodies.Get(Net.PlayerById(id));

        public void SetBody(uint id, Rgb colour, bool smooth) => Bodies.Set(Net.PlayerById(id), colour, smooth);

        public OutfitState? Outfit(uint id) => Clothes.Get(Net.PlayerById(id));
        public void TakeOffOutfit(uint id) => Clothes.TakeOff(Net.PlayerById(id));
        public void GiveBackOutfit(uint id) => Clothes.GiveBack(Net.PlayerById(id));

        public bool IconsAvailable(uint id) => PlayerIcons.Available(Net.PlayerById(id));
        public List<(uint Id, uint? Pc, bool There)> IconPlayers() => PlayerIcons.Players(arrivals);
        public ulong NetClock() => PlayerIcons.Clock();
        public bool BlockIcon(uint id, uint pc, ulong stamp) => PlayerIcons.Block(Net.PlayerById(id), pc, stamp);
        public bool LinkIcon(uint id, uint pc, ulong stamp) => PlayerIcons.Link(Net.PlayerById(id), pc, stamp);
        public bool SendName(uint id, uint pc, bool shown) => PlayerIcons.SendName(Net.PlayerById(id), pc, shown);
        public void ForgetLink(uint id) => PlayerIcons.Forget(Net.PlayerById(id));
        public void PutBackLink(uint id) => PlayerIcons.PutBack(Net.PlayerById(id));
        public void IconOnHost(uint id, bool visible) => PlayerIcons.OnHost(Net.PlayerById(id), visible);

        public string Banner(uint? target, string text) =>
            (target.HasValue ? ModNotify.Banner(plugin, Net.PlayerById(target.Value), text) : ModNotify.BannerToAll(plugin, text)).ToString();

        public string HudReach(uint id) => ModHud.CanShow(Net.PlayerById(id)).ToString();

        public string Hud(uint id, string text, string details, double? left, double? passed)
        {
            var player = Net.PlayerById(id);
            return (text == null
                ? ModHud.Clear(plugin, player)
                : ModHud.Show(plugin, player, new ModHudCard
                {
                    Text = text, Details = details, SecondsLeft = (float?)left, SecondsPassed = (float?)passed,
                })).ToString();
        }

        public void Feed(string text)
        {
            if (waiting.Count < MaxWaitingFeed) waiting.Enqueue(text);
            FlushFeed();
        }

        // Packs can start before the host's player is there: the lines wait for it.
        private const int MaxWaitingFeed = 16;
        private readonly Queue<string> waiting = new Queue<string>();

        public void FlushFeed()
        {
            if (waiting.Count == 0) return;
            var local = Net.LocalPlayers;
            if (local.Count == 0) return;
            while (waiting.Count > 0) ModNotify.Show(plugin, local[0], ModNotifyPlace.Feed, waiting.Dequeue());
        }

        public void DropFeed() => waiting.Clear();

        public string Setting(string pack, string id)
        {
            var setting = plugin.Registry.Get(pack)?.Manifest?.Settings.Find(s => s.Id == id);
            if (setting == null) return null;
            return setting.Number ? plugin.Number(pack, setting).Value.ToString(CultureInfo.InvariantCulture) : plugin.Setting(pack, setting).Value;
        }

        public IHostScope BeginScope(string name) => new HostScope(ModScope.Begin(plugin, "pack " + name));

        // Saved data.
        private string pcKey;

        public IWorldFile WorldFile(string name) =>
            ModWorld.IsFreeRoam && Net.IsAuthority ? new WorldFile(plugin, name) : null;

        public Account AccountOf(uint id)
        {
            var p = Net.PlayerById(id);
            if (p == null) return default;
            var kind = p.Platform == ModPlatform.Steam ? "steam" : p.Platform == ModPlatform.Epic ? "epic" : null;
            return new Account
            {
                Kind = kind, Key = kind == null ? null : p.PlatformId.ToLowerInvariant(),
                Seat = p.LocalPlayerId, Connection = p.ConnectionId, Local = p.IsLocal,
            };
        }

        public string PcKey
        {
            get
            {
                if (pcKey != null) return pcKey;
                var id = plugin.Config.Bind("Host", "PcId", "", "A random id that tells this PC apart for scripts' saved data");
                if (id.Value.Length == 0) id.Value = Guid.NewGuid().ToString("N");
                // All three: players share config files, and names alone could be guessed from the hash.
                return pcKey = (id.Value + "|" + Environment.MachineName + "|" + Environment.UserName).ToLowerInvariant();
            }
        }

        // The console call of each player's last cmd: the command answers after it has run.
        private readonly Dictionary<uint, ConsoleCall> asked = new Dictionary<uint, ConsoleCall>();

        public void Asked(uint player, ConsoleCall call) => asked[player] = call;

        public void Answer(uint player, string text, bool error)
        {
            if (!asked.TryGetValue(player, out var call)) return;
            if (error) call.Error(text);
            else call.Reply(text);
        }

        public void Control(ModeDecl mode, string pack) => modeHold.Want(mode, pack);

        private void Heard() => modeHold.Heard();

        public void ModeChanged(string key)
        {
            if (plugin.World.CanEdit && plugin.ModeSetting.Value != key) plugin.SetModeSetting(key);
        }

        private sealed class HostScope : IHostScope
        {
            private readonly ModScope scope;
            public HostScope(ModScope scope) { this.scope = scope; }
            public void OnEnd(Action a) => scope.OnEnd(a);
            public void End() => scope.End();
        }
    }
}
