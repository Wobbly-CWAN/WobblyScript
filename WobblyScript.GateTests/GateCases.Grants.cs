using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Permissions: group G (grants) and P12 (player:has_perm).
    internal static partial class GateCases
    {
        private const string Manage = "t.admin.manage";

        private static string Asks(params string[] grants) =>
            ", \"grants\": [" + string.Join(", ", grants.Select(g => "\"" + g + "\"")) + "]";

        // The same for a pack of 1.2.
        private static string Permits(params string[] permissions) => Asks(permissions).Replace("grants", "permissions");

        /// <summary>A module that needs a permission, with one counted function and an event.</summary>
        private static ScriptModule Guarded(Rig rig, List<string> calls, string name = "t.admin", int major = 1,
            string grant = Manage, string label = "Kick and ban players")
        {
            var m = rig.Module(name, major, grant, label);
            m.Function("go", c => { calls.Add(c.Script.PackId); c.Return(ScriptValue.Of(1.0)); });
            m.Event("ping");
            return m;
        }

        private static void NotLoaded(Rig rig, PackDir dir, string reason)
        {
            var pack = rig.Start(dir);
            rig.Run(3);
            Check.That(pack == null, "it started: " + Lines(rig));
            Check.Equal(PackState.NotLoaded, rig.Last.State, "state");
            Check.Equal(reason, rig.Last.Reason, "reason");
        }

        private static void GrantCases(List<GateCase> list)
        {
            // A missing grant, an unapproved one, an approved one, and a new one after an update.
            Add(list, "G1", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                Guarded(rig, calls, "t.more", grant: "t.more.x", label: null);
                var code = Task12("print('got', use('t.admin').go())");
                var uses = Uses(("t.admin", 1));

                NotLoaded(rig, Rig.Dir12("case", code, uses), "uses t.admin but doesn't ask for " + Manage);
                NotLoaded(rig, Rig.Dir12("case", code, uses + Permits("t.admin.other")), "uses t.admin but doesn't ask for " + Manage);
                NotLoaded(rig, Rig.Dir12("case", code, uses + Permits(Manage)), "needs your OK: Kick and ban players");
                rig.Approved.Add("other/" + Manage);       // an approval is for one pack
                NotLoaded(rig, Rig.Dir12("case", code, uses + Permits(Manage)), "needs your OK: Kick and ban players");
                Check.Equal(0, calls.Count, "calls before the approval");

                rig.Approved.Add("case/" + Manage);
                rig.Load12("case", code, uses + Permits(Manage, "nobody.names", "nor.this"));
                Logged(rig, "got 1");
                Check.Equal(1, rig.Host.LogCount("no installed module names the grant nobody.names, nor.this; ignored"), "ignored line");
                Check.Equal(1, rig.Host.LogCount("no installed module"), "one line");

                // an update that uses another module asks for its permission only; the first of two missing is by name
                rig.S.StopAll("update", false);
                rig.S.Packs.Clear();
                var updated = Uses(("t.more", 1), ("t.admin", 1)) + Permits("t.more.x", Manage);
                NotLoaded(rig, Rig.Dir12("case", code, updated), "needs your OK: t.more.x");
                rig.Approved.Clear();
                NotLoaded(rig, Rig.Dir12("case", code, updated), "needs your OK: Kick and ban players");
                rig.Approved.Add("case/" + Manage);
                rig.Approved.Add("case/t.more.x");
                rig.Load12("case", code, updated);

                // what the host is asked
                var manifest = Rig.Info(Rig.Dir12("case", "", uses + Permits("t.more.x", "nobody.names", Manage))).Manifest;
                var asked = Grants.Asked(manifest, rig.S.Modules);
                Check.Equal("t.more.x=t.more.x | " + Manage + "=Kick and ban players",
                    string.Join(" | ", asked.Select(a => a.Grant + "=" + a.Label)), "asked");
                // one permission named by two modules: the host reads what the used one says, or both
                Guarded(rig, calls, "t.views", label: "See the ban list");
                Check.Equal("Kick and ban players", Grants.Asked(manifest, rig.S.Modules).Last().Label, "label of the used module");
                manifest.Uses["t.views"] = 1;
                Check.Equal("Kick and ban players, See the ban list", Grants.Asked(manifest, rig.S.Modules).Last().Label, "labels of both");

                // the default store approves nothing
                var bare = new Scheduler(rig.Host, rig.Clock, new Options());
                Check.That(bare.Options.GrantApproved == null, "a default approval");
                Check.That(Grants.Check(manifest, Side.Server, SessionKind.Offline, rig.S.Modules, null) != null, "no store approved");

                foreach (var bad in new[] { "", "t.A", "t.a b", "t.a\n", "t.a/b", "t." + new string('a', 63) })
                    Check.That(!rig.Module("t.bad" + rig.Reports.Count, 1, bad, "x").Registered, "registered the grant '" + bad + "'");
                return "";
            });

            // An undeclared module stays out of reach, whatever the pack asks for or has approved.
            Add(list, "G2", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                rig.Approved.Add("case/" + Manage);
                rig.Load12("case", Task12("local ok, m = pcall(use, 't.admin') print('got', ok) " +
                    "print('why', m)"), Permits(Manage));
                Logged(rig, "got false");
                Check.That(rig.Host.Logs.Any(l => l.Contains("[case] why ") && l.Contains("t.admin")), Lines(rig));
                Check.Equal(0, calls.Count, "calls");
                return "";
            });

            // Listing a major without a permission gives no way to the one that needs it.
            Add(list, "G3", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                var v1 = rig.Module("t.admin", 1);
                v1.Event("ping");
                var v2 = Guarded(rig, calls, major: 2);
                rig.Approved.Add("case/" + Manage);        // left from a version of the pack that listed v2
                rig.Load12("case", Task12("local m = use('t.admin') print('go', (pcall(function() return m.go end))) " +
                    "for _, major in ipairs({ 1, 2, '2', 1.5, 0/0, 1/0 }) do print('got', (pcall(use, 't.admin', major))) end " +
                    "m.ping:connect(function(v) print('ping', v) end)"), Uses(("t.admin", 1)));
                Logged(rig, "go false");
                Check.Equal(6, rig.Host.LogCount("[case] got false"), "no number picks a major: " + Lines(rig));
                v2.Raise("ping", ScriptValue.Of(2.0));
                v1.Raise("ping", ScriptValue.Of(1.0));
                rig.Idle();
                Logged(rig, "ping 1");
                Check.That(!rig.Host.Logged("ping 2"), "an event of the guarded major arrived");
                Check.Equal(0, calls.Count, "calls");
                return "";
            });

            // What runs is what gets checked, and an approval doesn't stretch to a new permission.
            Add(list, "G4", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                Guarded(rig, calls, major: 2, grant: "t.admin.ban", label: "Ban players");
                var code = Task12("use('t.admin').go()");

                // listed with no module, changed on disk before it starts
                var dir = Rig.Dir12("case", code);
                var listed = Rig.Info(dir);
                dir.Memory[PackManifest.FileName] = Rig.Dir12("case", code, Uses(("t.admin", 2)) + Permits("t.admin.ban")).Memory[PackManifest.FileName];
                Check.That(rig.S.StartPack(listed, Side.Server, rig.Host.Session) == null, "the changed pack started");
                rig.Run(3);
                Check.Equal("needs your OK: Ban players", listed.Reason, "reason");
                dir.Memory[PackManifest.FileName] = Rig.Dir12("case", code, Uses(("t.admin", 2))).Memory[PackManifest.FileName];
                listed = Rig.Info(Rig.Dir12("case", code));
                listed.Dir = dir;
                Check.That(rig.S.StartPack(listed, Side.Server, rig.Host.Session) == null, "the pack without the grant started");
                Check.Equal("uses t.admin but doesn't ask for t.admin.ban", listed.Reason, "reason");

                // approved for v1, updated to v2
                rig.Approved.Add("case/" + Manage);
                NotLoaded(rig, Rig.Dir12("case", code, Uses(("t.admin", 2)) + Permits(Manage, "t.admin.ban")), "needs your OK: Ban players");
                Check.Equal(0, calls.Count, "calls");
                return "";
            });

            // A module table a script kept doesn't carry over to the next start.
            Add(list, "G5", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                rig.Approved.Add("case/" + Manage);
                var dir = Rig.Dir12("case", Task12("print('kept', kept) kept = use('t.admin') " +
                    "task.every(0.1, function() kept.go() end)"), Uses(("t.admin", 1)) + Permits(Manage));
                Check.That(rig.Start(dir) != null, rig.Last.Reason);
                rig.Run(40);
                Check.That(calls.Count > 0, "no call");

                rig.S.StopAll("world unloading", true);
                rig.S.Packs.Clear();
                Check.That(rig.Start(dir) != null, rig.Last.Reason);
                rig.Run(3);
                Check.Equal(2, rig.Host.LogCount("[case] kept nil"), "a fresh script");

                rig.S.StopAll("world unloading", true);
                rig.S.Packs.Clear();
                rig.Approved.Clear();
                int before = calls.Count;
                NotLoaded(rig, dir, "needs your OK: Kick and ban players");
                rig.Run(40);
                Check.Equal(before, calls.Count, "calls after the approval went");
                return "";
            });

            // A pack without its approval gets no hook and no event.
            Add(list, "G6", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                var hooks = new List<string>();
                var m = Guarded(rig, calls);
                m.OnScriptStart(c => hooks.Add("start " + c.PackId));
                m.OnScriptStop(c => hooks.Add("stop " + c.PackId));
                var code = Task12("use('t.admin').ping:connect(function() print('ping') end)");
                var extra = Uses(("t.admin", 1)) + Permits(Manage);
                NotLoaded(rig, Rig.Dir12("case", code, extra), "needs your OK: Kick and ban players");
                m.Raise("ping");
                rig.Idle();
                rig.S.StopAll("world unloading", true);
                Check.Equal("", string.Join(", ", hooks), "hooks");
                Check.That(!rig.Host.Logged("[case] ping"), "the event arrived");

                rig.Approved.Add("case/" + Manage);
                rig.Load12("case", code, extra);
                m.Raise("ping");
                rig.Idle();
                rig.S.StopAll("world unloading", true);
                Check.Equal("start case, stop case", string.Join(", ", hooks), "hooks once approved");
                Logged(rig, "ping");
                return "";
            });

            // Switching modes, or starting with one, doesn't load a pack that lacks its approval.
            Add(list, "G7", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                var guarded = Rig.Dir12("case", "modes.register{ id = 'm', on_start = function() use('t.admin').go() end }",
                    Uses(("t.admin", 1)) + Permits(Manage));
                var plain = Rig.Dir12("plain", "modes.register{ id = 'm', on_start = function() print('on') end }");
                Check.That(rig.Start(guarded) == null && rig.Start(plain) != null, Lines(rig));
                rig.S.StartingMode = "case:m";
                rig.Idle();
                foreach (var key in new[] { "plain:m", "case:m", "none", "case:m" })
                {
                    rig.S.RequestMode(key);
                    rig.Idle();
                }
                Check.Equal(0, calls.Count, "calls");
                Check.That(rig.S.ResolveModeKey("case:m", out _) == null, "the mode is offered");
                Check.That(rig.Host.Feeds.Contains("game mode case:m can't start: needs your OK: Kick and ban players"),
                    string.Join(" | ", rig.Host.Feeds));
                return "";
            });

            // Each world load asks again: taken back, the pack stays out; given again, it loads.
            Add(list, "G8", () =>
            {
                var rig = new Rig();
                var calls = new List<string>();
                Guarded(rig, calls);
                var dir = Rig.Dir12("case", Task12("use('t.admin').go()"), Uses(("t.admin", 1)) + Permits(Manage));
                var info = Rig.Info(dir);
                foreach (var approved in new[] { true, false, true })
                {
                    if (approved) rig.Approved.Add("case/" + Manage);
                    else rig.Approved.Clear();
                    int before = calls.Count;
                    var pack = rig.S.StartPack(info, Side.Server, rig.Host.Session);
                    rig.Idle();
                    Check.Equal(approved, pack != null, "started");
                    Check.Equal(before + (approved ? 1 : 0), calls.Count, "calls");
                    Check.Equal(approved ? PackState.Running : PackState.NotLoaded, info.State, "state");
                    rig.S.StopAll("world unloading", true);
                    rig.S.Packs.Clear();
                }
                return "";
            });

            // The window's permissions: its own change over the store, a copy at Start, dropped when the store changes.
            Add(list, "G9", () =>
            {
                var draft = new HostDraft();
                var key = HostDraft.GrantKey("case", Manage);
                Check.Equal("case/" + Manage, key, "key");
                Check.That(!draft.Allowed(key, false) && draft.Allowed(key, true), "without a change, the store");
                draft.Grants[key] = true;
                Check.That(draft.Allowed(key, false), "the change");
                var snapshot = draft.Snapshot();
                draft.Grants[key] = false;
                draft.Grants["other/x"] = true;
                Check.That(snapshot.Grants.Count == 1 && snapshot.Grants[key], "the snapshot follows the draft");
                draft.Load("", "none");
                Check.That(!draft.Allowed(key, true), "a reload of the picks lost the change");
                draft.Grants[key] = true;
                draft.Forget(key);      // the world page took it back
                Check.That(!draft.Allowed(key, false), "an old tick overrides the store");
                return "";
            });

            // player:has_perm, and the player's methods charge the guard.
            Add(list, "P12", () =>
            {
                var rig = new Rig();
                rig.Host.AddPlayer(2, "Bob", false);
                rig.Host.Permissions.Add("1 a.b");
                rig.Host.Permissions.Add("2 a.b");
                var pack = rig.Load12("case", Task12(
                    "local p, q = players.find('1'), players.find('2') bob = q " +
                    "print('has', p:has_permission('a.b'), p:has_permission('nope'), (pcall(p.has_permission, 'a.b')), q:has_permission(('a'):rep(64))) " +
                    "local bad = {} for i, v in ipairs({ '', 'A', 'a b', 'a\\n', ('a'):rep(65), 5, {}, false }) do " +
                    "bad[i] = tostring((pcall(p.has_permission, p, v))) end print('bad', table.concat(bad, ' '), (pcall(p.has_permission, p)))"));
                Logged(rig, "has true false false false");
                Logged(rig, "bad false false false false false false false false false");
                rig.Host.RemovePlayer(2);
                var left = rig.Eval(pack, "return bob:has_permission('a.b')");
                Check.That(left != null && !left.Boolean, "a player who left");
                rig.Host.PermissionThrows = true;
                var thrown = rig.Eval(pack, "return players.find('1'):has_permission('a.b')");
                Check.That(thrown != null && !thrown.Boolean && pack.Info.State == PackState.Running, "a throwing check: " + Lines(rig));
                rig.Host.PermissionThrows = false;

                rig.Host.PermissionCalls = 0;
                foreach (var method in new[] { "has_permission", "respawn" })
                {
                    var r = rig.Eval(pack, "return players.find('1')." + method);
                    Check.That(r != null && r.Type == DataType.ClrFunction, "no " + method + ": " + Lines(rig));
                    var kind = "none";
                    try { r.Callback.Invoke(null, new[] { rig.Eval(pack, "return players.find('1')"), DynValue.NewString("a.b") }); }
                    catch (ScriptAbort e) { kind = e.Kind; }
                    Check.Equal("unarmed", kind, method + " with the guard disarmed");
                }
                Check.Equal(0, rig.Host.PermissionCalls, "the host was asked with the guard disarmed");

                rig.Host.PermissionCalls = 0;
                var flood = rig.Load12("flood", Task12("local p = players.find('1') for i = 1, 1000 do p:has_permission('x' .. i) end " +
                    "print('again', p:has_permission('x1'), p:has_permission('y'))"));
                Check.Equal(33, rig.Host.PermissionCalls, "32 names and one asked again");
                Check.Equal(1, rig.Host.LogCount("has_permission: more than 32 different names"), "log lines");
                Check.Equal(PackState.Running, flood.Info.State, "state");
                return "";
            });
        }
    }
}
