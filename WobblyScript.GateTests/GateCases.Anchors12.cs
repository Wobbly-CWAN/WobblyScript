using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;
using WobblyScriptSelfTest;

namespace WobblyScript.GateTests
{
    // player:anchor and player:release.
    internal static partial class GateCases
    {
        // Movers, with player 2 standing with a body and the game moving at once.
        private sealed class Held
        {
            public readonly Movers M;
            public TestHost H => M.Host;

            public Held(params (string Id, string Runtime)[] packs)
            {
                M = new Movers(packs.Length > 0 ? packs : new[] { ("a", "1.2") });
                H.TeleportsNow = H.TeleportsMove = true;
                H.Looks[2] = new HoldLook(false, false, false);
                H.BodyIds[2] = 1;
            }

            /// <summary>The hold calls and teleports since the last read.</summary>
            public string Calls()
            {
                var calls = string.Join(", ", H.HoldCalls);
                H.HoldCalls.Clear();
                return calls;
            }

            // The game gets them to the last target and says so.
            public void Arrive()
            {
                var t = H.Teleports.Last();
                H.Place(2, t.X, t.Y, t.Z);
                M.Answer();
            }

            public void Run(string code, string pack = "a") => M.Run(pack, code);
            public void For(double seconds) => M.Rig.Run((int)Math.Ceiling(seconds / Rig.FrameSeconds));

            // Frames, with the feet this much lower at each.
            public void Fall(double seconds, float perFrame)
            {
                for (double end = H.Time + seconds; H.Time < end;)
                {
                    var p = H.PlayerById(2).Value;
                    H.Place(2, p.X, p.Y - perFrame, p.Z);
                    M.Rig.Frame();
                }
            }

            public void Sit(bool seated)
            {
                H.States[(2, PlayerState.Seated)] = seated;
                H.Looks[2] = new HoldLook(seated, false, false);
            }

            public void Lie(bool lying) => H.Looks[2] = new HoldLook(false, lying, false);

            public void Anchor(double x, string pack = "a") => Run("p:anchor(position.new(" + x + ", 0, 0))", pack);
        }

        private const string Taken = "keys off 2, teleport 2, keys off 2, stand 2";

        private static void Anchors12(List<GateCase> list)
        {
            Add(list, "AC1", () =>
            {
                var h = new Held();
                h.Run("print('a', p:anchor(position.new(10, 0, 0, 90)))");
                Said(h.M.Rig, "a true");
                Check.Equal(90f, h.H.Teleports.Single().Yaw, "yaw");
                Check.Equal(Taken + " 90", h.Calls(), "taking hold");
                h.For(3);
                Check.Equal("", h.Calls(), "later");
                return "keys off, moved, stood";
            });

            Add(list, "AC2", () =>
            {
                var h = new Held();
                h.Run("p:anchor()");
                Check.Equal("keys off 2", h.Calls(), "standing, at once");
                h.For(0.4);
                Check.Equal("", h.Calls(), "before the first check");
                h.For(0.2);
                Check.Equal("stand 2", h.Calls(), "the first check");
                h.For(2);
                Check.Equal("", h.Calls(), "once");

                h = new Held();
                h.Run("p:anchor()");
                h.Fall(2, 0.1f);
                Check.Equal("keys off 2", h.Calls(), "falling");
                h.For(1.1);
                Check.Equal("stand 2", h.Calls(), "still again");
                Check.Equal(0, h.H.Teleports.Count, "put back while falling");

                h = new Held();
                h.Run("p:anchor()");
                h.Fall(4.8, 0.01f);
                Check.Equal("keys off 2", h.Calls(), "never still, under 5 s");
                h.Fall(0.8, 0.01f);
                Check.Equal("stand 2", h.Calls(), "after 5 s");

                h = new Held();
                h.H.States[(2, PlayerState.InWater)] = true;
                h.Run("p:anchor()");
                h.For(1);
                Check.Equal("keys off 2", h.Calls(), "in water");
                h.H.Place(2, 6, 2, 3);
                h.For(0.6);
                Check.Equal("2", string.Join(" ", h.H.Teleports.Select(t => t.X)), "no place in water");

                h = new Held();
                h.Lie(true);
                h.Run("p:anchor()");
                Check.Equal("2 1 3", string.Join(" ", h.H.Teleports.Select(t => t.X + " " + t.Y + " " + t.Z)), "lying");
                Check.That(h.Calls().StartsWith(Taken), "lying: the calls");

                h = new Held();
                h.Run("p:anchor()");
                h.Fall(1, 0.1f);
                h.Lie(true);
                h.Fall(0.6, 0.1f);
                Check.That(h.H.Teleports.Count > 0, "lying before there's a place");
                return "keys at once, a place when still";
            });

            Add(list, "AC3", () =>
            {
                var h = new Held();
                h.Sit(true);
                h.H.TeleportsNow = false;
                h.Anchor(10);
                Check.Equal("teleport 2", h.Calls(), "seated");
                h.Sit(false);
                h.Arrive();
                Check.Equal("keys off 2, stand 2", h.Calls(), "arrived");
                return "moved out of the seat before the keys go";
            });

            Add(list, "AC4", () =>
            {
                var h = new Held();
                h.Sit(true);
                h.H.HoldVehicleAnswer = "not a vehicle";       // a seat that isn't a vehicle's
                h.Run("print('a', p:anchor())");
                Said(h.M.Rig, "a false seated");
                h.For(1);
                Check.Equal("", h.Calls(), "calls");
                return "";
            });

            Add(list, "AC5", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.Calls();
                h.Run("print('r', p:release())");
                Said(h.M.Rig, "r true");
                Check.Equal("let go 2", h.Calls(), "release");
                h.Run("print('again', p:release())");
                Said(h.M.Rig, "again true");
                h.For(1);
                Check.Equal("", h.Calls(), "the second");
                return "let go once";
            });

