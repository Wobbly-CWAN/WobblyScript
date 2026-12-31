using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Packs made for WobblyScript 1.0 and 1.1 are refused. OP1, with the released packs themselves, is in Fixtures12.
    internal static partial class GateCases
    {
        private static string TooOld(string version) =>
            "made for WobblyScript " + version + ", and scripts changed in 1.2: look for a newer version of this pack";

        private static PackDir WithManifest(PackDir dir, string json)
        {
            dir.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(json);
            return dir;
        }

        static partial void OldPacks(List<GateCase> list)
        {
            Add(list, "OP2", () =>
            {
                const string head = "{ \"id\": \"old\", \"version\": \"1.0\", \"wobblyscript\": \"1.1\"";
                foreach (var rest in new[]
                {
                    ", \"name\": \"Old\", \"grants\": 5 }",
                    " }",
                    ", \"name\": \"Old\", \"modes\": 3 }",
                    ", \"name\": \"Old\", \"grants\": [\"world.spawn\"], \"entry\": \"main.lua\", " +
                        "\"settings\": [{ \"id\": \"round-time\" }] }",
                })
                {
                    PackSource.ReadManifest(WithManifest(Rig.Dir("old", ""), head + rest), out var error);
                    Check.Equal(TooOld("1.1"), error, rest);
                }
                return "";
            });

            Add(list, "OP3", () =>
            {
                string Reason(string version)
                {
                    var rig = new Rig();
                    return rig.Start(Rig.Dir12("p", "", runtime: version)) != null ? "loads" : rig.Last.Reason;
                }
                foreach (var version in new[] { "0.1", "1.1", "1.1.9" }) Check.Equal(TooOld(version), Reason(version), version);
                Check.Equal("loads", Reason("1.2"), "1.2");
                Check.Equal("loads", Reason("1.2.0"), "1.2.0");
                Check.Equal("needs WobblyScript 9.0 or newer", Reason("9.0"), "9.0");
                Check.Equal("\"wobblyscript\" must be a version like \"1.2\"", Reason("x"), "x");
                return "";
            });

            Add(list, "OP4", () =>
            {
                var rig = new Rig();
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts",
                    Rig.Dir12("good", "print('good runs')"), Rig.Dir12("old", "print('old runs')", runtime: "1.1")));
                registry.Scan();
                var picks = HostPicks.Parse("good,old", "none");
                foreach (var id in picks.Packs) rig.S.StartPack(registry.Get(id), Side.Server, SessionKind.Offline);
                rig.Idle();
                Check.That(rig.Host.Logged("good runs") && !rig.Host.Logged("old runs"), rig.LastErrors());
                var old = registry.Get("old");
                Check.That(old != null && old.State == PackState.Refused, "not listed as refused");
                Check.Equal(TooOld("1.1"), old.Reason, "reason");
                // What the host window keeps of the picks when it saves them.
                Check.Equal("good,old", string.Join(",", picks.Packs.Where(id => registry.Get(id) != null)), "picks");
                return "";
            });

            Add(list, "OP5", () =>
            {
                var rig = new Rig();
                var dir = Rig.Dir12("p", "print('updated runs')", runtime: "1.1");
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts", dir));
                registry.Scan();
                registry.Get("p").Enabled = true;
                Check.Equal(PackState.Refused, registry.Get("p").State, "before the update");

                WithManifest(dir, Rig.Manifest("p", runtime: "1.2"));
                rig.S.UnloadAll("reload");
                registry.Scan(newWorld: true);
                var updated = registry.Get("p");
                Check.That(updated.Enabled, "the tick is gone");
                rig.S.StartPack(updated, Side.Server, SessionKind.Offline);
                rig.Idle();
                Check.That(rig.Host.Logged("updated runs") && updated.State == PackState.Running, updated.Reason + " " + rig.LastErrors());
                return "";
            });
        }
    }
}
