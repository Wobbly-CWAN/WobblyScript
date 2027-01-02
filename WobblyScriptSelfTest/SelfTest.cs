// WobblyScriptSelfTest: in-game self-test for WobblyScript (cwan.wobblyscript), Steam or Game Pass. Never released.
// On the title screen it runs the runtime's checks (MoonSharp set up once, the stack, the memory meter, the guard's
// cost), writes its test packs into CWAN/scripts/ and runs the offline gate cases on the game's main thread. In an offline
// world it switches the packs on, reloads, and checks load, timers, split-screen join and leave, aborts and faults, game
// mode switches, the cost per frame and the unload. [Test] Stage 3, 8 and 9 host for real instead (Stage3.cs, Stage8.cs, Stage9.cs). Numbers are logged as "[selftest] NUM <key>=<value>".
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx;
using ModdingToolkit;
using ModdingToolkit.Testing;
using MoonSharp.Interpreter;
using UnityEngine;
using UnityEngine.SceneManagement;
using WobblyScript;
using WobblyScript.Core;
using WobblyScript.GateTests;

namespace WobblyScriptSelfTest
{
    [BepInPlugin(Guid, "WobblyScript SelfTest", "0.0.1")]
    [BepInDependency("cwan.moddingtoolkit")]
    [BepInDependency("cwan.wobblyscript")]
    public partial class SelfTest : SelfTestPlugin
    {
        private int rehosts = 0;

        public const string Guid = "cwan.wobblyscript.selftest";

        private const string RoundKey = TestPacks.Modes + ":round";

        protected override bool AutoPatch => false;

        private static WobblyScriptPlugin Ws => WobblyScriptPlugin.Instance;

        private static string ScriptsRoot => Path.Combine(Paths.GameRootPath, "CWAN", "scripts");

        private LogCapture log;
        private bool createdScripts, wrotePacks, unloaded;
        // The packs of the stage 0 rows, ws-test-hello among them, were written in this run.
        private bool wroteHello;

        /// <summary>[Test] Stage: 3 hosts for real (Stage3.cs), 8 adds the rest of the plan (Stage8.cs), 9 Tag (Stage9.cs), 10 is Tag without stage 8, 11 is 9 without what passed on Game Pass, 14 the spawned things (Stage14.cs); 15: the launch session's host run (Stage15.cs); 0, the default, is the offline run.</summary>
        private int stage;

        // What Update and LateUpdate watch.
        private readonly Dictionary<string, float> runningAt = new Dictionary<string, float>();
        private float islandAt;
        private double spinFrameMax, spinTickMax;

        private void Awake()
        {
            stage = Config.Bind("Test", "Stage", 0, "3: host from the custom game window (Steam exe: direct IP on this PC only; Game Pass: a real friends-only session); 8: that and dev mode, commands and modules; 9: that and Tag; 10: Tag and only what it needs; 11: 9 without what has passed on Game Pass; 12 and 13: the two-PC run, parts A and B; 14: spawned things, offline; 15: those, then the hosted part; 16: 11, then the Game Pass sections G1 to G7; 0: the offline run.").Value;
            var onlyText = Config.Bind("Test", "Only", "", "Comma list of section ids to run (stages 14, 15 and 16); empty runs all.").Value;
            BindOnly(onlyText);
            Info("CONFIG auto=" + Auto.Value + " stage=" + stage + " only=" + onlyText);
            // The two-PC client joins: the hosting patches would bind its socket to this PC only.
            if (Hosts && !IsNetClient && Edition.HostsOn(GameInfo.Flavour)) InstallSafeHost();
            if (Ws == null) return;
            RegisterGrantModule();
            if (Full || stage == 14 || stage == 15) RegisterAdminModules();
            var def = new ModuleDef { Name = "test.cs", Major = 1, Owner = "wobblyscript-selftest", Needs = SessionNeeds.CustomServers };
            var refused = Ws.Scheduler.Modules.Register(def);
            if (refused != null) Check("test.cs registers", false, refused);
        }