            Add(list, "AC6", () =>
            {
                var h = new Held();
                h.H.TeleportsNow = false;
                h.Run("p:anchor(position.new(10, 0, 0)) p:release()");
                Check.Equal("keys off 2, teleport 2, let go 2", h.Calls(), "one frame");
                h.M.Answer();
                h.For(1);
                Check.Equal("", h.Calls(), "after the answer");
                return "";
            });

            Add(list, "AC7", () =>
            {
                string Count(string onStart, Action<Held, PackRuntime> end)
                {
                    var h = new Held();
                    h.H.AddPlayer(3, "Cat", false);
                    h.H.Looks[3] = new HoldLook(false, false, false);
                    h.M.Rig.Approved.Add("case/players.control");
                    var pack = h.M.Rig.Load12("case", "modes.register{ id='m', on_start=function() for _, p in ipairs(players.all()) do p:anchor() end " +
                        onStart + " end }", Permits("players.control"));
                    h.M.Rig.S.RequestMode("case:m");
                    h.M.Rig.Run(3);
                    end(h, pack);
                    var calls = h.H.HoldCalls;
                    return calls.Count(c => c == "let go 2") + " " + calls.Count(c => c == "let go 3");
                }

                Check.Equal("1 1", Count("task.wait(100)", (h, pack) =>
                {
                    Check.That(!h.H.HoldCalls.Any(c => c.StartsWith("let go")), "let go early");
                    h.M.Rig.S.RequestMode("none");
                    h.M.Rig.Frame();
                }), "mode end");
                Check.Equal("1 1", Count("error('x')", (h, pack) => { }), "error in on_start");
                Check.Equal("1 1", Count("task.wait(100)", (h, pack) => pack.Fault("test")), "pack dropped");
                return "a scope's end lets everyone go";
            });

