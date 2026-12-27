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
