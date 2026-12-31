using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // player, area and object as a pack of 1.2 sees them.
    internal static partial class GateCases
    {
        // What every kind has in slice 1, with the type a script reads. p, a and o are globals of the pack.
        private static readonly (string Kind, string Var, string Members)[] Kinds12 =
        {
            ("player", "p", "id:string name:string is_on_host_pc:boolean is_host:boolean is_valid:boolean is_dead:boolean " +
                "is_knocked_out:boolean is_seated:boolean is_in_water:boolean position:userdata body_position:userdata teleport:function banner:function " +
                "respawn:function free_spots:function tint:function shake:function has_permission:function hide_outfit:function show_outfit:function distance_to:function"),
            ("area", "a", "is_valid:boolean contains:function players:function remove:function"),
            ("object", "o", "kind:string is_vehicle:boolean is_valid:boolean position:userdata teleport:function " +
                "remove:function anchor:function release:function distance_to:function"),
        };

        private const string Spawn12 = "world.spawn('flag', position.new(0, 0, 0))";
        private const string Circle12 = "areas.circle(position.new(0, 0, 0), 5)";

        // A 1.2 pack with a player, an area and an object kept as p, a and o by an add-on that stays.
        private static (Rig, PackRuntime) Kept12()
        {
            var rig = new Rig();
            rig.Approved.Add("kept/world.spawn");
            foreach (var what in new[] { PlayerState.Dead, PlayerState.KnockedOut, PlayerState.Seated, PlayerState.InWater })
                rig.Host.States[(1, what)] = false;
            var pack = rig.Load12("kept", "p = players.all()[1] a = " + Circle12 + " o = " + Spawn12, Permits("world.spawn"));
            Check.That(pack.Info.State == PackState.Running, "not running: " + rig.LastErrors());
            Says(rig, pack, "return type(p) .. type(a) .. type(o)", "userdatauserdatauserdata", "kept");
            return (rig, pack);
        }

        private static void Players12(List<GateCase> list)
        {
            Add(list, "PL1", () =>
            {
                var (rig, pack) = Kept12();
                int count = 0;
                foreach (var (kind, var, members) in Kinds12)
                    foreach (var member in members.Split(' '))
                    {
                        var parts = member.Split(':');
                        Says(rig, pack, "return type(" + var + "." + parts[0] + ")", parts[1], kind + "." + parts[0]);
                        count++;
                    }
                Says(rig, pack, "return tostring(p) .. ' ' .. tostring(a) .. ' ' .. tostring(o)", "player#1 area#1 object#1", "as text");
                Says(rig, pack, "return tostring(p == players.all()[1]) .. tostring(o == world.objects()[1]) .. tostring(a == a) .. tostring(a == o)",
                    "truetruetruefalse", "equal");
                return count + " members";
            });

            Add(list, "PL2", () =>
            {
                var (rig, pack) = Kept12();
                Refuses(rig, pack, "local _ = p.is_deda", "player has no member 'is_deda', did you mean 'is_dead'?");
                Refuses(rig, pack, "local _ = a.contain", "area has no member 'contain', did you mean 'contains'?");
                Refuses(rig, pack, "local _ = o.kinds", "object has no member 'kinds', did you mean 'kind'?");
                foreach (var (kind, var, _) in Kinds12)
                {
                    Refuses(rig, pack, "local _ = " + var + ".zzzzzzzz", kind + " has no member 'zzzzzzzz'");
                    Refuses(rig, pack, "local _ = " + var + "[1000]", kind + " has no member '1000'");
                }
                return "";
            });

            Add(list, "PL3", () =>
            {
                var (rig, pack) = Kept12();
                int methods = 0;
                foreach (var (kind, var, members) in Kinds12)
                    foreach (var member in members.Split(' ').Where(m => m.EndsWith(":function", StringComparison.Ordinal)))
                    {
                        var name = member.Split(':')[0];
                        Refuses(rig, pack, var + "." + name + "(1, 2, 3)", null);
                        var said = rig.Eval(pack, "local ok, e = pcall(function() " + var + "." + name + "(1, 2, 3) end) return tostring(e)");
                        Check.That(said != null && said.String.Contains("call it with ':' like " + kind + ":" + name + "("),
                            kind + "." + name + ": " + said?.String);
                        methods++;
                    }
                // Another player's method with this one as its argument is no colon call either.
                rig.Host.AddPlayer(2, "Bob", false);
                Refuses(rig, pack, "local other = players.find('2') other.teleport(p, 1, 2, 3)",
                    "call it with ':' like player:teleport(...)");
                Check.Equal(0, rig.Host.Teleports.Count, "teleports");
                Check.Equal(0, rig.Host.ObjectMoves.Count, "moves");
                Check.Equal(0, rig.Host.Respawns.Count, "respawns");
                Check.Equal(1, rig.Host.AliveObjects, "objects");
                return methods + " methods";
            });

            Add(list, "PL4", () =>
            {
                var (rig, pack) = Kept12();
                rig.Host.RemovePlayer(1);
                Says(rig, pack, "return p.id .. ' ' .. p.name .. ' ' .. tostring(p.is_on_host_pc) .. ' ' .. tostring(p.is_host)",
                    "1 Alice true true", "as last seen");
                Says(rig, pack, "return tostring(p.is_valid)", "false", "is_valid");
                foreach (var state in new[] { "is_dead", "is_knocked_out", "is_seated", "is_in_water", "position" })
                    Says(rig, pack, "return type(p." + state + ")", "nil", state);
                foreach (var call in new[] { "teleport(position.new(1, 2, 3))", "respawn()", "tint(color.white)", "shake(1, 1)", "hide_outfit()", "show_outfit()" })
                    Says(rig, pack, "local ok, why = p:" + call + " return tostring(ok) .. ' ' .. tostring(why)",
                        call == "respawn()" || call == "shake(1, 1)" ? "false not allowed" : "false player left", call);
                Says(rig, pack, "local spots, why = p:free_spots(1) return tostring(spots) .. ' ' .. why", "nil player left", "free_spots");
                Says(rig, pack, "return tostring(p:has_permission('a.b'))", "false", "has_permission");
                return "";
            });

            Add(list, "PL5", () =>
            {
                var (rig, pack) = Kept12();
                foreach (var (kind, var, members) in Kinds12)
                {
                    foreach (var member in members.Split(' '))
                    {
                        var name = member.Split(':')[0];
                        Refuses(rig, pack, var + "." + name + " = 1", kind + "." + name + " can't be set");
                    }
                    Refuses(rig, pack, var + ".zzzzzzzz = 1", kind + " has no member 'zzzzzzzz'");
                }
                return "";
            });

            Add(list, "PL6", () =>
            {
                var (rig, pack) = Kept12();
                const string both = "return tostring(a.is_valid) .. ' ' .. tostring(o.is_valid)";
                Says(rig, pack, both, "true true", "at first");
                Says(rig, pack, "a:remove() return select('#', o:remove()) .. ' ' .. tostring(a.is_valid) .. ' ' .. tostring(o.is_valid)",
                    "0 false false", "removed");
                // A scope's end takes what it made.
                Says(rig, pack, "a, o = " + Circle12 + ", " + Spawn12 + " " + both, "true true", "in the scope");
                Says(rig, pack, both, "false false", "after the scope");
                var (rig2, pack2) = Kept12();
                rig2.Host.Lose(rig2.Host.Objects.Keys.Single());
                rig2.Run(120);
                Says(rig2, pack2, "return tostring(o.is_valid) .. ' ' .. type(o.position)", "false nil", "lost");
                return "";
            });
        }
    }
}