            Add(list, "AC8", () =>
            {
                var h = new Held(("a", "1.2"), ("b", "1.2"));
                h.Anchor(10);
                h.Anchor(40, "b");
                h.Calls();
                h.Run("p:release()", "b");
                h.For(1);
                Check.Equal("10 40 10", h.M.Asked, "back to a's place");
                Check.Equal("keys off 2, teleport 2, keys off 2, stand 2", h.Calls(), "still held");
                h.Run("p:release()");
                Check.Equal("let go 2", h.Calls(), "free");

                // the newer one lets go while its move is on the way
                h = new Held(("a", "1.2"), ("b", "1.2"));
                h.Anchor(10);
                h.H.TeleportsNow = false;
                h.Anchor(100, "b");
                h.Run("p:release()", "b");
                h.H.Place(2, 100, 0, 0);
                h.H.TeleportsNow = true;
                h.M.Answer();
                h.For(1);
                Check.Equal("10 100 10", h.M.Asked, "to a's place after b's move");
                return "the other hold's place";
            });

            Add(list, "AC9", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.Calls();
                h.H.States[(2, PlayerState.Dead)] = true;
                h.H.BodyIds.Remove(2);
                h.For(2);
                Check.Equal("", h.Calls(), "while dead");
                h.H.States[(2, PlayerState.Dead)] = false;
                h.H.BodyIds[2] = 2;
                h.For(0.6);
                Check.Equal("10 10", h.M.Asked, "asked");
                Check.Equal(Taken, h.Calls(), "the new body");
                return "";
            });

