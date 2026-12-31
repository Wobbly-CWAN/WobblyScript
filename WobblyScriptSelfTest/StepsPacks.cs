// The pack of sections DR, CA and SV: drive, holding in vehicles, set_camera, storage, player.data and a number setting.
namespace WobblyScriptSelfTest
{
    internal static partial class TestPacks
    {
        public const string Steps = "ws-test-steps";
        public const string RaceMode = Steps + ":race";
        public const string ViewMode = Steps + ":view";

        private const string StepsMain = @"local eyes = {}
print(""steps loaded "" .. world.map)
local function pos(a, i) return position.new(tonumber(a[i]), tonumber(a[i + 1]), tonumber(a[i + 2])) end

players.seated:connect(function(p) print(""seated "" .. p.id) end)
players.unseated:connect(function(p) print(""unseated "" .. p.id) end)

modes.register{ id = ""race"", on_start = function()
  for i, p in ipairs(players.all()) do
    local r = i == 1 and eyes.one or eyes.two
    print(""race drive"", p:drive(""sports_car"", r:facing(eyes.yaw)))
    p:anchor()
  end
end }
modes.register{ id = ""view"", on_start = function()
  for _, p in ipairs(players.all()) do print(""view camera"", p:set_camera(""fixed"", eyes.from, eyes.at)) end
end }

local function read(where, data)
  local n, t, c, p = data:get(""n""), data:get(""t""), data:get(""c""), data:get(""p"")
  print(""read "" .. where, tostring(n), t and (tostring(t.a) .. "","" .. t.b[1]) or ""nil"", tostring(c), tostring(p), tostring(data.is_saved))
end
local world_data = { get = function(_, k) return storage.get(k) end }

commands.register{ id = ""st"", who = ""everyone"", run = function(player, a)
  local what, p = a[1], a[2] and players.find(a[2])
  if what == ""drive"" then
    local place
    if a[4] then place = pos(a, 4) if a[7] then place = place:facing(tonumber(a[7])) end end
    print(""drive"", p:drive(a[3], place))
  elseif what == ""driveanchor"" then
    local place = pos(a, 4):facing(tonumber(a[7]))
    print(""drive"", p:drive(a[3], place))
    print(""anchor"", p:anchor())
  elseif what == ""both"" then
    local q = players.find(a[3])
    local place = pos(a, 5):facing(tonumber(a[8]))
    print(""drive"", p:drive(a[4], place))
    print(""drive"", q:drive(a[4], place))
  elseif what == ""anchor"" then print(""anchor"", p:anchor())
  elseif what == ""release"" then print(""release"", p:release())
  elseif what == ""cam"" then print(""camera"", p:set_camera(""fixed"", pos(a, 3), pos(a, 6)))
  elseif what == ""own"" then print(""camera"", p:set_camera(""player""))
  elseif what == ""watch"" then print(""camera"", p:set_camera(""player"", players.find(a[3])))
  elseif what == ""stop"" then
    modes.stop()
    for _, o in ipairs(world.objects()) do o:remove() end
  elseif what == ""setrace"" then eyes.one, eyes.two, eyes.yaw = pos(a, 3), pos(a, 6), tonumber(a[9])
  elseif what == ""setview"" then eyes.from, eyes.at = pos(a, 3), pos(a, 6)
  elseif what == ""save"" then
    local d = p.data
    local n = tonumber(a[3])
    print(""set"", storage.set(""n"", n), storage.set(""t"", { a = n, b = { ""x"" } }), storage.set(""c"", color.rgb(0.1, 0.2, 0.3)), storage.set(""p"", position.new(1, 2, n):facing(90)))
    print(""set"", d:set(""n"", n + 1), d:set(""t"", { a = n + 1, b = { ""y"" } }), d:set(""c"", color.rgb(0.4, 0.5, 0.6)), d:set(""p"", position.new(4, 5, n)))
  elseif what == ""read"" then
    read(""world"", { get = world_data.get, is_saved = storage.is_saved })
    read(""person"", p.data)
  elseif what == ""facts"" then print(""facts "" .. world.map .. "" laps "" .. tostring(settings.laps) .. "" "" .. type(settings.laps))
  end
end }
";

        public static void WriteSteps(string root) =>
            Pack(root, Steps, Manifest(Steps, "Steps", ", \"modes\": [{\"id\": \"race\", \"name\": \"Race\"}, {\"id\": \"view\", \"name\": \"View\"}], "
                    + "\"permissions\": [\"players.control\", \"world.spawn\"], \"settings\": [{\"id\": \"laps\", \"name\": \"Test laps\", \"type\": \"number\", \"min\": 1, \"max\": 10, \"default\": 3}]"), ("server/main.lua", StepsMain));
    }
}
