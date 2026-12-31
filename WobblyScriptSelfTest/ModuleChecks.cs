// The self-test's own module, registered through the public API from this plugin's Awake as another mod does it, on both
// editions: a permission, a handle kind, an event and an undo, for the pack ws-test-grant.
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;
using WobblyScript;
using WobblyScript.Core;

namespace WobblyScriptSelfTest
{
    public partial class SelfTest
    {
        // The permission the grant pack needs, and what the host is asked. Cap is what has_perm asks about.
        private const string GrantName = "test.use", GrantLabel = "Use the self-test's module";
        private const string Cap = "wobblyscript.selftest.cap";

        private sealed class Thing
        {
            public readonly string Name = "thing-one";
        }

        private readonly Thing thing = new Thing();
        private ScriptModule grantModule;
        private ScriptHandleKind<Thing> thingKind;
        private int grantCalls, made, undone, nops, marks;
        private long marked;
        private float nextPing;
        private bool grantNoted, notedGrant;

        private void RegisterGrantModule()
        {
            ModPermissions.Declare(this, Cap, false, ModAudience.HostOnly, "The self-test's capability");
            thingKind = ScriptHandles.Kind<Thing>(this, "thing", t => true);
            grantModule = ScriptModules.Register(this, "test.grant", 1, grant: GrantName, grantLabel: GrantLabel);
            grantModule.Event("ping");
            grantModule.Function("go", c =>
            {
                grantCalls++;
                c.Return(ScriptValue.Of(1.0));
            });
            grantModule.Function("nop", c => nops++);
            // Two marks around a row of nop calls give the time of one call, the approval check included.
            grantModule.Function("mark", c =>
            {
                long now = Stopwatch.GetTimestamp();
                if (++marks % 2 == 0) Num("grant_call_us", (now - marked) * 1e6 / Stopwatch.Frequency / (TestPacks.TimedCalls + 1));
                marked = now;
            });
            grantModule.Function("thing", c => c.Return(ScriptValue.Of(thingKind, thing)));
            grantModule.Function("read", c =>
            {
                var t = c.Args.Handle(thingKind, 0);
                c.Return(ScriptValue.Of(t?.Name));
            });
            grantModule.Function("who", c => c.Return(ScriptValue.Of(c.Args.Player(0)?.Name)));
            grantModule.Function("make", c =>
            {
                made++;
                c.OnEnd(() => undone++);
            });
        }

        // The module's event, four times a second; only listening packs that may use the module get it.
        private void Ping()
        {
            if (grantModule == null || !grantModule.Registered || Time.unscaledTime < nextPing) return;
            nextPing = Time.unscaledTime + 0.25f;
            grantModule.Raise("ping");
            adminV1?.Raise("ping");
            adminV2?.Raise("ping");
        }

        private static ConfigEntry<bool> Approved() => Ws.Approval(TestPacks.Grant, GrantName);

        private void NoteApproval()
        {
            if (grantNoted) return;     // the player's own answer is the first one
            notedGrant = Approved().Value;
            grantNoted = true;
        }

        private void CheckRegistered(string at) =>
            Check(at + " a module and a handle kind register from another plugin's Awake",
                grantModule != null && grantModule.Registered && thingKind != null && thingKind.Registered,
                (grantModule?.Problem ?? "") + " " + (thingKind?.Problem ?? ""));

        // What the pack counted itself, from its last "grant state" line.
        private (int Calls, int Errors, int Pings, string Last) GrantState()
        {
            var match = Lines().Select(l => Regex.Match(l, "\\[" + TestPacks.Grant + "\\] grant state calls=(\\d+) errs=(\\d+) pings=(\\d+) last=(.*)"))
                .LastOrDefault(m => m.Success);
            if (match == null) return (0, 0, 0, "no line");
            int Group(int i) => int.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture);
            return (Group(1), Group(2), Group(3), match.Groups[4].Value);
        }

        // Two readings some seconds apart, the first one late enough to be from after whatever just changed.
        private IEnumerator GrantChange(string check, bool works)
        {
            yield return Wait(2.5f);
            var a = GrantState();
            yield return Wait(3f);
            var b = GrantState();
            var detail = "calls " + a.Calls + " -> " + b.Calls + ", errors " + a.Errors + " -> " + b.Errors + ", events " + a.Pings + " -> " + b.Pings + ", last " + b.Last;
            if (works) Check(check, b.Calls > a.Calls && b.Pings > a.Pings && b.Errors == a.Errors, detail);
            else Check(check, b.Calls == a.Calls && b.Pings == a.Pings && b.Errors > a.Errors && b.Last.Contains("the host took back the permission"), detail);
            Check(check + ": the pack still runs", Ws.Registry.Get(TestPacks.Grant).State == PackState.Running, State(TestPacks.Grant));
        }

        // What the pack saw at its start: the module call, a handle there and back, a real player, has_perm.
        private IEnumerator GrantStarted(string at)
        {
            var o = new Outcome();
            yield return Until(() => Logged("[" + TestPacks.Grant + "] grant ran 1"), 30f, o);
            Check(at + " the pack with its permission loads and calls the module", o.Ok && Ws.Registry.Get(TestPacks.Grant).State == PackState.Running,
                grantCalls + " calls, " + State(TestPacks.Grant));
            yield return Until(() => Logged("[" + TestPacks.Grant + "] grant player "), 5f, o);
            var line = Lines().LastOrDefault(l => l.Contains("[" + TestPacks.Grant + "] grant player "));
            Check(at + " a handle comes back, Args.Player gives the real player", line != null && line.Contains("same=true thing=thing-one "), line ?? "no line");
            Check(at + " has_perm: true for the host's declared capability, false for an unknown name",
                line != null && line.Contains("cap=true unknown=false"), line ?? "no line");
        }
    }
}