            Add(list, "AC10", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.H.RespawnAnswers.Enqueue(null);
                h.Run("p:respawn()");
                h.For(1.1);
                Check.Equal("10 10", h.M.Asked, "back to the place");

                h.Run("p:respawn(position.new(30, 0, 0))");
                h.H.Place(2, 30, 0, 0);
                h.M.Answer();
                h.For(1);
                Check.Equal("10 10", h.M.Asked, "moved after respawn(position)");
                h.H.Place(2, 32, 0, 0);
                h.For(0.6);
                Check.Equal("10 10 30", h.M.Asked, "held at the new place");
                return "";
            });

            Add(list, "AC11", () =>
            {
                var h = new Held(("a", "1.2"), ("b", "1.2"));
                h.Anchor(10);
                h.Run("p:teleport(position.new(30, 0, 0))");
                h.For(3);
                h.Run("p:teleport(position.new(40, 0, 0))", "b");
                h.For(3);
                Check.Equal("10 30 40", h.M.Asked, "put back to an old place");
                h.H.Place(2, 42, 0, 0);
                h.For(0.6);
                Check.Equal("10 30 40 40", h.M.Asked, "held at the target");
                return "a script's teleport moves the hold";
            });

            Add(list, "AC12", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.Calls();
                h.H.TeleportsNow = false;
                h.Sit(true);
                h.For(0.6);
                Check.Equal("let go 2, teleport 2", h.Calls(), "seated");
                h.Sit(false);
                h.Arrive();
                Check.Equal("keys off 2, stand 2", h.Calls(), "arrived");
                return "";
            });

            Add(list, "AC13", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.Calls();
                h.H.Place(2, 12, 0, 0);
                h.For(0.6);
                Check.Equal("10 10", h.M.Asked, "2 m off");
                h.Calls();
                h.H.Place(2, 50, 0, 0);
                h.For(3);
                Check.Equal("10 10", h.M.Asked, "40 m off");
                Check.Equal("keys off 2, stand 2", h.Calls(), "stood where they are");
                h.H.Place(2, 52, 0, 0);
                h.For(0.6);
                Check.Equal("10 10 50", h.M.Asked, "the new place");

                h = new Held();
                h.H.TeleportsMove = false;
                h.H.Place(2, 12, 0, 0);
                h.Anchor(10);
                var times = h.M.Asks(6.2);
                Check.Equal(3, times.Count, "asks in 6 s");
                for (int i = 1; i < times.Count; i++) Check.That(times[i] - times[i - 1] >= 2 - 1e-9, "apart " + (times[i] - times[i - 1]));
                return "put back, or a new place";
            });

            Add(list, "AC14", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.Calls();
                h.H.RemovePlayer(2);
                h.For(1);
                Check.Equal("let go 2", h.Calls(), "left");
                h.H.AddPlayer(2, "Bob", false);
                h.For(2);
                Check.Equal("", h.Calls(), "joined again");
                Check.Equal("10", h.M.Asked, "asked");

                // gone while the move is on the way
                h = new Held();
                h.H.TeleportsNow = false;
                h.Anchor(10);
                h.Calls();
                h.H.RemovePlayer(2);
                h.For(1);
                Check.Equal("let go 2", h.Calls(), "left during the move");
                return "";
            });

            Add(list, "AC15", () =>
            {
                var h = new Held();
                h.Sit(true);
                h.H.TeleportStatus = "StillSeated";
                h.Run("print('a', p:anchor(position.new(10, 0, 0)))");
                Said(h.M.Rig, "a true");
                Check.Equal("teleport 2, let go 2", h.Calls(), "calls");
                Said(h.M.Rig, "player:anchor: Bob couldn't be moved: still seated");
                h.Run("print('r', p:release())");
                Said(h.M.Rig, "r true");
                h.For(1);
                Check.Equal("", h.Calls(), "after");

                // another still holds them: to its place, and not let go
                h = new Held(("a", "1.2"), ("b", "1.2"));
                h.Anchor(10);
                h.Calls();
                h.H.TeleportsNow = false;
                h.Anchor(20, "b");
                h.H.TeleportsNow = true;
                h.M.Answer("NotArrived");
                h.For(1);
                Check.Equal("10 20 10", h.M.Asked, "back");
                var calls = h.Calls();
                Check.That(!calls.Contains("let go"), "let go although held: " + calls);
                return "a move that fails ends that hold";
            });

            Add(list, "AC16", () =>
            {
                var h = new Held();
                h.H.StandAnswer = "unavailable";
                h.Anchor(10);
                Check.Equal(Taken, h.Calls(), "held");
                h.Lie(true);
                h.For(0.5);
                Check.Equal("keys off 2, stand 2", h.Calls(), "fallen");
                return "helped up again";
            });

            Add(list, "AC17", () =>
            {
                var h = new Held();
                h.Anchor(10);
                h.For(59);
                Check.Equal(0, h.H.Feeds.Count, "early");
                h.For(2);
                h.For(70);
                Check.Equal("a has held 1 player for a minute. Stopping the mode lets them go",
                    string.Join(" | ", h.H.Feeds).Replace(h.M.Pack("a").Name, "a"), "feed");
                Check.That(!h.Calls().Contains("let go"), "let go by itself");
                return "one line, still held";
            });

            Add(list, "AC18", () =>
            {
                var h = new Held(("a", "1.2"), ("b", "1.2"), ("old", "1.1"));
                h.H.IsAuthority = false;
                h.Run("print('host', p:anchor()) print('host2', p:release())");
                Said(h.M.Rig, "host false not the host");
                Said(h.M.Rig, "host2 false not the host");
                h.H.IsAuthority = true;
                h.Run("print('far', p:anchor(position.new(1e9, 0, 0)))");
                Said(h.M.Rig, "far false position out of range");
                var ended = Open(h.M.Pack("a"), "ended");
                ended.Ended = true;
                In(h.M.Rig, h.M.Pack("a"), ended, "p = players.all()[2] print('ended', p:anchor())");
                Said(h.M.Rig, "ended false the mode or script has ended");
                h.M.Rig.Approved.Remove("a/players.control");
                h.Run("print('denied', p:anchor())");
                Said(h.M.Rig, "denied false not allowed");
                h.Run("log.info('old', p.anchor, p.release)", "old");
                Said(h.M.Rig, "old nil nil");

                h.H.TeleportsNow = false;
                for (int i = 0; i < 4; i++)
                {
                    h.Run("go(1)");
                    h.Run("go(2)", "b");
                }
                h.M.Rig.Approved.Add("a/players.control");
                h.Calls();
                h.Run("print('full', p:anchor(position.new(10, 0, 0))) print('free', p:release())");
                Said(h.M.Rig, "full false too many at once");
                Check.Equal("", h.Calls(), "a refused hold");
                return "the reasons";
            });

            Add(list, "AC19", () =>
            {
                // They cross the area before the first look after the move starts, or right before it ends.
                foreach (var early in new[] { true, false })
                {
                    var h = new Held();
                    h.H.TeleportsNow = false;
                    h.Run("local a = areas.circle(position.new(8, 2, 3), 1) a.entered:connect(function() print('entered') end)");
                    h.For(1);
                    h.Run("p:anchor(position.new(14, 2, 3))");
                    if (!early) h.For(1);
                    h.H.Place(2, 14, 2, 3);
                    if (early) h.For(1);
                    h.M.Answer();
                    h.For(1);
                    Check.That(!h.M.Rig.Host.Logs.Any(l => l.EndsWith("] entered")), (early ? "start" : "end") + ": " + Lines(h.M.Rig));
                }
                return "a hold's move isn't a path";
            });

            Add(list, "AC20", () =>
            {
                // Map Overlay's things, as far as the two scripts of plan-120-modes.md use them.
                const string things =
                    "local goals = {} " +
                    "local function signal() local s = {} function s:connect(f) goals[#goals + 1] = f end return s end " +
                    "local function thing() return { position = position.new(10, 2, 3), move_back = function() return true end, " +
                    "  area = { object_entered = signal(), object_left = { connect = function() end }, contains = function() return true end } } end " +
                    "local things = { need = thing, named = function(n) local x = n:find('Red') and 20 or 30 " +
                    "  return { position.new(x, 2, 3), position.new(x, 2, 6) } end } " +
                    "local function use() return things end ";
                const string football = things + @"
local ball = things.need('Match ball')
local red, blue, playing
local function new_team(name, paint) return { name = name, color = paint, starts = things.named(name .. ' start'), players = {}, goals = 0 } end
local function ball_back() playing = false while not ball:move_back() do task.wait(0.5) end playing = true end
local function kick_off() players.teleport(red.starts, red.players) players.teleport(blue.starts, blue.players) ball_back() end
local function goal_for(team)
  if not playing then return end
  playing = false
  team.goals = team.goals + 1
  players.banner('Goal for ' .. team.name .. '! ' .. red.goals .. ' : ' .. blue.goals)
  task.wait(4)
  kick_off()
end
modes.register{ id = 'm', on_start = function()
  red, blue, playing = new_team('Red', color.red), new_team('Blue', color.blue), false
  players.joined:connect(function(player)
    local team = #red.players <= #blue.players and red or blue
    table.insert(team.players, player)
    player:tint(team.color)
  end)
  things.need('Red goal').area.object_entered:connect(function() goal_for(blue) end)
  things.need('Blue goal').area.object_entered:connect(function() goal_for(red) end)
  things.need('Field').area.object_left:connect(function() if playing then ball_back() end end)
  task.wait(1)
  kick_off()
  task.spawn(function() while true do task.wait(6) task.spawn(goals[1]) end end)
  while red.goals < 5 and blue.goals < 5 do task.wait(1) end
  print('over', red.goals, blue.goals)
  modes.stop((red.goals > blue.goals and 'Red' or 'Blue') .. ' wins')
end }";
                const string hide = things + @"
local field, waiting = things.need('Field').area, things.need('Seeker waits')
local function found(hider, seekers)
  if not field:contains(hider) then return true end
  for _, seeker in ipairs(seekers) do
    if seeker:distance_to(hider) < 2 then return true end
  end
  return false
end
modes.register{ id = 'm', on_start = function()
  local hiding = players.all()
  if #hiding < 2 then return false, 'Hide and seek needs two players' end
  local first = table.remove(hiding, math.random(#hiding))
  local seekers = { first }
  first:tint(color.red)
  first:anchor(waiting.position)
  players.banner('Hide! ' .. first.name .. ' comes in 30 seconds')
  task.wait(30)
  first:release()
  local stop = time.now() + 300
  while #hiding > 0 and time.now() < stop do
    for i = #hiding, 1, -1 do
      local hider = hiding[i]
      if not hider.is_valid then
        table.remove(hiding, i)
      elseif found(hider, seekers) then
        table.remove(hiding, i)
        table.insert(seekers, hider)
        hider:tint(color.red)
        players.banner(hider.name .. ' is found and seeks too. ' .. #hiding .. ' left')
      end
    end
    task.wait(0.2)
  end
  print('over', #hiding)
  players.banner(#hiding > 0 and 'The hiders win!' or 'Everyone is found!')
  modes.stop('The round is over')
end }";

                Held Play(string main)
                {
                    var h = new Held();
                    h.H.AddPlayer(3, "Cat", false);
                    h.H.Looks[3] = new HoldLook(false, false, false);
                    h.M.Rig.Approved.Add("case/players.control");
                    h.M.Rig.Load12("case", main, Permits("players.control"));
                    h.M.Rig.S.RequestMode("case:m");
                    h.M.Rig.Run(3);
                    return h;
                }

                var game = Play(football);
                game.For(70);
                Said(game.M.Rig, "over 0 5");
                Check.Equal("", game.M.Rig.LastErrors(), "football");

                game = Play(hide);
                game.For(29.8);
                Check.That(!game.H.HoldCalls.Any(c => c.StartsWith("let go")), "the seeker was let go early");
                game.For(0.4);
                Check.Equal(1, game.H.HoldCalls.Count(c => c.StartsWith("let go")), "after 30 s");
                game.H.Place(2, 10, 2, 3);
                game.H.Place(3, 10, 2, 3);
                game.For(1);
                Said(game.M.Rig, "over 0");
                Check.Equal("", game.M.Rig.LastErrors(), "hide and seek");
                return "both play to the end";
            });

            Add(list, "AC21", () =>
            {
                var h = new Held();
                h.H.TeleportsNow = false;
                h.M.Rig.Approved.Add("case/players.control");
                h.M.Rig.Load12("case", "modes.register{ id='m', on_start=function() players.all()[2]:anchor(position.new(10, 0, 0)) end, " +
                    "on_stop=function() players.all()[2]:teleport(position.new(30, 0, 0)) end }", Permits("players.control"));
                h.M.Rig.S.RequestMode("case:m");
                h.M.Rig.Run(3);
                h.Arrive();
                h.Calls();
                h.M.Rig.S.RequestMode("none");
                h.M.Rig.Run(3);
                Check.Equal("teleport 2, let go 2", h.Calls(), "the end");
                h.Arrive();
                h.For(2);
                Check.Equal("10 30", h.M.Asked, "asked");
                Check.Equal("", h.Calls(), "held at home");
                return "sent home in on_stop, not held there";
            });

            Add(list, "AC22", () =>
            {
                // The place is where the feet are, a metre under the body here.
                var h = new Held();
                h.Run("p:anchor()");
                h.For(0.6);
                h.H.Place(2, 6, 2, 3);
                h.For(0.6);
                Check.Equal("2 1 3", string.Join(" ", h.H.Teleports.Select(t => t.X + " " + t.Y + " " + t.Z)), "put back");

                h = new Held();
                h.Lie(true);
                h.Run("p:anchor()");
                Check.Equal(1f, h.H.Teleports[0].Y, "lying");

                h = new Held();
                h.Anchor(10);
                h.H.Place(2, 50, 5, 0);
                h.For(0.6);
                h.H.Place(2, 52, 5, 0);
                h.For(0.6);
                Check.Equal(4f, h.H.Teleports.Last().Y, "the new place, far off");

                h = new Held();
                h.H.FeetThrows = true;
                h.Run("p:anchor()");
                h.For(2);
                Check.Equal("keys off 2", h.Calls(), "feet that can't be read");
                return "feet, not the body's middle";
            });

            Add(list, "AC23", () =>
            {
                // Dead for longer than the wait for a place: the new body falls first.
                var h = new Held();
                h.H.States[(2, PlayerState.Dead)] = true;
                h.Run("p:anchor()");
                h.For(7);
                h.H.States[(2, PlayerState.Dead)] = false;
                h.Calls();
                h.Fall(2, 0.1f);
                Check.That(!h.Calls().Contains("stand"), "stood in the air after dying");
                h.For(1.1);
                Check.That(h.Calls().Contains("stand 2"), "never stood");

                // The same out of a seat.
                h = new Held();
                h.Run("p:anchor()");
                h.Sit(true);
                h.For(7);
                h.Sit(false);
                h.Calls();
                h.Fall(2, 0.1f);
                Check.That(!h.Calls().Contains("stand"), "stood in the air out of a seat");
                h.For(1.1);
                Check.That(h.Calls().Contains("stand 2"), "never stood after the seat");
                return "the wait starts with the body";
            });

            Add(list, "AC24", () =>
            {
                // teleport(20), then anchor(10); they die before the second move.
                var h = new Held();
                h.H.TeleportsNow = false;
                h.Run("p:teleport(position.new(20, 0, 0)) p:anchor(position.new(10, 0, 0))");
                h.Arrive();
                h.For(0.1);
                Check.Equal("20 10", h.M.Asked, "asked");
                h.M.Answer("Dead");
                h.H.TeleportsNow = true;
                h.H.BodyIds[2] = 2;
                h.For(0.6);
                Check.Equal("20 10 10", h.M.Asked, "the new body");
                return "the anchor's place, not the teleport's";
            });

            Add(list, "AC25", () =>
            {
                // The game acts some frames after it was asked and answers later still: a look falls on both sides.
                var h = new Held();
                h.H.TeleportsNow = false;
                h.Run("local a = areas.circle(position.new(8, 1, 3), 1) a.entered:connect(function() print('entered') end) " +
                    "a.left:connect(function() print('left') end)");
                h.For(1);
                h.Run("p:teleport(position.new(14, 1, 3))");
                h.For(0.3);
                h.H.Place(2, 14, 2, 3);
                h.For(0.3);
                h.M.Answer();
                h.For(1);
                Check.That(!h.H.Logs.Any(l => l.EndsWith("] entered") || l.EndsWith("] left")), Lines(h.M.Rig));

                // Later they run back through it.
                h.H.Place(2, 2, 2, 3);
                h.For(0.3);
                Check.Equal(1, h.H.Logs.Count(l => l.EndsWith("] entered")), "on their own way");
                return "a teleport isn't a path";
            });

            Add(list, "AC26", () =>
            {
                // What listens to the queue fails: the script has its answer, and the player's next move goes out.
                var m = new Movers(("a", "1.2"));
                bool starting = true;
                m.Rig.S.Moves.Starting += (id, move) => { if (starting) throw new InvalidOperationException("starting"); };
                m.Rig.S.Moves.Finished += (id, move, why) => throw new InvalidOperationException("finished");
                m.Run("a", "print('sent', go(1))");
                Said(m.Rig, "sent false not available right now");
                Check.That(!m.Rig.S.Moves.Busy(2), "the queue is stuck");
                starting = false;
                m.Run("a", "go(2)");
                m.Answer();
                Check.Equal("2 true nil", m.Done, "answers");
                Check.That(!m.Rig.S.Moves.Busy(2), "still in the queue");
                return "answered once, queue empty";
            });

            Add(list, "MQ15", () =>
            {
                // A respawn that never went out doesn't make on_stop's own one too soon.
                var rig = new Rig();
                rig.Host.AddPlayer(2, "Bob", false);
                rig.Approved.Add("case/players.control");
                rig.Load12("case", "local p = players.all()[2] modes.register{ id='m', on_start=function() " +
                    "p:teleport(position.new(1, 0, 0)) p:respawn() modes.stop() end, " +
                    "on_stop=function() print('home', p:respawn(position.new(9, 0, 0))) end }", Permits("players.control"));
                rig.S.RequestMode("case:m");
                rig.Run(3);
                Said(rig, "home true");
                rig.Host.Moves.Last()(null);
                rig.Run(3);
                Check.Equal("9", string.Join(" ", rig.Host.Respawns.Select(r => r.At?.X)), "respawned");
                return "nobody forgotten";
            });

            Add(list, "LH1", () =>
            {
                // The self-test's pack and the lines section LH types.
                var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
                try
                {
                    TestPacks.WriteHold(root);
                    var rig = new Rig { OldNamesOnPurpose = true }; // the self-test's packs move to print in piece S
                    var host = rig.Host;
                    host.AddPlayer(2, "Bob", false);
                    foreach (var p in host.PlayerList) host.Looks[p.Id] = new HoldLook(false, false, true);
                    host.TeleportsNow = host.TeleportsMove = true;
                    rig.Approved.Add(TestPacks.Hold + "/players.control");
                    Check.That(rig.Start(new FolderSource(root).List().Single()) != null, "didn't start: " + rig.Last.Reason);
                    rig.Run(3);
                    void Type(string line)
                    {
                        var answer = rig.S.Commands.Run(line.Split(' '), 1, false, true, out bool error);
                        Check.That(!error, line + ": " + answer);
                        rig.Run(3);
                        Check.Equal("", rig.LastErrors(), line);
                    }
                    Type("hold anchor 2 10 0 0 90");
                    Said(rig, "anchor true");
                    Check.Equal(90f, host.Teleports.Single().Yaw, "yaw");
                    Type("hold release 2");
                    Said(rig, "release true");
                    Type("hold twice 2 3 0 0 4 0 0");
                    Check.Equal("10 3 4", string.Join(" ", host.Teleports.Select(t => t.X)), "twice");
                    Type("hold body 2");
                    Said(rig, "body 1");
                    for (int i = 0; i < 2; i++)
                    {
                        host.HoldCalls.Clear();
                        rig.S.RequestMode(TestPacks.HoldMode);
                        rig.Run(3);
                        Check.Equal(host.PlayerList.Count, host.HoldCalls.Count(c => c.StartsWith("keys off")), "held by the mode");
                        Type(i == 0 ? "hold stop" : "holdbanners");
                        Check.Equal(host.PlayerList.Count, host.HoldCalls.Count(c => c.StartsWith("let go")), "let go");
                        Check.That(rig.S.ActiveMode == null, "the mode still runs");
                    }
                    rig.Run((int)(20 / Rig.FrameSeconds));
                    Check.Equal("Hold banner 6", host.Banners.Last().Text, "the last banner");
                    return "every line runs";
                }
                finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
            });

            Add(list, "NW1", () =>
            {
                // The self-test's pack of sections NA, NS and NM, and the lines they type.
                var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
                try
                {
                    TestPacks.WriteNew(root);
                    var rig = new Rig { OldNamesOnPurpose = true }; // the self-test's packs move to print in piece S
                    var host = rig.Host;
                    host.AddPlayer(2, "Bob", false);
                    host.TeleportsNow = host.TeleportsMove = true;
                    foreach (var grant in new[] { "players.control", "world.spawn", "world.weather" }) rig.Approved.Add(TestPacks.New + "/" + grant);
                    Check.That(rig.Start(new FolderSource(root).List().Single()) != null, "didn't start: " + rig.Last.Reason);
                    rig.Run(3);
                    void Type(string line)
                    {
                        var answer = rig.S.Commands.Run(line.Split(' '), 1, false, true, out bool error);
                        Check.That(!error, line + ": " + answer);
                        rig.Run(3);
                        Check.Equal("", rig.LastErrors(), line);
                    }
                    var ids = host.PlayerList.Select(p => p.Id.ToString()).ToArray();
                    Type("nw list 3 0 0 -3 0 0 " + ids[0] + " " + ids[1]);
                    Said(rig, "list true");
                    Check.Equal(2, host.Teleports.Count, "list");
                    Type("nw go " + ids[1] + " 5 0 0");
                    Type("nw area 0 0 2");
                    Type("nw area 1 1 0.5");
                    Type("nw unarea");
                    foreach (var kind in new[] { "flag", "beach_ball", "golf_cart" }) Type("nw spawn " + kind + " 1 0 1");
                    Type("nw clear");
                    Type("nw sky 12");
                    rig.S.RequestMode(TestPacks.SkyMode);
                    rig.Run((int)(8 / Rig.FrameSeconds));
                    Check.That(rig.S.ActiveMode != null, "the sky mode doesn't run");
                    Check.Equal("", rig.LastErrors(), "sky mode");
                    rig.S.RequestMode("none");
                    rig.Run(3);
                    return "every line runs";
                }
                finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root, true); }
            });
        }
    }
}
