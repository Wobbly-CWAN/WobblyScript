using System.Collections.Generic;
using System.IO;
using System.Text;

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

        private const string HelloMain = @"addons.register{
  id = ""greeter"",
  name = ""Greeter"",
  start = function()
    log.info(""hello add-on"")
    local count = 0
    local first = players.all()[1]
    log.info(""hello from "" .. (first and first.name or ""nobody"") .. "" host="" .. tostring(first and first.is_host))
    local ok, why = notify.banner(nil, ""WobblyScript says hello"")
    log.info(ok and ""banner ok"" or (""banner "" .. tostring(why)))
    timer.every(2, function()
      count = count + 1
      log.info(""tick "" .. count)
    end)
    events.on(""player_joined"", function(p)
      log.info(""joined "" .. p.name .. "" host="" .. tostring(p.is_host) .. "" local="" .. tostring(p.is_local))
      notify.banner(nil, ""Hi "" .. p.name .. ""!"")
    end)
    events.on(""player_left"", function(p)
      log.info(""left "" .. p.name .. "" valid="" .. tostring(p:valid()))
    end)
    events.on(""world_unloading"", function() log.info(""unloading"") end)
  end,
}
";

        // The pack counts itself and says it all in one line at each start: a fast loop of switches can run into the log limit.
        private const string ModesMain = @"local rounds, stops, saw = 0, 0, 0

modes.register{
  id = ""round"",
  name = ""Round"",
  on_start = function()
    rounds = rounds + 1
    log.info(""round started "" .. rounds .. "" stops="" .. stops .. "" saw="" .. saw)
    local t = 0
    timer.every(0.5, function() t = t + 1 end)
    events.on(""player_joined"", function(p)
      saw = saw + 1
      log.info(""round saw "" .. p.name)
    end)
    notify.banner(nil, ""Round "" .. rounds)
  end,
  on_stop = function()
    stops = stops + 1
    log.info(""round stopped "" .. rounds)
  end,
}
";

        private const string SpinMain =
            "addons.register{ id=\"spin\", start=function() timer.every(1, function() while true do end end) end }\n";

        private const string CrashMain =
            "addons.register{ id=\"crash\", start=function() log.info(\"crash pack fresh\") " +
            "timer.every(3, function() local function f(n) if n==0 then return 0 end return 1+f(n-1) end f(200000) end) end }\n";

        /// <summary>Writes every pack under <paramref name="root"/> (CWAN/scripts).</summary>
        /// <summary>Stage 14: spawned things, driven by its command <c>cmd t1 ...</c>.</summary>
        public const string Tier1 = "ws-test-tier1";
        public const string Tier1Mode = Tier1 + ":m";
        /// <summary>What the tier1 pack's manifest asks the host for.</summary>
        public static readonly string[] Tier1Grants = { "spawn", "players.control", "world.weather" };

        private const string Tier1Main = @"local made, base = {}, nil

