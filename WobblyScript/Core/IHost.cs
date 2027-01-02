using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WobblyScript.Core
{
    internal enum LogLevel { Info, Warning, Error }

    /// <summary>Vanilla is the game's own Host button and online clients: no packs run there.</summary>
    internal enum SessionKind { Offline, CustomGame, CustomServers, Vanilla }

    internal struct PlayerInfo
    {
        /// <summary>The NetworkId. The game counts from 0, so 0 is a player: never use it for "nobody".</summary>
        public uint Id;
        public string Name;
        public bool IsLocal;
        /// <summary>The first player on this PC, never a joined one (the toolkit's <c>ModPlayer.IsPrimary</c>).</summary>
        public bool IsPrimary;
        /// <summary>The PC of a joined player, the same for everyone who plays there; null for this PC, or when it isn't known.</summary>
        public uint? Pc;
        public bool HasPosition;
        public float X, Y, Z;
    }

    /// <summary>The state reads of a player, <c>p.is_dead</c> and its neighbours.</summary>
    internal enum PlayerState { Dead, KnockedOut, Seated, InWater }

    internal struct Vec3
    {
        public float X, Y, Z;
    }

    /// <summary>A camera that a script gave a player: one fixed at a place, or the normal one following <see cref="Other"/>.</summary>
    internal struct View
    {
        /// <summary>Where a fixed camera stands, and the point it looks at.</summary>
        public Vec3 From, At;
        public uint? Other;

        /// <summary>The two places of a fixed camera, to 1 cm.</summary>
        public string Key => string.Join(" ", new[] { From.X, From.Y, From.Z, At.X, At.Y, At.Z }
            .Select(v => Math.Round(v * 100.0).ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>One thing a pack can spawn: our id, "prop" or "vehicle", the Sandbox group, the game's prefab and name.</summary>
    internal struct SpawnRow
    {
        public const string PropKind = "prop", VehicleKind = "vehicle", BoardKind = "board";

        public string Id, Kind, Group, Label, Prefab;
    }

    internal struct Rgb
    {
        public float R, G, B;
        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }
    }

    internal struct BodyColour
    {
        /// <summary>Changes when the player gets a new body.</summary>
        public int BodyId;
        public Rgb Now;
        public Rgb Default;
    }

    internal struct OutfitState
    {
        /// <summary>Changes when the player gets a new body.</summary>
        public int BodyId;
        public bool Wearing;
        /// <summary>A parachute is on: taking it off in the air would drop the player.</summary>
        public bool Parachute;
    }

    /// <summary>A PC that is neither the host's nor the hidden player's own.</summary>
    internal struct IconViewer
    {
        public uint Pc;
        /// <summary>The lowest player id on that PC: PC numbers are used again.</summary>
        public uint FirstPlayer;
        /// <summary>One of that PC's players has appeared in the world.</summary>
        public bool There;
    }

    /// <summary>How somebody who may be held looks right now.</summary>
    internal struct HoldLook
    {
        public bool Seated, Lying, KeysOn;
        public HoldLook(bool seated, bool lying, bool keysOn) { Seated = seated; Lying = lying; KeysOn = keysOn; }
    }

    /// <summary>Which of the game's maps is loaded; Other is one this version doesn't know.</summary>
    internal enum MapKind { Island, Space, ArcadeLobby, Arcade, Empty, Other }

    /// <summary>What one of the game's light columns shows.</summary>
    internal enum ColumnLook { Hidden, Green, Yellow, Red, Finish }

    /// <summary>What the runtime needs from the game.</summary>
    internal interface IHost
    {
        void Log(LogLevel l, string msg);
        double RealTime { get; }
        double GameTime { get; }
        bool IsAuthority { get; }
        /// <summary>Whether cheats are on in the loaded world.</summary>
        bool CheatsOn { get; }
        SessionKind Session { get; }
        MapKind Map { get; }
        /// <summary>Finds who has appeared in the world since the last look. <see cref="Players"/> and
        /// <see cref="PlayerById"/> know a player only from the look that found them there.</summary>
        void LookForArrivals();
        /// <summary>Who is in the world: somebody still loading isn't.</summary>
        IReadOnlyList<PlayerInfo> Players();
        /// <summary>Null also for somebody who is still loading.</summary>
        PlayerInfo? PlayerById(uint id);
        /// <summary>Also somebody who is still loading: another mod can name them before they appear.</summary>
        PlayerInfo? InSession(uint id);
        /// <summary>The middle of the player's feet and the way they face; null without a body. Throws when the game version can't be read.</summary>
        ScriptPosition? Feet(uint id);
        /// <summary>Whether this player definitely has the capability.</summary>
        bool HasPermission(uint id, string capability);
        /// <summary>A banner to one player, or to everyone when the target is null.</summary>
        /// <returns>The ModSendResult name.</returns>
        string Banner(uint? target, string text);
        /// <summary>Whether this player's PC can show the toolkit's display.</summary>
        /// <returns>The ModHudReach name: "Yes", "NotYet" or "No".</returns>
        string HudReach(uint id);
        /// <summary>The card on a player's display, with a clock that counts by itself from these seconds: down from
        /// <paramref name="left"/> or up from <paramref name="passed"/>. A null text takes the card away.</summary>
        /// <returns>The ModSendResult name.</returns>
        string Hud(uint id, string text, string details, double? left, double? passed);
        void Feed(string text);
        /// <returns>null when the game can't say or the player left.</returns>
        bool? State(uint id, PlayerState what);
        /// <summary>Feet position and yaw in degrees. <paramref name="done"/> runs once, maybe before this returns: with null on arrival, else the toolkit's status name.</summary>
        void Teleport(uint id, float x, float y, float z, float? yaw, Action<string> done);
        /// <returns>Up to <paramref name="count"/> free places near the player, none when there's no room.</returns>
        List<Vec3> Spots(uint id, int count);
        /// <returns>Up to <paramref name="count"/> free places around this place on the floor, none when there's no room.</returns>
        List<Vec3> SpotsNear(Vec3 at, int count);
        /// <returns>null without a body. Throws when the game version can't be read.</returns>
        BodyColour? Body(uint id);
        void SetBody(uint id, Rgb colour, bool smooth);
        /// <returns>null without a body. Throws when the game version can't be read.</returns>
        OutfitState? Outfit(uint id);
        /// <summary>Takes off every piece on the host's copy of the body; the game tells the others.</summary>
        void TakeOffOutfit(uint id);
        /// <summary>Loads the player's saved outfit onto the body, as the game does at a spawn. Nothing without a body.</summary>
        void GiveBackOutfit(uint id);
        /// <summary>Whether this game version has both messages behind <c>player:hide_icon</c>.</summary>
        bool IconsAvailable(uint id);
        /// <summary>Everybody in the session: the id, the number of a joined player's PC (null for the host's), and whether they
        /// have appeared in the world.</summary>
        List<(uint Id, uint? Pc, bool There)> IconPlayers();
        /// <summary>The session clock in milliseconds.</summary>
        ulong NetClock();
        /// <summary>Tells one PC that the player has no character, as of <paramref name="stamp"/>.</summary>
        bool BlockIcon(uint id, uint pc, ulong stamp);
        /// <summary>Tells one PC the player's character. False without a body.</summary>
        bool LinkIcon(uint id, uint pc, ulong stamp);
        /// <summary>The player's name, or an empty one, to one PC.</summary>
        bool SendName(uint id, uint pc, bool shown);
        /// <summary>Takes the spawned message out of what joiners get.</summary>
        void ForgetLink(uint id);
        void PutBackLink(uint id);
        /// <summary>The same on the host's own screen, for its other players.</summary>
        void IconOnHost(uint id, bool visible);
        /// <summary>Whether this game version has the prefab (32 hex digits). False before a world is up.</summary>
        bool PrefabKnown(string prefab);
        /// <summary>False when the toolkit's world objects are off on this game version.</summary>
        bool ObjectsAvailable { get; }
        /// <summary>Starts a spawn; the key (over 0) names the object from now on. <paramref name="done"/> runs once, maybe
        /// before this returns: null when it's put down (loose unless <paramref name="fixedInPlace"/>), else "blocked",
        /// "loading" (that part of the map is on its way) or "failed", and then the object is already gone.</summary>
        long SpawnObject(SpawnRow row, float x, float y, float z, float yaw, bool fixedInPlace, Action<string> done);
        /// <summary>The game's own traffic off (no new cars, and those without a player in them go) or back as it was.
        /// False: this map has no traffic, or the game couldn't.</summary>
        bool SetTraffic(bool on);
        /// <summary>Puts a number on a board. False while it can't take one yet.</summary>
        bool ShowNumber(long key, sbyte number);
        /// <returns>null when the object is gone.</returns>
        Vec3? ObjectPosition(long key);
        float? ObjectYaw(long key);
        /// <summary>Whether somebody holds it, and the first of them; null for a hold that isn't a player's hands.</summary>
        bool ObjectHeld(long key, out uint? by);
        /// <returns>null, or "busy", "blocked", "failed", "gone".</returns>
        string MoveObject(long key, float x, float y, float z, float? yaw);
        /// <summary>Fixes a prop in place or lets it loose.</summary>
        /// <returns>null, or "busy", "failed", "gone".</returns>
        string FixObject(long key, bool fix);
        /// <returns>True when it's gone now (or was). False: not yet, ask again (a vehicle in use, or the frame it appeared).</returns>
        bool RemoveObject(long key);
        // Pieces: props without collision, under their own keys.
        /// <summary>Starts a spawn; the key (over 0) names the piece from now on. <paramref name="done"/> runs once, maybe
        /// before this returns: null when it stands, else "loading" or "failed", and then the piece is already gone.</summary>
        long SpawnPiece(SpawnRow row, PieceAt at, Rgb? color, Action<string> done);
        /// <returns>False when it's gone or the game refused.</returns>
        bool MovePiece(long key, PieceAt at);
        /// <returns>False when it takes no colour, or is gone.</returns>
        bool PaintPiece(long key, Rgb color);
        bool HasPiece(long key);
        /// <returns>False: not yet, ask again (the frame it appeared).</returns>
        bool RemovePiece(long key);
        // Light columns: the toolkit's race markers, under their own keys.
        /// <returns>The key (over 0), or 0 when refused, with the toolkit's result name in <paramref name="why"/>.
        /// <paramref name="gone"/> runs only when it ended by itself, with the reason's name; never inside this call.</returns>
        long AddColumn(Vec3 at, ColumnLook look, Action<string> gone, out string why);
        /// <summary>For everybody without a look of their own (<paramref name="player"/> null), or for one player; a null
        /// look gives that player everybody's again.</summary>
        /// <returns>False when it's gone or the player left.</returns>
        bool SetColumnLook(long key, uint? player, ColumnLook? look);
        /// <summary>That player alone hears the game's checkpoint sound, sent from the column.</summary>
        /// <returns>False when it couldn't be sent: the column is gone or still being made, the player left, or the
        /// toolkit or the game doesn't have what it takes.</returns>
        bool DingColumn(long key, uint player);
        void RemoveColumn(long key);
        /// <summary>How many more there can be now, all mods together; never below 0.</summary>
        int ColumnsFree { get; }
        /// <summary>The body's identity, changing with every new body; null without one or when it can't be read.</summary>
        int? BodyId(uint id);
        /// <summary>Whether the body they had at the last call is gone and had died. Takes note of the one they have now;
        /// without one the note stays. Only PlayerDiff calls this, once a look.</summary>
        bool LastBodyDied(uint id);
        /// <summary>done as in Teleport. Null place: the game's own spot, and then yaw isn't used.</summary>
        void Respawn(uint id, Vec3? at, float? yaw, Action<string> done);
        /// <returns>False when the game couldn't shake the camera.</returns>
        bool Shake(uint id, float seconds, float strength);
        /// <summary>0 up to 24; null where there's no clock.</summary>
        double? Hour();
        /// <summary>Without <paramref name="newDay"/> the change starts no day, also where it goes past midnight: what is put
        /// back was already there.</summary>
        /// <returns>False when the game couldn't set it.</returns>
        bool SetHour(double hour, bool newDay = true);
        /// <summary>The game's day number, which goes up at every new day; null where there's no clock.</summary>
        int? Day();
        /// <summary>The game's weathers in its order, as ids (<see cref="WorldChanges.Ids"/>); empty where there are none.</summary>
        IReadOnlyList<string> Weathers();
        /// <summary>Index into <see cref="Weathers"/>, or -1.</summary>
        int Weather();
        /// <returns>False when the game couldn't set it.</returns>
        bool SetWeather(int index);
        /// <summary>The game is about to save the world: the time for <see cref="SetSaved"/>.</summary>
        event Action BeforeSave;
        /// <summary>The hour and the weather that the save gets instead of the current ones; null leaves one.</summary>
        void SetSaved(double? hour, int? weather);
        /// <returns>What this PC has stored for a pack's setting, unchecked; null when nothing.</returns>
        string Setting(string pack, string id);
        IHostScope BeginScope(string name);
        /// <summary>The active mode after a switch or a fault; "none" for none.</summary>
        void ModeChanged(string key);
        /// <summary>Which mode has control; null: free roam. Called every update, so the same mode again does nothing.</summary>
        void Control(ModeDecl mode, string pack);

        /// <summary>What a pack's command answered, for the player who typed it; <c>error</c> for a refusal.</summary>
        void Answer(uint player, string text, bool error);

        /// <summary>Takes the player's keys away on their PC and here. Not while seated.</summary>
        /// <returns>null, or "seated", "no character", "unavailable".</returns>
        string KeysOff(uint id);
        /// <summary>On their feet, locked against falling over, facing this way (null: as they are).</summary>
        /// <returns>null, or a word as <see cref="KeysOff"/>'s; "unavailable" also when they stand but can't be locked.</returns>
        string Stand(uint id, float? yaw);
        /// <summary>Gives back keys, lock and a held vehicle. Nothing when we hold nothing; safe while they're seated or gone.</summary>
        void LetGo(uint id);
        /// <returns>null without a body.</returns>
        HoldLook? Look(uint id);

        /// <summary>The player's camera; null: their own again. <paramref name="done"/> gets why when the view can't be shown,
        /// maybe before this returns and maybe much later, and is otherwise not needed.</summary>
        void SetView(uint id, View? view, Action<string> done);
        /// <returns>False when the game no longer shows what <see cref="SetView"/> set.</returns>
        bool HasView(uint id);
        // Vehicles.
        /// <summary>Keeps the map loaded at a place, for a vehicle that is to appear there. The number is for the two below, over 0.</summary>
        long KeepPlace(float x, float y, float z);
        /// <returns>true: loaded; false: not yet; null: it doesn't load.</returns>
        bool? PlaceReady(long place);
        /// <summary>No longer needed; the host lets it go 3 s later. 0 and unknown numbers do nothing.</summary>
        void LeavePlace(long place);
        /// <summary>The height of the ground at or just under a point, without players and vehicles; null where there is none.</summary>
        float? GroundAt(float x, float y, float z);
        /// <summary>The ground at a point, for <c>world.ground</c>, as <c>GroundSearch</c> picks it. Players, vehicles, loose
        /// things and things from <c>world.spawn</c> are looked through.</summary>
        /// <returns>null, "no ground", "water", "loading", or "unavailable".</returns>
        string FindGround(float x, float y, float z, out float height);
        /// <summary>The key of the spawned vehicle this player drives; null when they drive none of ours.</summary>
        long? Drives(uint id);
        /// <summary>A vehicle that has just arrived: held still by us and made indestructible.</summary>
        /// <returns>null, "gone", or "not a vehicle".</returns>
        string Prepare(long key);
        /// <summary>Turns a vehicle we hold, on the spot.</summary>
        void Turn(long key, float yaw);
        /// <summary>A plane more than 10 m over the ground.</summary>
        bool InTheAir(long key);
        /// <summary>Puts them at the wheel. With <paramref name="from"/>, everybody in it changes over in this frame.</summary>
        /// <remarks>done once: null when the host sees them drive, else "seat taken", "gone", "dead", "no character",
        /// "player left", "failed".</remarks>
        void Seat(uint id, long? from, long key, Action<string> done);
        /// <summary>Whether a vehicle of the new one's kind can be where the old one is now; if not, it goes to
        /// <paramref name="place"/> (null: none was given).</summary>
        bool FitsHere(long from, SpawnRow next, Vec3? place);
        /// <summary>The driver of <paramref name="from"/> and everybody in it go over to <paramref name="to"/> in this frame, with the
        /// speed they have. A null <paramref name="place"/> means where the old one is, and then <paramref name="yaw"/> isn't used.
        /// <paramref name="room"/> asks for 0.3 m of air to other vehicles and players.</summary>
        /// <returns>null: changed, and <paramref name="done"/> comes as with <see cref="Seat"/>. Else "not here", "no room",
        /// "gone" or "not driving", and nothing was changed. A vehicle changed over is let go of, except a plane in the air.</returns>
        string Change(uint id, long from, long to, Vec3? place, float yaw, bool room, Action<string> done);
        /// <summary>Whether the pilot's camera looks where the plane points; true for anything that isn't a plane.</summary>
        bool LooksAhead(long key);
        /// <summary>Ends our hold from Prepare; <paramref name="fly"/>: off at 50 m/s.</summary>
        void Free(long key, bool fly);
        /// <summary>Holds the vehicle they sit in, for this player. LetGo ends it.</summary>
        /// <returns>null, "not seated", "not a vehicle", "unavailable".</returns>
        string HoldVehicle(uint id);
        /// <summary>Whether the vehicle they sit in is held for them.</summary>
        bool VehicleHeld(uint id);

        // Saved data.
        /// <returns>The file of this name in the loaded world; null outside a world that is saved.</returns>
        IWorldFile WorldFile(string name);
        /// <returns>With a null <see cref="Account.Kind"/> when the player left or can't be recognised.</returns>
        Account AccountOf(uint id);
        /// <summary>What marks this PC, Windows user and install. Never logged, never given to a script.</summary>
        string PcKey { get; }
    }

    internal interface IHostScope
    {
        void OnEnd(Action a);
        void End();
    }
}
