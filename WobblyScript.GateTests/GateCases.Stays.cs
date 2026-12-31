using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // One player is one stay: a number never comes back while the game runs, and every handle goes by the number.
    internal static partial class GateCases
    {
        private const string CameBack = " came back after its player left";

        // A pack of each API, 1.1 and 1.2, each in a rig of its own, that looks at the players only when the case says so.
        private static IEnumerable<(string Api, Rig Rig, PackRuntime Pack)> Stayers(string main = "", string extra = "",
            System.Action<Rig> before = null)
        {
            foreach (var api in new[] { "1.1", "1.2" })
            {
                var rig = new Rig();
                before?.Invoke(rig);
                rig.Host.AddPlayer(2, "Bob", false);
                // main is the pack's code: a 1.1 pack runs it in an add-on, a 1.2 pack at the top of main.lua.
                var pack = rig.Start(Rig.Dir12("stays", api == "1.1" && main != "" ? Rig.AddOn(main) : main, extra, api));
                Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                rig.Idle();
                rig.PollEvery = int.MaxValue;
                yield return (api, rig, pack);
            }
        }

        private static void Stays(List<GateCase> list)
        {
            Add(list, "ST12-1", () =>
            {
                foreach (var (api, rig, pack) in Stayers())
                {
                    bool old = api == "1.1";
                    string valid = old ? "p.valid()" : "p.is_valid", position = old ? "p.position()" : "p.position",
                        move = old ? "p.teleport(1, 2, 3)" : "p:teleport(position.new(1, 2, 3))";
                    Says(rig, pack, "p = players.find('2') return " + valid, "true", api);
                    rig.Host.RemovePlayer(2);
                    rig.Host.AddPlayer(3, "Cara", false);
                    foreach (var when in new[] { "before", "after" })
                    {
                        if (when == "after") rig.Diff.Poll(rig.S, rig.Host);
                        var at = api + " " + when + " the look";
                        Says(rig, pack, "return " + valid, "false", at);
                        Says(rig, pack, "return " + position + " == nil", "true", at);
                        Says(rig, pack, "local ok, why = " + move + " return why", "player left", at);
                        Says(rig, pack, "return p.name", "Bob", at);
                        Says(rig, pack, "return p == players.find('3')", "false", at);
                        Says(rig, pack, "return players.find('3').name", "Cara", at);
                        Check.Equal(0, rig.Host.Teleports.Count, at + ": teleports");
                    }
                }
                return "";
            });

            Add(list, "ST12-2", () =>
            {
                const string main = "who = players.joined and use('test.who') or use('test.who', 1) local function f(p) joined = p end " +
                    // One script for both: a 1.1 pack has no players.joined, and a 1.2 pack no events.on.
                    "if players.joined then players.joined:connect(f) else events.on('player_joined', f) end";
                void Module(Rig rig) => rig.Module("test.who").Function("two", c => c.Return(ScriptValue.PlayerWithId(2)));
                foreach (var (api, rig, pack) in Stayers(main, ", \"uses\": { \"test.who\": 1 }", Module))
                {
                    // Bob was there at the first look, so he leaves and comes under a new number to be announced.
                    rig.Host.AddPlayer(4, "Dan", false);
                    rig.Diff.Poll(rig.S, rig.Host);
                    rig.Idle();
                    Says(rig, pack, "return joined.name", "Dan", api);
                    Says(rig, pack,
                        "local a, b, c, d = players.all()[3], players.find('Dan'), joined, players.find('4') " +
                        "local t = {} t[a] = 1 t[b] = (t[b] or 0) + 1 t[c] = (t[c] or 0) + 1 t[d] = (t[d] or 0) + 1 " +
                        "local n = 0 for _ in pairs(t) do n = n + 1 end " +
                        "return tostring(a == b and b == c and c == d) .. ' ' .. n .. ' ' .. t[a]", "true 1 4", api);
                    Says(rig, pack,
                        "local a, b = players.all()[2], who.two() local t = { [a] = 1 } return tostring(a == b) .. ' ' .. tostring(t[b])",
                        "true 1", api + " from a module");
                    Says(rig, pack,
                        "local a, b = players.find('2'), players.find('4') local t = { [a] = 1 } return tostring(a == b) .. ' ' .. tostring(t[b])",
                        "false nil", api + " two players");
                }
                return "";
            });

            Add(list, "ST12-3", () =>
            {
                foreach (var (api, rig, pack) in Stayers())
                {
                    void Look() => rig.Diff.Poll(rig.S, rig.Host);
                    int Lines() => rig.Host.Logs.Count(l => l.Contains(CameBack));
                    void Leave()
                    {
                        rig.Host.RemovePlayer(2);
                        Look();
                    }
                    void Back()
                    {
                        rig.Host.AddPlayer(2, "Bob", false);
                        Look();
                        Look();
                    }

                    rig.Host.AddPlayer(3, "Cara", false);
                    Look();
                    Leave();
                    rig.Host.AddPlayer(4, "Dan", false);
                    Look();
                    Check.Equal(0, Lines(), api + ": new numbers");
                    Back();
                    // The looks that follow don't count it again: LogOnce would sum them up.
                    rig.Host.Time += 60;
                    rig.Run(2);
                    Check.That(!rig.Host.Logs.Any(l => l.Contains("more times")), api + ": " + rig.LastErrors());
                    Leave();
                    Back();
                    Check.Equal(1, Lines(), api + ": back twice");
                    Check.Equal("Error player number 2" + CameBack +
                        "; scripts may take the new player for the old one. Please report this.",
                        rig.Host.Logs.Single(l => l.Contains(CameBack)), api + ": the line");
                    // A new world forgets who is there, not who left; the first look in it counts too.
                    Leave();
                    rig.Diff.Reset();
                    rig.S.UnloadAll("test");
                    rig.Host.Logs.Clear();
                    Back();
                    Check.Equal(1, Lines(), api + ": back after a reset");
                }
                return "";
            });
        }

        // What a piece of code returns, as text.
        private static void Says(Rig rig, PackRuntime pack, string code, string wanted, string what)
        {
            var result = rig.Eval(pack, code);
            Check.That(result != null, what + ", " + code + ": " + rig.LastErrors());
            Check.Equal(wanted, result.ToPrintString(), what + ", " + code);
        }
    }
}
