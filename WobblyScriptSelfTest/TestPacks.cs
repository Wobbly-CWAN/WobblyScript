using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using WobblyScript.Core;
using WobblyScript.GateTests;

namespace WobblyScriptSelfTest
{
    /// <summary>The script packs the self-test writes into CWAN/scripts/.</summary>
    internal static partial class TestPacks
    {
        public const string Hello = "ws-test-hello";
        public const string Modes = "ws-test-modes";
        public const string Spin = "ws-test-spin";
        public const string Crash = "ws-test-crash";
        public const string Needs = "ws-test-needs";
        public const string Bad = "ws-test-bad";
        public const string Big = "ws-test-big";
        public const string LoadCall = "ws-test-loadcall";
        /// <summary>Stage 3 picks it and then deletes its folder before the game is hosted.</summary>
        public const string Gone = "ws-test-gone";
        /// <summary>Stage 3 only: uses a module that needs the host's permission.</summary>
        public const string Grant = "ws-test-grant";

        /// <summary>Stage 8 only: test.admin 1, require, a task and two commands; test.admin 2; the dev mode copy.</summary>
        public const string AdminOne = "ws-test-admin1", AdminTwo = "ws-test-admin2", Dev = "ws-test-dev";

        /// <summary>The packs switched on in the world, in this order (ws-test-bad is refused at the scan).</summary>
        public static readonly string[] SwitchedOn = { Hello, Modes, Spin, Crash, Needs, Big, LoadCall, Grant };

        /// <summary>How many calls the grant pack makes between its two marks.</summary>
        public const int TimedCalls = 100;

        private const int BigFileBytes = 250_000;

        private const string HelloMain = @"print(""hello add-on"")
local count = 0
local first = players.all()[1]
print(""hello from "" .. (first and first.name or ""nobody"") .. "" host="" .. tostring(first and first.is_host))
local ok, why = players.banner(""WobblyScript says hello"")
print(ok and ""banner ok"" or (""banner "" .. tostring(why)))
task.every(2, function()
  count = count + 1
  print(""tick "" .. count)
end)
players.joined:connect(function(p)
  print(""joined "" .. p.name .. "" host="" .. tostring(p.is_host) .. "" local="" .. tostring(p.is_on_host_pc))
  players.banner(""Hi "" .. p.name .. ""!"")
end)
players.left:connect(function(p)
  print(""left "" .. p.name .. "" valid="" .. tostring(p.is_valid))
end)
";

        // The pack counts itself and says it all in one line at each start: a fast loop of switches can run into the log limit.
        private const string ModesMain = @"local rounds, stops, saw = 0, 0, 0

modes.register{
  id = ""round"",
  on_start = function()
    rounds = rounds + 1
    print(""round started "" .. rounds .. "" stops="" .. stops .. "" saw="" .. saw)
    local t = 0
    task.every(0.5, function() t = t + 1 end)
    -- players.joined also answers for those already there: only who comes during the round counts.
    local here = {}
    for _, p in ipairs(players.all()) do here[p.id] = true end
    players.joined:connect(function(p)
      if here[p.id] then return end
      saw = saw + 1
      print(""round saw "" .. p.name)
    end)
    players.banner(""Round "" .. rounds)
  end,
  on_stop = function()
    stops = stops + 1
    print(""round stopped "" .. rounds)
  end,
}
";

        private const string SpinMain =
            "task.every(1, function() while true do end end)\n";

        private const string CrashMain =
            "print(\"crash pack fresh\") " +
            "task.every(3, function() local function f(n) if n==0 then return 0 end return 1+f(n-1) end f(200000) end)\n";

        /// <summary>Writes every pack under <paramref name="root"/> (CWAN/scripts).</summary>
        /// <summary>Stage 14: spawned things, driven by its command <c>cmd t1 ...</c>.</summary>
        public const string Tier1 = "ws-test-tier1";
        public const string Tier1Mode = Tier1 + ":m";
        /// <summary>Sets the hour to 23 with restore and logs what set_hour answered.</summary>
        public const string NightKey = Tier1 + ":night";
        /// <summary>What the tier1 pack's manifest asks the host for.</summary>
        public static readonly string[] Tier1Grants = { "world.spawn", "players.control", "world.weather" };