        protected override void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != "WobblyIsland") return;
            islandAt = Time.realtimeSinceStartup;
            runningAt.Clear();
        }

        private void Update()
        {
            Ping();
            if (Ws == null || islandAt <= 0) return;
            foreach (var id in TestPacks.SwitchedOn)
                if (!runningAt.ContainsKey(id) && Ws.Scheduler.Get(id)?.Info.State == PackState.Running)
                    runningAt[id] = Time.realtimeSinceStartup;
        }

        private void LateUpdate()
        {
            var spin = Ws?.Scheduler.Get(TestPacks.Spin);
            if (spin == null || spin.FrameMs <= 0) return;
            spinFrameMax = Math.Max(spinFrameMax, spin.FrameMs);
            spinTickMax = Math.Max(spinTickMax, Ws.LastTickMs);
        }

        private static void Num(string key, object value) =>
            Info("NUM " + key + "=" + Convert.ToString(value, CultureInfo.InvariantCulture));

        private static void Num(string key, double value) => Info("NUM " + key + "=" + value.ToString("0.###", CultureInfo.InvariantCulture));

        // ---------------------------------------------------------------- title screen

        protected override IEnumerator MenuChecks()
        {
            if (Tier1) { yield return Guard("T1 packs on disk", Sync(Tier1Packs)); yield break; }
            yield return Guard("M1 init", Sync(InitChecks));
            yield return Guard("M1b a cold start of Tag", Sync(ColdStart));
            yield return Guard("M2 stack", Sync(StackChecks));
            yield return Guard("M4 memory meter", Sync(MeterChecks));
            yield return Guard("M4b heap meter", Sync(HeapMeterChecks));
            yield return Guard("M5 guard overhead", Sync(OverheadChecks));
            yield return Guard("M6 packs on disk", Sync(PackChecks));
            yield return Guard("M3 gate cases", Gates(name => true), 1500f);
        }

        private static IEnumerator Sync(Action a)
        {
            yield return null;
            a();
        }

        private void InitChecks()
        {
            Check("M1 the plugin is loaded", Ws != null);
            CheckRegistered("M1");
            Num("init_ms", Ws.MoonSharpInitMs);
            Check("M1 init takes at most 1500 ms", Ws.MoonSharpInitMs <= 1500, Ws.MoonSharpInitMs <= 1500 ? "" : "init too slow");
            var snapshot = MoonSharpSetup.Snapshot();
            Check("M1 MoonSharp's settings are as set, with all plugins loaded", snapshot == MoonSharpSetup.ExpectedSnapshot, snapshot);
            Num("meter_kind", AllocMeter.Kind == MeterKind.Thread ? "thread" : "heap");
            Num("meter_reason", AllocMeter.Reason ?? "-");
        }

        // Before anything else has run Lua: what a player's first Tag costs, .NET compiling included (not the game's own calls).
        private static void ColdStart()
        {
            var c = RunCase(Case("TG12"));
            Check("M1b Tag's first start isn't cut off", c.Ok, c.Detail);
            Info("M1b " + c.Detail);
        }

        private void StackChecks()
        {
            bool known = StackInfo.TryLimits(out long low, out long high);
#if NET6_0_OR_GREATER
            Check("M2 the main thread's stack limits are known", known);
#else
            if (known) Check("M2 the main thread's stack limits are known", true);
            else Skip("M2 stack limits", "Wine lacks GetCurrentThreadStackLimits");
#endif
            Num("stack_total_kb", known ? (high - low) / 1024 : -1);
            Num("stack_left_kb", known ? StackInfo.Remaining() / 1024 : -1);
            Num("stack_cap_kb", Ws.Scheduler.StackCap / 1024);
        }

        private static GateCase Case(string name) => GateCases.All().Single(c => c.Name == name);

        private void MeterChecks()
        {
            var c4 = RunCase(Case("C4"));
            Num("meter_c4_outcome", c4.Detail);
            Check("M4 C4 ends with the memory abort", c4.Ok && c4.Detail == "memory", c4.Detail);
            var c18 = RunCase(Case("C18"));
            Check("M4 C18", c18.Ok, c18.Detail);

            var script = new Script(MoonSharpSetup.AllowedModules);
            var fn = script.LoadString("local t={} for i=1,1000000 do t[i]=i end");
            long before = AllocMeter.Now();
            script.Call(fn);
            double mb = (AllocMeter.Now() - before) / 1048576.0;
            Num("meter_alloc_mb", mb);
            if (AllocMeter.Kind == MeterKind.Thread) Check("M4 the thread meter sees more than 8 MB for 1M entries", mb > 8, mb + " MB");
        }

        private void HeapMeterChecks()
        {
            var outcome = GateCases.DoublingOutcome(new Options { MeterKind = MeterKind.Heap });
            Num("meter_heap_c4_outcome", outcome);
#if NET6_0_OR_GREATER
            Info("M4b recorded only on Game Pass");
#else
            Check("M4b C4 ends with the memory abort on the heap meter", outcome == "memory", outcome);
#endif
        }

        private void OverheadChecks()
        {
            Num("loop_ms_bare", LoopMs(null));
            Num("loop_ms_guard", AllocMeter.ThreadBound ? LoopMs(AllocMeter.For(MeterKind.Thread)) : -1);
            Num("loop_ms_guard_heap", LoopMs(AllocMeter.For(MeterKind.Heap)));
        }

        // The loop inside a coroutine without AutoYieldCounter, so it can't pause; with a guard on the given meter, or bare.
        private static double LoopMs(Func<long> meter)
        {
            var script = new Script(MoonSharpSetup.AllowedModules);
            var fn = script.LoadString("local s=0 for i=1,2e6 do s=s+i end");
            WobblyScript.Core.Guard guard = null;
            if (meter != null)
            {
                guard = new WobblyScript.Core.Guard(Clock.Real(), meter);
                script.AttachDebugger(guard);
            }
            var co = script.CreateCoroutine(fn);
            var watch = Stopwatch.StartNew();
            guard?.Arm(long.MaxValue, 10_000, long.MaxValue, long.MaxValue);
            co.Coroutine.Resume();
            double ms = watch.Elapsed.TotalMilliseconds;
            guard?.Disarm();
            if (co.Coroutine.State != CoroutineState.Dead) Check("M5 the loop finishes in one resume", false, co.Coroutine.State.ToString());
            return ms;
        }

        private void PackChecks()
        {
            var cwan = Path.GetDirectoryName(ScriptsRoot);
            bool existed = Directory.Exists(ScriptsRoot);
            Info("CWAN/scripts " + (existed ? "existed" : "didn't exist") + " before the test (CWAN " + (Directory.Exists(cwan) ? "existed" : "didn't") + ")");
            createdScripts |= !existed;
            wrotePacks = true;
            TestPacks.Write(ScriptsRoot);
            wroteHello = true;
            if (Full || Tagged) NoteDev();
            if (Full) TestPacks.WriteStage8(ScriptsRoot);
            if (Tagged)
            {
                var why = TestPacks.WriteTag(ScriptsRoot);
                Check("M6 the test copy of Tag is written", why == null, why ?? "");
            }
            Ws.Rescan();
            foreach (var id in TestPacks.SwitchedOn)
            {
                var info = Ws.Registry.Get(id);
                Check("M6 " + id + " is found", info != null && info.State != PackState.Refused, info == null ? "not found" : info.State + " " + info.Reason);
                Check("M6 " + id + " has its switch", Ws.PackSettings.ContainsKey(id));
            }
            var bad = Ws.Registry.Get(TestPacks.Bad);
            Check("M6 ws-test-bad is refused with the manifest's reason",
                bad != null && bad.State == PackState.Refused && bad.Reason.StartsWith("id must match"), bad?.State + " " + bad?.Reason);
        }

        private sealed class CaseResult
        {
            public bool Ok;
            public string Detail;
        }

        // As the offline runner does, but on this thread: the game's main thread and its stack.
        private static CaseResult RunCase(GateCase c)
        {
            var r = new CaseResult();
            try
            {
                r.Detail = c.Run() ?? "";
                r.Ok = true;
            }
            catch (GateFailure e) { r.Detail = e.Message; }
            catch (Exception e) { r.Detail = e.ToString(); }
            r.Detail = r.Detail.Replace("\r", "").Replace("\n", " | ");
            return r;
        }

        // The crash-prone cases go last: a real stack overflow ends the game, and the RESULT line is then missing.
        private IEnumerator Gates(Func<string, bool> wanted)
        {
            string[] risky = { "B25", "B26", "C15", "B12", "B14", "B15", "B17", "D1" };
            var all = GateCases.All();
            var ordered = all.Where(c => !risky.Contains(c.Name)).Concat(risky.Select(n => all.Single(c => c.Name == n)))
                .Where(c => wanted(c.Name)).ToList();
            var parked = ordered.Where(c => GateCases.Parked.Any(p => p.Name == c.Name)).Select(c => c.Name).ToList();
            ordered.RemoveAll(c => parked.Contains(c.Name));
            if (parked.Count > 0) Info("skipped: parked gate cases " + string.Join(", ", parked));
            Info("gate cases: " + ordered.Count);
            GateCases.TimeSink = (key, ms) => Num(key, ms);
            try
            {
                foreach (var c in ordered)
                {
                    Info("gate " + c.Name + " starts");
                    var watch = Stopwatch.StartNew();
                    var r = RunCase(c);
                    Check("gate " + c.Name, r.Ok, watch.ElapsedMilliseconds + " ms " + r.Detail);
                    yield return null;
                }
            }
            finally { GateCases.TimeSink = null; }
        }

        // ---------------------------------------------------------------- the world

        protected override IEnumerator WorldChecks()
        {
            log = new LogCapture(true);
            if (Tier1)
            {
                yield return Tier1Checks();
                if (stage == 14)
                {
                    // The stage 0 rows too, so that one single-player launch runs both (the ThinkPad's).
                    yield return Guard("T1 leave the offline world", Tier1Leave(), 200f);
                    if (OnMainMenu)
                    {
                        yield return Guard("M6 packs on disk", Sync(PackChecks));
                        yield return OfflineRows();
                    }
                }
                AskedRan();
                yield break;
            }
            yield return StageZeroRows();
        }

        private IEnumerator StageZeroRows()
        {
            var extra = stage == 14 || stage == 15 ? new[] { TestPacks.AdminOne, TestPacks.AdminTwo } : new string[0];
            foreach (var id in extra) Ws.PackSettings[id].Value = true;
            var loaded = new Outcome();
            yield return Guard("W0 switch on", SwitchOn(loaded));
            if (!loaded.Ok) yield break;
            yield return Guard("W1 load, add-ons at mode none", LoadChecks());
            yield return Guard("W1b another mod's module", ModuleChecks());
            if (extra.Length > 0)
            {
                const string one = "[" + TestPacks.AdminOne + "] ", two = "[" + TestPacks.AdminTwo + "] ";
                var said = new Outcome();
                yield return Until(() => Logged(one + "task woke") && Logged(one + "ping v1") && Logged(two + "ping v2"), 10f, said);
                Check("W1c version 1 of the module, and require of a shared file", Logged(one + "module v1, shared ran"), State(TestPacks.AdminOne));
                Check("W1c version 2 beside it", Logged(two + "module v2"), State(TestPacks.AdminTwo));
                Check("W1c the task woke after its second", Logged(one + "task woke, a second on: true"));
                Check("W1c each pack hears its own version's event", Logged(one + "ping v1") && Logged(two + "ping v2"));
                foreach (var id in extra) Ws.PackSettings[id].Value = false;
            }
            yield return Guard("W2 add-on timer", TimerChecks());
            yield return Guard("W3 split-screen", SplitScreenChecks());
            yield return Guard("W4 spin", SpinChecks());
            yield return Guard("W5 crash", CrashChecks());
            yield return Guard("W6 mode cycles", CycleChecks(40, i => i >= 20));
            if (stage != 14) yield return Guard("W7 cost", CostChecks());     // no timing on the ThinkPad
            yield return Guard("W8 unload", UnloadChecks());
            Info("W-later (hosting mid-session) is untested: the kit has no way to host an offline world in this run");
        }

        private int reloadedAt;

        // The pack's own log lines since the reload, without the level and source.
        private IEnumerable<string> Lines() =>
            log.Since(reloadedAt).Where(l => l.Contains(":WobblyScript] ") || l.Contains(":  WobblyScript] "))
                .Select(l => l.Substring(l.IndexOf("] ", StringComparison.Ordinal) + 2));

        private int CountLines(string part) => Lines().Count(l => l.Contains(part));

        private bool Logged(string part) => Lines().Any(l => l.Contains(part));

        private static PackRuntime Pack(string id) => Ws.Scheduler.Get(id);

        private static string State(string id)
        {
            var info = Ws.Registry.Get(id);
            return info == null ? "not found" : info.State + (info.Reason == null ? "" : " " + info.Reason);
        }

        private IEnumerator SwitchOn(Outcome result)
        {
            var o = new Outcome();
            yield return Until(() => Ws.World.CanEdit, 30f, o);
            Check("W0 the world settings can be edited", o.Ok);
            if (!o.Ok) yield break;
            foreach (var id in TestPacks.SwitchedOn) Ws.PackSettings[id].Value = true;
            NoteApproval();
            Approved().Value = true;
            yield return Frames(3);
            reloadedAt = log.Count;
            yield return ReloadWorld(result);
            Check("W0 the world reloads", result.Ok);
        }

        private IEnumerator LoadChecks()
        {
            var o = new Outcome();
            yield return Until(() => Logged("packs started after IsLoaded"), 30f, o);
            var line = Lines().LastOrDefault(l => l.Contains("packs started after IsLoaded"));
            Check("W1 packs started after IsLoaded", line != null);
            if (line != null)
            {
                var digits = new string(line.Substring(line.IndexOf("frame gap", StringComparison.Ordinal)).Where(char.IsDigit).ToArray());
                int gap = digits.Length > 0 ? int.Parse(digits, CultureInfo.InvariantCulture) : -1;
                Num("start_frame_gap", gap);
                Check("W1 packs start at most a frame after the world has loaded", gap >= 0 && gap <= 1, line);
            }
            // The game's own loading of the island, then ours: only ours has a limit.
            Num("island_to_start_s", Ws.PacksStartedAt - islandAt);
            foreach (var id in new[] { TestPacks.Hello, TestPacks.Modes, TestPacks.Spin, TestPacks.Crash, TestPacks.Big, TestPacks.Grant })
            {
                bool ran = runningAt.TryGetValue(id, out var at);
                Check("W1 " + id + " is Running within 3 s of the packs' start", ran && at - Ws.PacksStartedAt <= 3f,
                    ran ? (at - Ws.PacksStartedAt).ToString("F1") + " s" : "never: " + State(id));
            }
            Check("W1 hello and modes are still Running", Pack(TestPacks.Hello)?.Info.State == PackState.Running && Pack(TestPacks.Modes)?.Info.State == PackState.Running,
                State(TestPacks.Hello) + "; " + State(TestPacks.Modes));
            Check("W1 no mode is active", Ws.Scheduler.ActiveMode == null && Ws.ModeSetting.Value == "none",
                (Ws.Scheduler.ActiveMode?.Key ?? "none") + ", setting " + Ws.ModeSetting.Value);
            Check("W1 hello's add-on started", Logged("[" + TestPacks.Hello + "] hello add-on"));
            Check("W1 hello's banner is accepted", Logged("[" + TestPacks.Hello + "] banner ok"),
                string.Join(" | ", Lines().Where(l => l.Contains("banner"))));
            var hello = Lines().FirstOrDefault(l => l.Contains("[" + TestPacks.Hello + "] hello from "));
            Check("W1 hello sees player 1 as the host", hello != null && hello.TrimEnd().EndsWith(" host=true", StringComparison.Ordinal) &&
                !hello.Contains("hello from nobody "), hello ?? "no hello line");
            Check("W1 the big pack loaded", Logged("[" + TestPacks.Big + "] big loaded"), State(TestPacks.Big));
            var needs = Ws.Registry.Get(TestPacks.Needs);
            Check("W1 ws-test-needs is not loaded", needs != null && needs.State == PackState.NotLoaded &&
                needs.Reason == "needs a CustomServers session (test.cs)", State(TestPacks.Needs));
            var call = Ws.Registry.Get(TestPacks.LoadCall);
            Check("W1 ws-test-loadcall is refused for its 1.1 call", call != null && call.State == PackState.Refused &&
                call.Reason == "server/main.lua:1: timer.after is called task.delay since 1.2", State(TestPacks.LoadCall));
            Check("W1 nothing that must not run ran", !Logged("must not run"));
            Num("pack_start_ms", Pack(TestPacks.Hello)?.StartMs ?? -1);
            Num("pack_start_ms_big", Pack(TestPacks.Big)?.StartMs ?? -1);
        }

        private IEnumerator ModuleChecks()
        {
            yield return GrantStarted("W1b");
            yield return GrantChange("W1b calls and events work", true);
        }

        private IEnumerator TimerChecks()
        {
            var o = new Outcome();
            yield return Until(() => Logged("[" + TestPacks.Hello + "] tick 3"), 8f, o);
            Check("W2 hello's timer ticks", o.Ok);
            Check("W2 still at mode none", Ws.Scheduler.ActiveMode == null);
        }

        private IEnumerator SplitScreenChecks()
        {
            var o = new Outcome();
            var joined = new Outcome();
            yield return JoinLocalPlayer(joined);
            Check("W3 a second local player joins", joined.Ok);
            yield return Until(() => Lines().Any(l => l.Contains("[" + TestPacks.Hello + "] joined ") && l.Contains("host=false local=true")), 5f, o);
            Check("W3 hello hears the join", o.Ok, string.Join(" | ", Lines().Where(l => l.Contains(" joined "))));
            var join = Lines().FirstOrDefault(l => l.Contains("[" + TestPacks.Hello + "] joined ") && l.Contains("host=false local=true"));
            string name = null;
            if (join != null)
            {
                int from = join.IndexOf("] joined ", StringComparison.Ordinal) + "] joined ".Length;
                name = join.Substring(from, join.LastIndexOf(" host=", StringComparison.Ordinal) - from);
            }
            var dropped = new Outcome();
            yield return DropLocalPlayer(dropped);
            Check("W3 the second player leaves", dropped.Ok);
            yield return Until(() => Lines().Any(l => name != null && l.Contains("[" + TestPacks.Hello + "] left " + name + " valid=false")), 5f, o);
            Check("W3 hello hears the leave", o.Ok, string.Join(" | ", Lines().Where(l => l.Contains(" left "))));
        }

        private int Ticks() => CountLines("[" + TestPacks.Hello + "] tick ");

        private IEnumerator SpinChecks()
        {
            var o = new Outcome();
            yield return Until(() => Ws.Registry.Get(TestPacks.Spin).State == PackState.Faulted, 40f, o);
            var info = Ws.Registry.Get(TestPacks.Spin);
            Check("W4 the spinning pack is Faulted after its aborts", o.Ok && info.Reason.StartsWith("3 aborts"), State(TestPacks.Spin));
            var full = Lines().Where(l => l.StartsWith("[" + TestPacks.Spin + "] task.every") && l.Contains(" aborted: ")).ToList();
            Check("W4 one full abort message", full.Count == 1, full.Count + ": " + string.Join(" | ", full));
            int summaries = Lines().Count(l => l.StartsWith("same error ") && l.Contains(TestPacks.Spin));
            Check("W4 at most one repeat summary", summaries <= 1, summaries.ToString());
            int before = Ticks();
            yield return Until(() => Ticks() >= before + 2, 8f, o);
            Check("W4 hello keeps ticking", o.Ok);
            Num("spin_frame_ms_max", spinFrameMax);
            Num("spin_tick_ms_max", spinTickMax);
        }

        private IEnumerator CrashChecks()
        {
            var o = new Outcome();
            yield return Until(() => Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted, 30f, o);
            Check("W5 the crashing pack is Faulted", o.Ok, State(TestPacks.Crash));
            CrashReason("W5");
            Check("W5 its Script is dropped", Pack(TestPacks.Crash) != null && Pack(TestPacks.Crash).Script == null);
            yield return Wait(5f);
            Check("W5 it stays Faulted", Ws.Registry.Get(TestPacks.Crash).State == PackState.Faulted, State(TestPacks.Crash));
            Check("W5 it was started once", CountLines("crash pack fresh") == 1, CountLines("crash pack fresh").ToString());
        }

        // The crash pack calls itself until the stack is full, unless a busy PC runs into the 100 ms limit first, three times.
        private void CrashReason(string at)
        {
            var info = Ws.Registry.Get(TestPacks.Crash);
            var reason = info.Reason ?? "";
            if (info.State == PackState.Faulted && (reason.Contains("aborts in") || reason.Contains("stalled calls in")) && reason.EndsWith("aborted: deadline"))
                Skip(at + " Faulted by the stack overflow", "this PC was too slow to overflow: " + reason + "; B14 covers it");
            else Check(at + " Faulted by the stack overflow",
                info.State == PackState.Faulted && reason.Contains("stack overflow (a function that keeps calling itself?)"), State(TestPacks.Crash));
        }

        private static Scope AddOnScope() => Pack(TestPacks.Hello)?.Scopes.FirstOrDefault(s => s.Id == "pack");

        private static string Counts(Scope s) =>
            s == null ? "no scope" : "timers=" + s.Timers.Count + " handlers=" + s.Handlers.Count + " coroutines=" + s.Own.Count + " ended=" + s.Ended;

        private readonly List<double> cycleMs = new List<double>();

        // One request, then five frames, so that on_start has run; the time to the first frame with the new mode live.
        private IEnumerator Switch(string target, Action request)
        {
            var watch = Stopwatch.StartNew();
            request();
            bool live = false;
            for (int i = 0; i < 30 && !(i >= 5 && live); i++)
            {
                yield return null;
                if (!live && (Ws.Scheduler.ActiveMode?.Key ?? "none") == target)
                {
                    live = true;
                    cycleMs.Add(watch.Elapsed.TotalMilliseconds);
                }
            }
        }

        // What the round mode counted itself, from its last "round started" line: starts, stops and player_joined seen.
        private (int Rounds, int Stops, int Saw) LastRound()
        {
            var match = Lines().Select(l => Regex.Match(l, "\\[" + TestPacks.Modes + "\\] round started (\\d+) stops=(\\d+) saw=(\\d+)"))
                .LastOrDefault(m => m.Success);
            int Group(int i) => int.Parse(match.Groups[i].Value, CultureInfo.InvariantCulture);
            return match == null ? (0, 0, 0) : (Group(1), Group(2), Group(3));
        }

        // count switches to the round mode and back; command(i) says whether the i-th goes through the console.
        private IEnumerator CycleChecks(int count, Func<int, bool> byCommand)
        {
            var addOn = AddOnScope();
            var counts = Counts(addOn);
            Check("W6 hello's add-on scope is there", addOn != null, counts);
            int hello = CountLines("hello add-on");
            var first = LastRound();        // the mode is off here: each of these rounds has stopped
            int done = 0, commands = 0;
            int ticks = Ticks();
            float t0 = Time.realtimeSinceStartup;
            var replies = new List<string>();
            var problems = new List<string>();
            cycleMs.Clear();
            for (int i = 0; i < count; i++)
            {
                bool command = byCommand(i);
                Action on = command
                    ? () => ModConsole.Execute(this, Net.LocalPlayers[0], "mode round", (t, e) => replies.Add(t))
                    : (Action)(() => Ws.ModeSetting.Value = RoundKey);
                Action off = command
                    ? () => ModConsole.Execute(this, Net.LocalPlayers[0], "mode none", (t, e) => replies.Add(t))
                    : (Action)(() => Ws.ModeSetting.Value = "none");
                string at = "cycle " + (i + 1) + (command ? " (command)" : " (setting)") + ": ";

                yield return Switch(RoundKey, on);
                var active = Ws.Scheduler.ActiveMode;
                if (active == null || active.Key != RoundKey)
                {
                    problems.Add(at + "the mode didn't start; " + replies.LastOrDefault());
                    continue;
                }
                var scope = active.Scope;
                if (scope.Timers.Count != 1 || scope.Handlers.Count != 1) problems.Add(at + "on_start didn't run once: " + scope);

                yield return Switch("none", off);
                if (Ws.Scheduler.ActiveMode != null) problems.Add(at + "the mode didn't stop");
                // Not QueuedBanners: a 1.2 mode's waiting banners still go out after its end.
                if (!scope.Ended || scope.Timers.Count != 0 || scope.Handlers.Count != 0 || scope.Items != 0 || scope.Own.Count != 0)
                    problems.Add(at + "left behind: " + scope);
                if (AddOnScope() != addOn || addOn.Ended || Counts(addOn) != counts) problems.Add(at + "add-on scope changed: " + Counts(addOn));
                done++;
                if (command) commands++;
            }
            float seconds = Time.realtimeSinceStartup - t0;
            Check("W6 " + count + " mode cycles, each clean", problems.Count == 0 && done == count,
                done + " done, " + problems.Count + " problems: " + string.Join(" | ", problems.Take(5)));
            int wanted = Enumerable.Range(0, count).Count(byCommand);
            Check("W6 " + wanted + " of them by the mode command", commands == wanted, commands.ToString());
            Check("W6 hello's add-on scope is unchanged", AddOnScope() == addOn && Counts(addOn) == counts, counts + " -> " + Counts(AddOnScope()));
            yield return Wait(2f);      // the log limit's allowance is back too
            seconds = Time.realtimeSinceStartup - t0;
            Check("W6 hello kept ticking", Ticks() - ticks >= (int)(seconds / 2f), (Ticks() - ticks) + " ticks in " + seconds.ToString("F1") + " s");
            Check("W6 hello's add-on didn't start again", CountLines("hello add-on") == hello, CountLines("hello add-on") + " vs " + hello);
            Num("cycle_ms_avg", cycleMs.Count > 0 ? cycleMs.Average() : -1);
            Num("cycle_count", cycleMs.Count);
            Num("cycle_command_count", commands);
            yield return Switch(RoundKey, () => Ws.ModeSetting.Value = RoundKey);
            Check("W6 ends with the round mode on", Ws.Scheduler.ActiveMode?.Key == RoundKey);
            var last = LastRound();
            Check("W6 every round started and stopped once", last.Rounds == first.Rounds + done + 1 && last.Stops == first.Rounds + done,
                "started " + first.Rounds + " -> " + last.Rounds + ", stopped " + last.Stops + ", " + done + " cycles");
        }

        private IEnumerator CostChecks()
        {
            var samples = new List<double>(300);
            for (int i = 0; i < 300; i++)
            {
                yield return null;
                samples.Add(Ws.LastTickMs);
            }
            Num("tick_ms_avg", samples.Average());
            Num("tick_ms_max", samples.Max());
            Check("W7 hello, the round mode and big are on", Pack(TestPacks.Hello)?.Info.State == PackState.Running &&
                Pack(TestPacks.Big)?.Info.State == PackState.Running && Ws.Scheduler.ActiveMode?.Key == RoundKey);
        }

        private IEnumerator UnloadChecks()
        {
            foreach (var id in TestPacks.SwitchedOn) Ws.PackSettings[id].Value = false;
            yield return Frames(3);
            var packs = Ws.Scheduler.Packs.ToList();
            var scopes = packs.SelectMany(p => p.Scopes).ToList();
            var handles = packs.Select(p => p.Handles).ToList();
            var addOn = AddOnScope();
            var mode = Ws.Scheduler.ActiveMode?.Scope;
            Check("W8 add-on and mode scopes are live before leaving", addOn != null && mode != null && scopes.Contains(addOn) && scopes.Contains(mode),
                string.Join("; ", scopes));
            int from = Lines().Count();
            LeaveToMainMenu();
            var o = new Outcome();
            yield return Until(() => OnMainMenu, 120f, o);
            Check("W8 the main menu loads", o.Ok);
            unloaded = o.Ok;
            yield return Wait(2f);

            var after = Lines().Skip(from).ToList();
            int stop = after.FindIndex(l => l.Contains("round stopped"));
            Check("W8 the mode's on_stop ran", stop >= 0, "round stopped at " + stop);
            foreach (var p in packs)
                Check("W8 " + p.Info.Id + " is stopped", p.Info.State == PackState.Stopped || p.Info.State == PackState.Faulted || p.Info.State == PackState.NotLoaded,
                    p.Info.State.ToString());
            Check("W8 no pack is left", Ws.Scheduler.Packs.Count == 0 && Ws.Scheduler.ActiveMode == null, Ws.Scheduler.Packs.Count.ToString());
            Check("W8 the queues are empty", packs.All(p => p.Queue.Count == 0), string.Join(" ", packs.Select(p => p.Info.Id + "=" + p.Queue.Count)));
            var left = scopes.Where(s => !s.Ended || s.Timers.Count != 0 || s.Handlers.Count != 0).ToList();
            Check("W8 every scope is ended and empty", left.Count == 0, scopes.Count + " scopes; " + string.Join("; ", left));
            Check("W8 no handle is left", handles.All(h => h.Count == 0), handles.Sum(h => h.Count).ToString());
            Check("W8 the module's undo ran once per start", made > 0 && undone == made, made + " made, " + undone + " undone");
        }

        // ---------------------------------------------------------------- cleanup

        protected override void Restore()
        {
            RestoreTier1();
            RestoreTag();
            RestoreClosed();
            RestoreHostConfig();
            RestoreDev();
            if (grantNoted) Approved().Value = notedGrant;
            log?.Dispose();
            if (!unloaded && log != null) Info("NOTE world settings left on");
            if (!wrotePacks || !Directory.Exists(ScriptsRoot)) return;
            foreach (var dir in Directory.GetDirectories(ScriptsRoot, "ws-test-*")) Directory.Delete(dir, true);
            if (createdScripts && !Directory.EnumerateFileSystemEntries(ScriptsRoot).Any()) Directory.Delete(ScriptsRoot);
            Info("test packs removed; CWAN/scripts " + (Directory.Exists(ScriptsRoot) ? "kept" : "removed"));
        }
    }
}
