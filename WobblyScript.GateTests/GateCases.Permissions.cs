using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // WobblyScript's own permissions (D153): GR1 a gated call without the manifest's line or the host's tick,
    // GR2 they never stop a load, what the host is asked, and no module may take their names.
    internal static partial class GateCases
    {
        private static void Permissions(List<GateCase> list)
        {
            Add(list, "GR1", () =>
            {
                const string Control = ", \"permissions\": [\"players.control\"]";
                const string NotAllowed = "false not allowed";
                var gated = new[] { "p:respawn()", "p:shake(1, 0.1)" };
                var rig = new Rig();
                Ids(rig, 2);
                var unlisted = rig.Load("unlisted", "");
                rig.Approved.Add("unlisted/players.control");       // a tick the manifest never asked for
                var unticked = rig.Load("unticked", "", Control);
                foreach (var pack in new[] { unlisted, unticked })
                {
                    In(rig, pack, Open(pack, "p"), "p = players.find('1')");
                    for (int twice = 0; twice < 2; twice++)
                        foreach (var call in gated) Says(rig, pack, call, NotAllowed);
                }
                Check.Equal(0, rig.Host.Respawns.Count + rig.Host.Shakes.Count, "game calls");
                Check.Equal(1, rig.Host.LogCount("[unlisted] player.respawn needs \"players.control\" in the manifest's \"permissions\""), "manifest line");
                Check.Equal(1, rig.Host.LogCount("[unticked] player.respawn needs \"players.control\": the host hasn't allowed \"players.control\""),
                    "host line");
                Check.Equal(2, rig.Host.LogCount("needs \"players.control\""), "one line per pack and permission");

                rig.Approved.Add("unticked/players.control");
                foreach (var call in gated) Says(rig, unticked, call, "true");
                Check.Equal(2, rig.Host.Respawns.Count + rig.Host.Shakes.Count, "game calls once ticked");
                rig.Approved.Remove("unticked/players.control");
                rig.Host.Time += 5;
                foreach (var call in gated) Says(rig, unticked, call, NotAllowed);

                // Spawning, and what a spawned thing can do: removing needs no permission.
                var spawns = rig.Load("spawns", "", Permits("world.spawn"));
                var scope = Open(spawns, "s");
                Says(rig, spawns, "select(2, world.spawn('flag', position.new(0, 0, 0)))", "not allowed");
                Says(rig, unlisted, "select(2, world.spawn('flag', position.new(0, 0, 0)))", "not allowed");
                Check.Equal(0, rig.Host.Objects.Count, "spawned without the tick");
                rig.Approved.Add("spawns/world.spawn");
                In(rig, spawns, scope, "a = world.spawn('flag', position.new(0, 0, 0))");
                Says(rig, spawns, "a:teleport(position.new(1, 1, 1))", "true");
                Says(rig, spawns, "a:anchor(), a:release()", "true true");
                rig.Approved.Remove("spawns/world.spawn");
                foreach (var call in new[] { "a:teleport(position.new(2, 2, 2))", "a:anchor()", "a:release()" }) Says(rig, spawns, call, NotAllowed);
                                Check.Equal(1, rig.Host.ObjectMoves.Count, "moved without the tick");
                Says(rig, spawns, "select('#', a:remove())", "0");
                Check.Equal(0, rig.Host.AliveObjects, "removed");
                return gated.Length + " player calls and 4 spawning ones";
            });

            Add(list, "GR3", () =>
            {
                // The config file, read as Plugin.Approval binds its entry.
                var file = new Dictionary<string, string>(StringComparer.Ordinal);
                string Text(string key) => file.TryGetValue(key, out var text) ? text : "";
                bool Allowed(string permission)
                {
                    var entry = CorePermissions.ConfigKey(HostDraft.GrantKey("p", permission));
                    return file.ContainsKey(entry) ? file[entry] == "true" : CorePermissions.StartsAllowed("p", permission, Text);
                }

                foreach (var old in new[] { "true", "false", null })
                {
                    file.Clear();
                    if (old != null) file["p/players.control"] = file["p/spawn"] = old;
                    Check.That(!Allowed("players.control"), "players.control isn't asked again after " + (old ?? "no entry"));
                    Check.Equal(old == "true", Allowed("world.spawn"), "world.spawn after " + (old ?? "no entry"));
                    Check.That(!Allowed("world.weather"), "another permission took the tick for spawn");
                }
                file["p/spawn"] = "true";
                file["p/world.spawn"] = "false";
                Check.That(!Allowed("world.spawn"), "a no given in 1.2");

                Check.Equal("p/players.control.2", CorePermissions.ConfigKey("p/players.control"), "entry");
                foreach (var key in new[] { "p/players.control", "p/world.spawn", "p/t.gate.use" })
                    Check.Equal(key, CorePermissions.GrantKey(CorePermissions.ConfigKey(key)), "back from the entry");
                return "";
            });

            Add(list, "GR2", () =>
            {
                var rig = new Rig();
                var module = rig.Module("test.grant", grant: "test.perm", label: "Do it");
                module.Function("go", c => { });
                foreach (var (name, grant) in new[] { ("players.x", "players.control"), ("world.x", "world.weather"), ("players.y", "players.rename") })
                {
                    var taken = rig.Module(name, grant: grant, label: "Mine");
                    Check.That(!taken.Registered && taken.Problem == "names starting with " + name.Split('.')[0] + ". are WobblyScript's own", name + ": " + taken.Problem);
                }

                const string Core = "\"players.control\", \"world.spawn\", \"world.weather\", \"players.rename\"";
                var none = rig.Load("none", "", ", \"permissions\": [" + Core + "]");
                Check.Equal(PackState.Running, none.Info.State, "core permissions only, none ticked");

                const string Both = ", \"permissions\": [\"world.spawn\", \"test.perm\", \"players.control\", \"nothing.here\"], \"uses\": { \"test.grant\": 1 }";
                Check.That(rig.Start(Rig.Dir("waits", "", Both)) == null && rig.Last.Reason.Contains("needs your OK: Do it"),
                    "the module's own permission still stops a load: " + rig.Last.Reason);
                rig.Approved.Add("case/test.perm");
                var pack = rig.Load("case", "", Both);
                Check.Equal(PackState.Running, pack.Info.State, "only the module's ticked");

                var asked = Grants.Asked(pack.Info.Manifest, rig.S.Modules);
                Check.Equal("test.perm,world.spawn,players.control", string.Join(",", asked.Select(a => a.Grant)), "asked");
                Check.Equal("Do it", asked[0].Label, "the module's label");
                Check.That(asked.Skip(1).All(a => a.Label == CorePermissions.Label(a.Grant)), "core labels");
                Check.Equal("nothing.here", string.Join(",", Grants.Unnamed(pack.Info.Manifest, rig.S.Modules)), "unnamed");
                Check.That(Grants.Unnamed(none.Info.Manifest, rig.S.Modules).Count == 0 && CorePermissions.IsCore("players.rename"), "players.rename");
                Check.That(!rig.Host.Logged("no installed module names the grant players"), "a core name warned as unnamed");
                return "";
            });
        }
    }
}