        private const string Tier1Main = @"local made, base = {}, nil
local ring = {}     -- areas by name

local function say(...)
  local words = {}
  for i = 1, select(""#"", ...) do words[#words + 1] = tostring((select(i, ...))) end
  print(""t1 "" .. table.concat(words, "" ""))
end

local function spawn(name, id, x, y, z, fixed)
  local o, why = world.spawn(id, position.new(x, y, z), { anchored = fixed, done = function(_, ok, why) say(""done"", name, ok, why) end })
  if o then
    made[name] = o
    o.gone:connect(function(how) say(""gone"", o.kind, how) end)
  else say(""refused"", name, why) end
  return o, why
end

local function where(name)
  local o = made[name]
  local at = o.position
  if not at then say(""state"", name, o.is_valid, ""nowhere"") return end
  say(""state"", name, o.is_valid, string.format(""%.3f %.3f %.3f"", at.x, at.y, at.z))
end

local function watch(name, a)
  ring[name] = a
  a.entered:connect(function(p) say(""entered"", name, p.id) end)
  a.left:connect(function(p) say(""left"", name, p.id) end)
end

for _, e in ipairs({ ""died"", ""respawned"", ""seated"", ""unseated"" }) do
  players[e]:connect(function(p) say(e, p.id) end)
end
players.joined:connect(function(p) say(""joined"", p.id) end)
players.left:connect(function(p) say(""playerleft"", p.id) end)

-- The sky mode changes both and asks for them back: what it sets comes with ""cmd t1 sky <hour> <weather>"".
local sky = {}
modes.register{ id = ""sky"", on_start = function()
  say(""skyhour"", world.set_hour(sky[1]))
  say(""skyweather"", world.set_weather(sky[2]))
end }

modes.register{ id = ""night"", on_start = function()
  say(""night"", world.set_hour(23))
end }

modes.register{ id = ""m"", on_start = function()
  spawn(""modeball"", ""beach_ball"", base[1], base[2], base[3])
  spawn(""modecart"", ""golf_cart"", base[1] + 5, base[2], base[3])
end }

commands.register{ id = ""t1"", who = ""everyone"", help = ""The self-test's spawned things"", run = function(player, args)
  local what, name = args[1], args[2]
  local function n(i) return tonumber(args[i]) end
  local function target(id)     -- the one who typed, or the player of that id
    if not id then return player end
    local p = players.find(id)
    if not p then say(what, ""no player"", id) end
    return p
  end
  local function respawn(p, to)
    if not p then return end
    local options = { done = function(_, ok, why) say(""respawndone"", ok, why) end }
    if to then say(""respawn"", p:respawn(to, options)) else say(""respawn"", p:respawn(options)) end
  end
  if what == ""spawn"" then spawn(name, args[3], n(4), n(5), n(6), args[7] == ""fixed"")
  elseif what == ""base"" then base = { n(2), n(3), n(4) } say(""base"")
  elseif what == ""many"" then
    local count, last = 0, nil
    for i = 1, n(3) do
      -- rows of 8, 5 m apart
      local o, why = spawn(""many"" .. i, name, n(4) + 5 * ((i - 1) % 8), n(5), n(6) + 5 * math.floor((i - 1) / 8))
      if o then count = count + 1 else last = why end
    end
    say(""many"", name, count, last)
  elseif what == ""clear"" then
    for _, o in pairs(made) do o:remove() end
    made = {}
    for _, a in pairs(ring) do a:remove() end
    ring = {}
    say(""cleared"", #world.objects())
  elseif what == ""state"" then where(name)
  elseif what == ""move"" then say(""move"", name, made[name]:teleport(position.new(n(3), n(4), n(5))))
  elseif what == ""fix"" then say(""fix"", name, made[name]:anchor())
  elseif what == ""loosen"" then say(""loosen"", name, made[name]:release())
  elseif what == ""remove"" then local o = made[name] o:remove() say(""remove"", name, not o.is_valid)
  elseif what == ""count"" then say(""count"", #world.objects(), #world.kinds())
  elseif what == ""at_once"" then
    local o = spawn(name, args[3], n(4), n(5), n(6))
    if o then o:remove() end
    say(""at_once"", name, o and not o.is_valid)
  elseif what == ""hour"" then say(""hour"", world.hour)
  elseif what == ""set_hour"" then say(""set_hour"", world.set_hour(n(2)))
  elseif what == ""weathers"" then say(""weathers"", table.concat(world.weathers(), "" ""))
  elseif what == ""weather"" then say(""weather"", world.weather)
  elseif what == ""set_weather"" then say(""set_weather"", world.set_weather(name))
  elseif what == ""sky"" then sky = { n(2), args[3] } say(""sky"")
  elseif what == ""fault"" then task.every(0.1, function() error(""t1 fault"") end)
  elseif what == ""spin"" then task.every(0.1, function() while true do end end)
  elseif what == ""tell"" then
    local text = table.concat(args, "" "", 3)
    if name == ""all"" then say(""tell"", name, players.banner(text))
    else
      local p = target(name)
      if p then say(""tell"", name, p:banner(text)) end
    end
  elseif what == ""area"" then
    -- area circle <name> x z r, or area box <name> x y z sx sy sz yaw
    local a, why
    if name == ""circle"" then a, why = areas.circle(position.new(n(4), 0, n(5)), n(6))
    -- the position is the middle of the floor, and y is the middle of the box
    else a, why = areas.box(position.new(n(4), n(5) - n(8) / 2, n(6), n(10)), n(7), n(8), n(9)) end
    if a then
      watch(args[3], a)
      say(""area"", args[3], true)
    else say(""area"", args[3], why) end
  elseif what == ""inside"" then say(""inside"", name, #ring[name]:players())
  elseif what == ""who"" then
    local ids = {}
    for i, p in ipairs(ring[name]:players()) do ids[i] = p.id end
    say(""who"", name, table.concat(ids, "" ""))
  elseif what == ""unarea"" then
    for _, a in pairs(ring) do a:remove() end
    ring = {}
    say(""unarea"")
  elseif what == ""areafill"" then
    local count, last = 0, nil
    for i = 1, n(2) do
      local a, why = areas.circle(position.new(1900, 0, 1900), 1)        -- far from everyone
      if a then
        count = count + 1
        watch(""#"" .. i, a)
      else last = why end
    end
    say(""areafill"", count, last)
  elseif what == ""spots"" then
    local count, last = 0, nil
    for i = 1, n(2) do
      local list, why = player:free_spots(1)
      if list then count = count + 1 else last = why end
    end
    say(""spots"", count, last)
  elseif what == ""respawn"" then respawn(target(name))
  elseif what == ""respawnat"" then respawn(target(args[5]), position.new(n(2), n(3), n(4)))
  elseif what == ""shake"" then
    local p = target(args[4])
    if p then say(""shake"", p:shake(n(2), n(3))) end
  elseif what == ""shake2"" then
    local p = target(args[4])
    if p then
      local a, b = p:shake(n(2), n(3))
      local c, d = p:shake(n(2), n(3))
      say(""shake2"", a, b, c, d)
    end
  elseif what == ""hourtwice"" then
    -- both in this one call: two console commands could be further apart than the pack's gap
    local ok, why = world.set_hour(n(2))
    local again, why_not = world.set_hour(n(3))
    say(""hourtwice"", ok, why, again, why_not)
  end
end }
";

        public static void WriteTier1(string root) =>
            Pack(root, Tier1, Manifest(Tier1, "Tier 1", ", \"modes\": [{\"id\": \"m\", \"name\": \"M\"}, {\"id\": \"sky\", \"name\": \"Sky\"}, {\"id\": \"night\", \"name\": \"Night\"}], \"permissions\": [\""
                + string.Join("\", \"", Tier1Grants) + "\"]"), ("server/main.lua", Tier1Main));

        // ---- 1.1.0's launch tests: the small packs, the Vote Kick copy, the manual's examples and the load

        // Strict and Example are declared with the sections that use them (Stage15.cs), which the offline gates don't compile.
        public const string Bridge = "ws-test-bridge", Vote = "ws-test-vote", LoadPack = "ws-test-load",
            StrictId = "ws-test-strict", ExampleId = "ws-test-example";
        public const string LoadKey = LoadPack + ":load";

        // T1-11 finds each line that must raise by its mark: "-- in timer", "-- in handler", "-- in command".
        private const string StrictMain = @"local ticks = 0

local area = areas.circle(position.new(0, 0, 0), 10)
local told = false
task.delay(1, function() print(area.nonsense) end) -- in timer
players.respawned:connect(function()
  if told then return end
  told = true
  print(area.nonsense) -- in handler
end)
task.every(1, function()
  ticks = ticks + 1
  print(""strict tick "" .. ticks)
end)

commands.register{ id = ""tstrict"", who = ""everyone"", run = function(player, args)
  world.spawn(""beach_ball"", position.new(tonumber(args[1]), tonumber(args[2]), tonumber(args[3])), { done = function(ball, ok)
    if ok then ball.teleport(position.new(1, 2, 3)) end -- in command
  end })
end }
";

        /// <summary>Writes ws-test-strict and returns its server/main.lua.</summary>
        public static string WriteStrictPack(string root)
        {
            Pack(root, StrictId, Manifest(StrictId, "Strict", ", \"permissions\": [\"world.spawn\"]"), ("server/main.lua", StrictMain));
            return StrictMain;
        }

        private const string BridgeMain = @"local info = use(""hosttools.info"", 1)
local emotes = use(""hosttools.emotes"", 1)

addons.register{ id = ""bridge"", start = function()
  events.on(""hosttools.emotes.played"", function(p, key) log.info(""b emote "" .. p.id .. "" "" .. key) end)
  events.on(""hosttools.info.kicked"", function(a) log.info(""b kicked "" .. a.name .. "" "" .. a.by .. "" "" .. a.reason) end)
end }

commands.register{ name = ""b"", who = ""everyone"", run = function(player, args)
  if args[1] == ""pc"" then
    local p = players.find(args[2])
    local number = p and info.pc(p)
    log.info(""b pc "" .. args[2] .. "" "" .. tostring(number))
  elseif args[1] == ""thumbs"" then
    local up = emotes.thumbs_up()
    local down = emotes.thumbs_down()
    log.info(""b thumbs "" .. tostring(up) .. "" / "" .. tostring(down))
  end
end }
";

        public static void WriteBridge(string root) =>
            Pack(root, Bridge, Manifest11(Bridge, "Bridge", ", \"uses\": {\"hosttools.info\": 1, \"hosttools.emotes\": 1}"),
                ("server/main.lua", BridgeMain));

        // The shipped Vote Kick with these texts changed and no other: on two PCs the target's PC is the client's, so the client
        // would have no vote. Here only the target itself is left out, and a joined player votes alone. Gate LT1 holds it to this.
        private static readonly (string Old, string New)[] VoteChanges =
        {
            ("local pcs, of, count = electorate(target_pc, emoting)", "local pcs, of, count = electorate({ target }, emoting)"),
            ("local together = pc_of(p)", "local together = p.is_local and pc_of(p) or { p }"),
            ("name = \"votekick\"", "name = \"tvotekick\""),
            ("name = \"yes\"", "name = \"tyes\""),
            ("name = \"no\"", "name = \"tno\""),
            ("name = \"votecancel\"", "name = \"tvotecancel\""),
        };

        /// <summary>The text with each change made, or null and why: every old text has to be there exactly once.</summary>
        public static string Changed(string text, (string Old, string New)[] changes, out string why)
        {
            why = null;
            foreach (var change in changes)
            {
                int at = text.IndexOf(change.Old, StringComparison.Ordinal);
                if (at < 0 || text.IndexOf(change.Old, at + 1, StringComparison.Ordinal) >= 0)
                {
                    why = "not exactly once in the pack: " + change.Old;
                    return null;
                }
                text = text.Substring(0, at) + change.New + text.Substring(at + change.Old.Length);
            }
            return text;
        }

        /// <summary>Writes ws-test-vote from the Vote Kick inside the DLL. Null, or why the copy couldn't be made.</summary>
        public static string WriteVote(string root)
        {
            PackDir shipped = null;
            foreach (var dir in new BundledSource().List())
                if (dir.Id == "votekick") shipped = dir;
            if (shipped == null) return "Vote Kick isn't in the DLL";

            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in shipped.Memory) files[file.Key] = new UTF8Encoding(false).GetString(file.Value);
            var main = Changed(files["server/main.lua"], VoteChanges, out var why);
            if (main == null) return why;
            var manifest = Changed(files[PackManifest.FileName], new[] { ("\"id\": \"votekick\"", "\"id\": \"" + Vote + "\"") }, out why);
            if (manifest == null) return why;
            files["server/main.lua"] = main;
            files.Remove(PackManifest.FileName);

            var rest = new List<(string, string)>();
            foreach (var file in files) rest.Add((file.Key, file.Value));
            Pack(root, Vote, manifest, rest.ToArray());
            return null;
        }

        /// <summary>The headings of docs/script-calls.md whose first Lua block T1-13 runs.</summary>
        public static readonly string[] ExampleHeadings =
        {
            "world.spawn", "areas.circle", "object:move", "player:shake", "player:respawn", "world.set_hour", "world.set_weather",
            "task.spawn",
        };

        // What T1-13 reads from the log and the example doesn't say itself. It goes before the example, whose text stays.
        private static readonly Dictionary<string, string> ExampleExtras = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["areas.circle"] = "events.on(\"area_entered\", function() log.info(\"ex entered\") end)\n",
            // The countdown's numbers, whether the example shows them as banners or log lines, and its banners.
            ["task.spawn"] = "local shipped_log, shipped_notify = log, notify\n"
                + "local function beside(what) shipped_log.info(\"ex banner \" .. tostring(what)) end\n"
                + "local log = { warn = shipped_log.warn, error = shipped_log.error, info = function(...)\n"
                + "  local last = select(select(\"#\", ...), ...)\n"
                + "  if type(last) == \"number\" then beside(last) end\n"
                + "  return shipped_log.info(...)\n"
                + "end }\n"
                + "local notify = { banner = function(target, text, ...)\n"
                + "  beside(text)\n"
                + "  return shipped_notify.banner(target, text, ...)\n"
                + "end }\n",
        };

        /// <summary>The first Lua block under the call's heading in the manual built into this DLL, or null.</summary>
        public static string ExampleCode(string heading)
        {
            string text;
            using (var stream = typeof(TestPacks).Assembly.GetManifestResourceStream("docs/script-calls.md"))
            {
                if (stream == null) return null;
                using (var reader = new StreamReader(stream, Encoding.UTF8)) text = reader.ReadToEnd().Replace("\r\n", "\n");
            }
            int at = text.IndexOf("\n### " + heading + "(", StringComparison.Ordinal);
            if (at < 0) return null;
            int next = text.IndexOf("\n### ", at + 1, StringComparison.Ordinal);
            if (next < 0) next = text.Length;
            const string open = "\n```lua\n";
            int from = text.IndexOf(open, at, StringComparison.Ordinal);
            if (from < 0 || from >= next) return null;
            from += open.Length;
            int to = text.IndexOf("\n```", from, StringComparison.Ordinal);
            return to < 0 ? null : text.Substring(from, to - from + 1);
        }

        /// <summary>
        /// Writes ws-test-example with one example, in an add-on's start as the gate DOC2 runs it; "" for one that does nothing.
        /// It asks for <see cref="Tier1Grants"/>. Null, or why the example isn't in it (the pack then warns so).
        /// </summary>
        public static string WriteExamplePack(string root, string heading)
        {
            string why = null, main = Rig.AddOn("", "idle");
            if (heading.Length > 0)
            {
                var code = ExampleCode(heading);
                if (code == null)
                {
                    why = "no Lua example under " + heading;
                    main = Rig.AddOn("log.warn(\"" + why + "\")", "idle");
                }
                else
                {
                    ExampleExtras.TryGetValue(heading, out var extra);
                    main = Rig.AddOn(extra + code, "example");
                }
            }
            Pack(root, ExampleId, Manifest11(ExampleId, "Example", ", \"grants\": [\"" + string.Join("\", \"", Tier1Grants) + "\"]"),
                ("server/main.lua", main));
            return why;
        }

        // Vehicles on a grid 8 wide and 6 m apart from the base, then loose balls 29 wide and 1.5 m apart (as wide as the
        // vehicles) starting 6 m beyond the last vehicle row. A blocked thing takes the next free place of its own grid.
        private const string LoadMain = @"local base

local function say(...)
  local words = {}
  for i = 1, select(""#"", ...) do words[#words + 1] = tostring((select(i, ...))) end
  print(""load "" .. table.concat(words, "" ""))
end

commands.register{ id = ""load"", who = ""everyone"", help = ""Where the load goes: base x y z"", run = function(player, args)
  if args[1] == ""base"" then
    base = { tonumber(args[2]), tonumber(args[3]), tonumber(args[4]) }
    say(""base"")
  end
end }

modes.register{ id = ""load"", on_start = function()
  local bx, by, bz
  if base then bx, by, bz = base[1], base[2], base[3]
  else
    for _, p in ipairs(players.all()) do
      if p.is_host then
        local at = p.position
        bx, by, bz = at.x, at.y, at.z
      end
    end
    bx = bx + 10
  end
  say(""grid"", bx, by, bz, VEHICLES, PROPS)

  local pump
  local function fill(kind, count, place, finished)
    local todo, left, placed, spare = {}, count, 0, count
    local function settle(ok)
      left = left - 1
      if ok then placed = placed + 1 end
      if left == 0 then finished(placed) end
    end
    local function try(item)
      local x, z = place(item.slot)
      local o, why = world.spawn(kind, position.new(x, by, z), { done = function(_, ok, why)
        if ok then return settle(true) end
        if why == ""blocked"" and item.moves < 3 then
          item.moves = item.moves + 1
          item.slot = spare
          spare = spare + 1
          todo[#todo + 1] = item
          return
        end
        say(""failed"", kind, why)
        settle(false)
      end })
      if o then return true end
      if why == ""too soon"" or why == ""still busy, try again in a moment"" then return false end
      say(""failed"", kind, why)
      settle(false)
      return true
    end
    for i = 1, count do todo[i] = { slot = i - 1, moves = 0 } end
    pump = function()
      while todo[1] and try(todo[1]) do table.remove(todo, 1) end
    end
    if count == 0 then finished(0) else pump() end
  end

  task.every(0.2, function() pump() end)
  local rows = math.ceil(VEHICLES / 8)
  local function car(slot) return bx + 6 * (slot % 8), bz + 6 * math.floor(slot / 8) end
  local function ball(slot) return bx + 1.5 * (slot % 29), bz + 6 * rows + 1.5 * math.floor(slot / 29) end
  fill(""golf_cart"", VEHICLES, car, function(cars)
    say(""vehicles"", cars)
    fill(""beach_ball"", PROPS, ball, function(balls) say(""placed"", cars, balls) end)
  end)
end }
";

        /// <summary>
        /// Writes ws-test-load for that many vehicles and props. Null, or why not: more than one pack may have (vehicles count
        /// among a pack's things too).
        /// </summary>
        public static string WriteLoad(string root, int vehicles, int props)
        {
            int most = Math.Min(Limits.MaxVehicles, Limits.MaxVehiclesAll), things = Math.Min(Limits.MaxObjects, Limits.MaxObjectsAll);
            if (vehicles < 0 || props < 0) return "a count below 0";
            if (vehicles > most) return vehicles + " vehicles, and a pack may have " + most;
            if (vehicles + props > things) return vehicles + " vehicles and " + props + " props are " + (vehicles + props)
                + " things, and a pack may have " + things;
            Pack(root, LoadPack, Manifest(LoadPack, "Load", ", \"modes\": [{\"id\": \"load\", \"name\": \"Load\"}], \"permissions\": [\"world.spawn\"]"),
                ("server/main.lua", "local VEHICLES, PROPS = " + vehicles + ", " + props + "\n" + LoadMain));
            return null;
        }

        private static string Manifest11(string id, string name, string extra = "") =>
            Manifest(id, name, extra, "1.1");

        public static void Write(string root)
        {
            Pack(root, Hello, Manifest(Hello, "Hello"), ("server/main.lua", HelloMain));
            Pack(root, Modes, Manifest(Modes, "Rounds", ", \"modes\": [{\"id\": \"round\", \"name\": \"Round\"}]"), ("server/main.lua", ModesMain));
            Pack(root, Spin, Manifest(Spin, "Spin"), ("server/main.lua", SpinMain));
            Pack(root, Crash, Manifest(Crash, "Crash"), ("server/main.lua", CrashMain));
            Pack(root, Needs, Manifest(Needs, "Needs", ", \"uses\": {\"test.cs\": 1}"), ("server/main.lua", "print(\"must not run\")\n"));
            Pack(root, Bad, Manifest("Bad Id", "Bad"), ("server/main.lua", "print(\"must not run\")\n"));
            // Waiting at the top of a required file fails the load.
            Pack(root, LoadCall, Manifest(LoadCall, "Load call"), ("server/main.lua", "require(\"server/late\")\n"), ("server/late.lua", "task.wait(1)\n"));
            WriteGrant(root);

            var files = new List<(string, string)> { ("server/main.lua", "print(\"big loaded\")\n") };
            foreach (var name in new[] { "a", "b", "c", "d" }) files.Add(("server/" + name + ".lua", BigFile()));
            Pack(root, Big, Manifest(Big, "Big"), files.ToArray());
        }

        private const string AdminOneMain = @"local util = require(""shared/util"")
local admin = use(""test.admin"")

print(""module v"" .. admin.version() .. "", "" .. util.tag)
local heard = false
admin.ping:connect(function()
  if not heard then heard = true print(""ping v1"") end
end)
task.spawn(function()
  local began = time.now()
  task.wait(1)
  print(""task woke, a second on: "" .. tostring(time.now() - began >= 1))
end)

commands.register{ id = ""echo"", who = ""everyone"", help = ""Says what you typed"", run = function(player, args)
  print(""echo "" .. table.concat(args, ""|"") .. "" host="" .. tostring(player.is_host))
end }
commands.register{ id = ""hostonly"", run = function(player)
  print(""hostonly ran"")
end }
";

        private const string AdminTwoMain = @"local admin = use(""test.admin"")
print(""module v"" .. admin.version())
local heard = false
admin.ping:connect(function()
  if not heard then heard = true print(""ping v2"") end
end)
";

        public static void WriteStage8(string root)
        {
            Pack(root, AdminOne, Manifest(AdminOne, "Admin one", ", \"uses\": {\"test.admin\": 1}"),
                ("server/main.lua", AdminOneMain), ("shared/util.lua", "return { tag = \"shared ran\" }\n"));
            Pack(root, AdminTwo, Manifest(AdminTwo, "Admin two", ", \"uses\": {\"test.admin\": 2}"), ("server/main.lua", AdminTwoMain));
            WriteDev(root, "dev installed");
        }

        /// <summary>The dev mode test's pack, which logs <paramref name="says"/> when it loads.</summary>
        public static void WriteDev(string root, string says) =>
            Pack(root, Dev, Manifest(Dev, "Dev copy"), ("server/main.lua", "print(\"" + says + "\")\n"));

        public static void WriteGone(string root) =>
            Pack(root, Gone, Manifest(Gone, "Gone"), ("server/main.lua", "print(\"must not run\")\n"));

        private static readonly string GrantMain = @"local calls, errs, pings, last = 0, 0, 0, ""none""
local g = use(""test.grant"")
print(""grant ran "" .. g.go())
g.make()
g.ping:connect(function() pings = pings + 1 end)
g.mark() for i = 1, " + TimedCalls + @" do g.nop() end g.mark()
local p = players.all()[1]
if p then
  print(""grant player same="" .. tostring(g.who(p) == p.name) .. "" thing="" .. g.read(g.thing())
    .. "" cap="" .. tostring(p:has_permission(""wobblyscript.selftest.cap""))
    .. "" unknown="" .. tostring(p:has_permission(""wobblyscript.selftest.none"")))
else print(""grant has no player"") end
task.every(0.25, function()
  local ok, e = pcall(g.nop)
  if ok then calls = calls + 1 else errs = errs + 1 last = tostring(e) end
end)
task.every(1, function()
  print(""grant state calls="" .. calls .. "" errs="" .. errs .. "" pings="" .. pings .. "" last="" .. last)
end)
";

        public static void WriteGrant(string root) =>
            Pack(root, Grant, Manifest(Grant, "Grant test", ", \"uses\": {\"test.grant\": 1}, \"permissions\": [\"test.use\"]"),
                ("server/main.lua", GrantMain));

        // "local v<n> = <n>" lines in do blocks of 150 (under 200 locals per function), padded to the exact size.
        private static string BigFile()
        {
            var s = new StringBuilder(BigFileBytes);
            int n = 0;
            while (true)
            {
                var block = new StringBuilder("do\n");
                for (int i = 0; i < 150; i++)
                {
                    n++;
                    block.Append("local v").Append(n).Append(" = ").Append(n).Append('\n');
                }
                block.Append("end\n");
                if (s.Length + block.Length > BigFileBytes) break;
                s.Append(block);
            }
            int left = BigFileBytes - s.Length;
            if (left >= 2) s.Append("--").Append('x', left - 2);
            return s.ToString();
        }

        // ---- section LH: what a script does to hold players

        public const string Hold = "ws-test-hold";
        public const string HoldMode = Hold + ":m";

        private const string HoldMain = @"modes.register{ id = ""m"", on_start = function()
  for _, p in ipairs(players.all()) do p:anchor() end
end }

commands.register{ id = ""hold"", who = ""everyone"", run = function(player, args)
  local what = args[1]
  local function at(i) return position.new(tonumber(args[i]), tonumber(args[i + 1]), tonumber(args[i + 2])) end
  local p = args[2] and players.find(args[2])
  if what == ""anchor"" then print(""anchor"", p:anchor(at(3):facing(tonumber(args[6]))))
  elseif what == ""release"" then print(""release"", p:release())
  elseif what == ""twice"" then
    p:teleport(at(3))
    p:teleport(at(6))
  elseif what == ""body"" then print(""body "" .. p.position:distance_to(p.body_position))
  elseif what == ""stop"" then modes.stop()
  end
end }

-- The mode's own banners: they still go out after its end.
commands.register{ id = ""holdbanners"", mode = ""m"", who = ""everyone"", run = function()
  for i = 1, 6 do players.banner(""Hold banner "" .. i) end
  modes.stop()
end }
";

        public static void WriteHold(string root) =>
            Pack(root, Hold, Manifest(Hold, "Hold", ", \"modes\": [{\"id\": \"m\", \"name\": \"M\"}], \"permissions\": [\"players.control\"]"), ("server/main.lua", HoldMain));

        // ---- sections NA, NS, NT, NM: what a script does in the game

        public const string New = "ws-test-new";
        public const string SkyMode = New + ":sky";

        private const string NewMain = @"modes.register{ id = ""sky"", on_start = function()
  local ids, i = world.weathers(), 0
  task.every(0.5, function()
    i = i + 1
    local h, hw = world.set_hour(i % 2 == 0 and 23 or 1)
    local w, ww = world.set_weather(ids[math.floor(i / 3) % 2 == 0 and 2 or #ids])
    if i % 4 == 1 then print(""sky "" .. i, h, hw, w, ww) end
  end)
end }

local ring, things, boxes = nil, {}, {}

commands.register{ id = ""nw"", who = ""everyone"", run = function(player, args)
  local what = args[1]
  local function n(i) return tonumber(args[i]) end
  local function at(i) return position.new(n(i), n(i + 1), n(i + 2)) end
  if what == ""list"" then print(""list"", players.teleport({ at(2), at(5) }, { players.find(args[8]), players.find(args[9]) }))
  elseif what == ""go"" then print(""go"", players.find(args[2]):teleport(at(3)))
  elseif what == ""area"" then
    if ring then ring:remove() end
    ring = areas.circle(position.new(n(2), 0, n(3)), n(4))
    ring.entered:connect(function(p) print(""entered "" .. p.id) end)
    ring.left:connect(function(p) print(""left "" .. p.id) end)
  elseif what == ""unarea"" then
    if ring then ring:remove() end
    ring = nil
  elseif what == ""spawn"" then
    local kind = args[2]
    local o, why = world.spawn(kind, at(3), { done = function(_, ok, why) print(""spawned "" .. kind, ok, why) end })
    if o then things[#things + 1] = o else print(""spawned "" .. kind, false, why) end
  elseif what == ""clear"" then
    for _, o in ipairs(things) do print(""removed"", o:remove()) end
    things = {}
  elseif what == ""box"" then
    local b = areas.box(at(2), n(5), n(6), n(7))
    b.object_entered:connect(function(o, by) print(""box in "" .. o.id .. "" "" .. tostring(by and by.id)) end)
    b.object_left:connect(function(o) print(""box out "" .. o.id) end)
    boxes[#boxes + 1] = b
  elseif what == ""unbox"" then
    for _, b in ipairs(boxes) do b:remove() end
    boxes = {}
  elseif what == ""move"" then print(""moved"", things[#things]:teleport(at(2)))
  elseif what == ""sky"" then print(""set"", world.set_hour(n(2)), world.set_weather(world.weathers()[1]))
  end
end }
";

        public static void WriteNew(string root) =>
            Pack(root, New, Manifest(New, "New", ", \"modes\": [{\"id\": \"sky\", \"name\": \"Sky\"}], \"permissions\": [\"players.control\", \"world.spawn\", \"world.weather\"]"), ("server/main.lua", NewMain));

        // ---- the two-PC test's commands (TwoPc.cs)

        public const string TwoPcCmd = "ws-test-twopc";

        // A 1.2 script's errors shut nobody out: boom is stopped by the time budget, which still does.
        private const string TwoPcMain = @"commands.register{ id = ""who"", who = ""everyone"", run = function(player, args)
  print(""who id="" .. player.id .. "" host="" .. tostring(player.is_host) .. "" local="" .. tostring(player.is_on_host_pc) .. "" words="" .. table.concat(args, "" ""))
end }
commands.register{ id = ""hostonly"", run = function() print(""hostonly ran"") end }
commands.register{ id = ""boom"", who = ""everyone"", run = function() while true do end end }
";

        public static void WriteTwoPc(string root) => Pack(root, TwoPcCmd, Manifest(TwoPcCmd, "Two PC commands"), ("server/main.lua", TwoPcMain));

        private static string Manifest(string id, string name, string extra = "", string api = "1.2") =>
            "{ \"id\": \"" + id + "\", \"name\": \"" + name + "\", \"version\": \"0.1.0\", \"wobblyscript\": \"" + api + "\"" + extra + " }\n";

        private static void Pack(string root, string folder, string manifest, params (string Path, string Text)[] files)
        {
            var dir = Path.Combine(root, folder);
            Directory.CreateDirectory(Path.Combine(dir, "server"));
            var utf8 = new UTF8Encoding(false);
            File.WriteAllText(Path.Combine(dir, "wobblyscript.json"), manifest, utf8);
            foreach (var f in files)
            {
                var path = Path.Combine(dir, f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, f.Text, utf8);
            }
        }
    }
}
