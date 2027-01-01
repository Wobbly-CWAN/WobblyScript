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
                    return rig.Start(Rig.Dir("p", "", runtime: version)) != null ? "loads" : rig.Last.Reason;
                }
                foreach (var version in new[] { "0.1", "1.1", "1.1.9" }) Check.Equal(TooOld(version), Reason(version), version);
                Check.Equal("loads", Reason("1.2"), "1.2");
                Check.Equal("loads", Reason("1.2.0"), "1.2.0");
                Check.Equal("loads", Reason("1.2.0.0"), "1.2.0.0");
                Check.Equal("needs WobblyScript 9.0 or newer", Reason("9.0"), "9.0");
                Check.Equal("\"wobblyscript\" must be a version like \"1.2\"", Reason("x"), "x");
                return "";
            });

            Add(list, "OP4", () =>
            {
                var rig = new Rig();
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts",
                    Rig.Dir("good", "print('good runs')"), Rig.Dir("old", "print('old runs')", runtime: "1.1")));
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
                var dir = Rig.Dir("p", "print('updated runs')", runtime: "1.1");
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

                // What a host stored for Vote Kick 1.1.1, its settings and the tick, counts for the new one.
                var g = new VoteGame(3, null, "starters=host", "needed=all", "min_players=3", "seconds=45", "guest=pc");
                Says(g.Rig, g.Pack, "table.concat({ settings.starters, settings.needed, settings.min_players, settings.seconds, settings.guest }, ' ')",
                    "host all 3 45 pc");
                g.Cmd(0, "votekick P1");
                g.Emote(0, true);
                g.Emote(2, true);
                Check.Equal(1, g.Ht.Kicks.Count, "the tick: " + g.Heard.LastOrDefault());
                return "";
            });

            Add(list, "OP6", () =>
            {
                PackDir Bundled(string runtime)
                {
                    var dir = Rig.Dir("tag", "print('bundled runs')", runtime: runtime);
                    dir.Bundled = true;
                    return dir;
                }
                PackRegistry Scan(Rig rig, string users, PackDir bundled)
                {
                    var registry = new PackRegistry(rig.Host, new MemorySource("scripts", Rig.Dir("tag", "print('user runs')", runtime: users)),
                        new MemorySource("bundled", bundled));
                    registry.Scan();
                    return registry;
                }

                var old = new Rig();
                var packs = Scan(old, "1.1", Bundled("1.2"));
                var counted = packs.Get("tag");
                Check.That(counted.Dir.Bundled, "the old copy counts");
                old.S.StartPack(counted, Side.Server, SessionKind.Offline);
                old.Idle();
                Check.That(old.Host.Logged("bundled runs") && !old.Host.Logged("user runs"), old.LastErrors());
                var skipped = packs.Packs.Single(p => p.State == PackState.Duplicate);
                Check.Equal(TooOld("1.1") + "; the copy that comes with WobblyScript is used instead", skipped.Reason, "old copy's reason");
                Check.Equal(1, old.Host.LogCount("pack 'tag' is in bundled/tag and in scripts/tag; the second copy is skipped"), "warning; " + string.Join("\n", old.Host.Logs));

                var both = Scan(new Rig(), "1.1", Bundled("1.1")).Get("tag");
                Check.That(!both.Dir.Bundled && both.State == PackState.Refused, "a refused bundled copy took over");
                Check.That(!Scan(new Rig(), "1.2", Bundled("1.2")).Get("tag").Dir.Bundled, "a 1.2 copy of the player's lost");
                return "";
            });

            Add(list, "OP7", () =>
            {
                var rig = new Rig();
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts",
                    Rig.Dir("old", "", runtime: "1.1"), Rig.Dir("new", "", runtime: "9.0")));
                string line = "[old] refused: " + TooOld("1.1") + ". Authors: what changed is at " + Limits.ChangesUrl;
                for (int i = 0; i < 3; i++) registry.Scan();
                Check.Equal(1, rig.Host.LogCount(line), "after three scans");
                registry.Scan(newWorld: true);
                Check.Equal(2, rig.Host.LogCount(line), "after a new world");

                var old = registry.Get("old");
                Check.Equal("old can't run: " + TooOld("1.1"), old.FeedLine(false), "offline");
                Check.Equal("old can't run in this game: " + TooOld("1.1"), old.FeedLine(true), "hosted");
                var newer = registry.Get("new");
                Check.Equal(null, newer.FeedLine(false), "another refusal offline");
                Check.Equal("new can't run in this game: needs WobblyScript 9.0 or newer", newer.FeedLine(true), "another refusal hosted");
                return "";
            });

            Add(list, "OP8", () =>
            {
                var rig = new Rig();
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts", Rig.Dir("old", "", runtime: "1.1")),
                    new MemorySource("more", Rig.Dir("old", "")));
                registry.Scan();
                var draft = new HostDraft();
                draft.Load("old", "old:m");
                Check.That(draft.Ticked(registry.Get("old")), "the refused pack's tick");
                Check.That(!draft.Ticked(registry.Packs.Single(p => p.State == PackState.Duplicate)), "the skipped copy is ticked");
                Check.Equal("old:m", draft.LostMode(new[] { "none" }), "its mode");
                Check.Equal(null, draft.LostMode(new[] { "none", "old:m" }), "an offered mode");

                draft.SetPack("old", false);
                Check.That(!draft.Ticked(registry.Get("old")), "still ticked");
                Check.Equal(null, draft.LostMode(new[] { "none" }), "the mode went with the tick");
                return "";
            });

            Replacing(list);
        }

        // HB: the row of a bundled pack that a newer copy of the player's replaces is left out of the windows.
        private static void Replacing(List<GateCase> list)
        {
            PackDir Copy(string version, bool bundled = false)
            {
                var dir = Rig.Dir("tag", "");
                dir.Bundled = bundled;
                dir.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(
                    Rig.Manifest("tag").Replace("\"0.1.0\"", "\"" + version + "\""));
                return dir;
            }
            // The sources in the game's order; a null copy is a folder without the pack. Returns the rows as the windows have them.
            string Rows(Rig rig, PackDir dev, PackDir scripts, string bundled = "1.0.0")
            {
                PackDir[] Of(PackDir d) => d == null ? new PackDir[0] : new[] { d };
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts-dev", Of(dev)),
                    new MemorySource("scripts", Of(scripts)), new MemorySource("bundled", Copy(bundled, true)));
                registry.Scan();
                registry.Scan();
                return string.Join(" + ", registry.Packs.Where(p => !p.Replaced).Select(p =>
                    (p.Dir.Bundled ? "bundled " : "own ") + p.Manifest?.Version + (p.State == PackState.Off ? "" : " " + p.State)));
            }

            Add(list, "HB1", () =>
            {
                var rig = new Rig();
                Check.Equal("own 1.1.0", Rows(rig, null, Copy("1.1.0")), "the rows");
                Check.Equal(1, rig.Host.LogCount("Info pack 'tag' 1.1.0 in CWAN/scripts is used instead of the 1.0.0 that comes with WobblyScript"),
                    "the line, once; " + string.Join("\n", rig.Host.Logs));
                Check.Equal(0, rig.Host.LogCount("the second copy is skipped"), "the warning");
                return "";
            });

            Add(list, "HB2", () =>
            {
                var rig = new Rig();
                var registry = new PackRegistry(rig.Host, new MemorySource("scripts", Copy("1.0.0")),
                    new MemorySource("bundled", Copy("1.0.0", true)));
                registry.Scan();
                Check.Equal("own 1.0.0 + bundled 1.0.0 Duplicate", Rows(rig, null, Copy("1.0.0")), "the rows");
                Check.Equal("Also installed at scripts/tag; this copy is skipped",
                    registry.Packs.Single(p => p.State == PackState.Duplicate).Reason, "the grey row's reason");
                return "";
            });

            Add(list, "HB3", () =>
            {
                Check.Equal("own 0.9.0 + bundled 1.0.0 Duplicate", Rows(new Rig(), null, Copy("0.9.0")), "the rows");
                return "";
            });

            Add(list, "HB4", () =>
            {
                var broken = Copy("1.1.0");
                broken.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes("{");
                Check.Equal("own  Refused + bundled 1.0.0 Duplicate", Rows(new Rig(), null, broken), "a manifest that can't be read");
                var newer = Copy("1.1.0");
                newer.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(Rig.Manifest("tag", runtime: "9.0"));
                Check.Equal("own  Refused + bundled 1.0.0 Duplicate", Rows(new Rig(), null, newer), "a refused one");
                return "";
            });

            Add(list, "HB5", () =>
            {
                var rig = new Rig();
                Check.Equal("own 1.1.0", Rows(rig, Copy("1.1.0"), null), "newer in scripts-dev");
                Check.That(rig.Host.Logged("pack 'tag' 1.1.0 in CWAN/scripts-dev is used instead of"), string.Join("\n", rig.Host.Logs));
                // Between two of the player's own copies nothing is hidden.
                Check.Equal("own 1.2.0 + own 1.1.0 Duplicate", Rows(new Rig(), Copy("1.2.0"), Copy("1.1.0")), "with one in scripts too");
                return "";
            });

            Add(list, "HB6", () =>
            {
                Check.Equal("own 1.1.0 + bundled 1.1.0.0 Duplicate", Rows(new Rig(), null, Copy("1.1.0"), "1.1.0.0"), "1.1.0 against 1.1.0.0");
                Check.Equal("own 1.1.0.0 + bundled 1.1.0 Duplicate", Rows(new Rig(), null, Copy("1.1.0.0"), "1.1.0"), "1.1.0.0 against 1.1.0");
                return "";
            });
        }
    }
}