local function say(...)
  local words = {}
  for i = 1, select(""#"", ...) do words[#words + 1] = tostring((select(i, ...))) end
  log.info(""t1 "" .. table.concat(words, "" ""))
end

local function spawn(name, id, x, y, z, fixed)
  local o, why = world.spawn(id, x, y, z, { fixed = fixed, done = function(_, ok, why) say(""done"", name, ok, why) end })
  if o then made[name] = o else say(""refused"", name, why) end
  return o, why
end

local function position(name)
  local o = made[name]
  local x, y, z = o:position()
  if not x then say(""state"", name, o:valid(), ""nowhere"") return end
  say(""state"", name, o:valid(), string.format(""%.3f %.3f %.3f"", x, y, z))
end

addons.register{ id = ""t1"", name = ""T1"", start = function()
  events.on(""object_gone"", function(o, why) say(""gone"", o.kind, why) end)
end }

-- The sky mode changes both and asks for them back: what it sets comes with ""cmd t1 sky <hour> <weather>"".
local sky = {}
modes.register{ id = ""sky"", name = ""Sky"", on_start = function()
  say(""skyhour"", world.set_hour(sky[1], { restore = true }))
  say(""skyweather"", world.set_weather(sky[2], { restore = true }))
end }

modes.register{ id = ""m"", name = ""M"", on_start = function()
  spawn(""modeball"", ""beach_ball"", base[1], base[2], base[3])
  spawn(""modecart"", ""golf_cart"", base[1] + 5, base[2], base[3])
end }

commands.register{ name = ""t1"", who = ""everyone"", help = ""The self-test's spawned things"", run = function(player, args)
  local what, name = args[1], args[2]
  local function n(i) return tonumber(args[i]) end
  if what == ""spawn"" then spawn(name, args[3], n(4), n(5), n(6), args[7] == ""fixed"")
  elseif what == ""base"" then base = { n(2), n(3), n(4) } say(""base"")
  elseif what == ""many"" then
    local count, last = 0, nil
    for i = 1, n(3) do
      local o, why = spawn(""many"" .. i, name, n(4) + 4 * (i - 1), n(5), n(6))
      if o then count = count + 1 else last = why end
    end
    say(""many"", name, count, last)
  elseif what == ""clear"" then
    for _, o in pairs(made) do o:remove() end
    made = {}
    say(""cleared"", #world.objects())
  elseif what == ""state"" then position(name)
  elseif what == ""move"" then say(""move"", name, made[name]:move(n(3), n(4), n(5)))
  elseif what == ""fix"" then say(""fix"", name, made[name]:fix())
  elseif what == ""loosen"" then say(""loosen"", name, made[name]:loosen())
  elseif what == ""remove"" then say(""remove"", name, made[name]:remove())
  elseif what == ""count"" then say(""count"", #world.objects(), #world.spawnables())
  elseif what == ""at_once"" then
    local o = spawn(name, args[3], n(4), n(5), n(6))
    say(""at_once"", name, o and o:remove())
  elseif what == ""hour"" then say(""hour"", world.hour())
  elseif what == ""set_hour"" then say(""set_hour"", world.set_hour(n(2)))
  elseif what == ""weathers"" then say(""weathers"", table.concat(world.weathers(), "" ""))
  elseif what == ""weather"" then say(""weather"", world.weather())
  elseif what == ""set_weather"" then say(""set_weather"", world.set_weather(name))
  elseif what == ""sky"" then sky = { n(2), args[3] } say(""sky"")
  elseif what == ""fault"" then timer.every(0.1, function() error(""t1 fault"") end)
  end
end }
";

        public static void WriteTier1(string root) =>
            Pack(root, Tier1, Manifest(Tier1, "Tier 1", ", \"modes\": [{\"id\": \"m\", \"name\": \"M\"}, {\"id\": \"sky\", \"name\": \"Sky\"}], \"grants\": [\""
                + string.Join("\", \"", Tier1Grants) + "\"]"), ("server/main.lua", Tier1Main));

        public static void Write(string root)
        {
            Pack(root, Hello, Manifest(Hello, "Hello"), ("server/main.lua", HelloMain));
            Pack(root, Modes, Manifest(Modes, "Rounds", ", \"modes\": [{\"id\": \"round\", \"name\": \"Round\"}]"), ("server/main.lua", ModesMain));
            Pack(root, Spin, Manifest(Spin, "Spin"), ("server/main.lua", SpinMain));
            Pack(root, Crash, Manifest(Crash, "Crash"), ("server/main.lua", CrashMain));
            Pack(root, Needs, Manifest(Needs, "Needs", ", \"uses\": {\"test.cs\": 1}"), ("server/main.lua", "log.info(\"must not run\")\n"));
            Pack(root, Bad, Manifest("Bad Id", "Bad"), ("server/main.lua", "log.info(\"must not run\")\n"));
            Pack(root, LoadCall, Manifest(LoadCall, "Load call"), ("server/main.lua", "timer.after(1, function() end)\n"));
            WriteGrant(root);

            var files = new List<(string, string)> { ("server/main.lua", "log.info(\"big loaded\")\n") };
            foreach (var name in new[] { "a", "b", "c", "d" }) files.Add(("server/" + name + ".lua", BigFile()));
            Pack(root, Big, Manifest(Big, "Big"), files.ToArray());
        }

        private const string AdminOneMain = @"local util = require(""shared/util"")
local admin = use(""test.admin"", 1)

addons.register{ id = ""admin"", start = function()
  log.info(""module v"" .. admin.version() .. "", "" .. util.tag)
  local heard = false
  events.on(""test.admin.ping"", function()
    if not heard then heard = true log.info(""ping v1"") end
  end)
  task.spawn(function()
    local began = time.real()
    wait(1)
    log.info(""task woke, a second on: "" .. tostring(time.real() - began >= 1))
  end)
end }

commands.register{ name = ""echo"", who = ""everyone"", help = ""Says what you typed"", run = function(player, args)
  log.info(""echo "" .. table.concat(args, ""|"") .. "" host="" .. tostring(player.is_host))
end }
commands.register{ name = ""hostonly"", run = function(player)
  log.info(""hostonly ran"")
end }
";

        private const string AdminTwoMain = @"local admin = use(""test.admin"", 2)
addons.register{ id = ""admin"", start = function()
  log.info(""module v"" .. admin.version())
  local heard = false
  events.on(""test.admin.ping"", function()
    if not heard then heard = true log.info(""ping v2"") end
  end)
end }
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
            Pack(root, Dev, Manifest(Dev, "Dev copy"), ("server/main.lua", "log.info(\"" + says + "\")\n"));

        public static void WriteGone(string root) =>
            Pack(root, Gone, Manifest(Gone, "Gone"), ("server/main.lua", "log.info(\"must not run\")\n"));

        private static readonly string GrantMain = @"local calls, errs, pings, last = 0, 0, 0, ""none""
addons.register{ id=""grant"", start=function()
  local g = use(""test.grant"", 1)
  log.info(""grant ran "" .. g.go())
  g.make()
  events.on(""test.grant.ping"", function() pings = pings + 1 end)
  g.mark() for i = 1, " + TimedCalls + @" do g.nop() end g.mark()
  local p = players.all()[1]
  if p then
    log.info(""grant player same="" .. tostring(g.who(p) == p.name) .. "" thing="" .. g.read(g.thing())
      .. "" cap="" .. tostring(p:has_perm(""wobblyscript.selftest.cap""))
      .. "" unknown="" .. tostring(p:has_perm(""wobblyscript.selftest.none"")))
  else log.info(""grant has no player"") end
  timer.every(0.25, function()
    local ok, e = pcall(g.nop)
    if ok then calls = calls + 1 else errs = errs + 1 last = tostring(e) end
  end)
  timer.every(1, function()
    log.info(""grant state calls="" .. calls .. "" errs="" .. errs .. "" pings="" .. pings .. "" last="" .. last)
  end)
end }
";

        public static void WriteGrant(string root) =>
            Pack(root, Grant, Manifest(Grant, "Grant test", ", \"uses\": {\"test.grant\": 1}, \"grants\": [\"test.use\"]"),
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

        private static string Manifest(string id, string name, string extra = "") =>
            "{ \"id\": \"" + id + "\", \"name\": \"" + name + "\", \"version\": \"0.1.0\", \"wobblyscript\": \"0.1\"" + extra + " }\n";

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
