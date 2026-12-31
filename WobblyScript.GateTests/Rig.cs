using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    internal sealed class GateCase
    {
        public string Name;
        public Func<string> Run;
    }

    internal sealed class GateFailure : Exception
    {
        public GateFailure(string message) : base(message) { }
    }

    internal static class Check
    {
        public static void That(bool ok, string what)
        {
            if (!ok) throw new GateFailure(what);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new GateFailure(what + ": expected " + expected + ", got " + actual);
        }
    }

    /// <summary>One fresh runtime: a test host, a scheduler on a fake clock, and packs held in memory.</summary>
    internal sealed class Rig
    {
        public const double FrameSeconds = 0.016;

        public readonly TestHost Host = new TestHost();
        public readonly Clock Clock;
        public readonly Scheduler S;
        public readonly TestModules Modules;
        public readonly PlayerDiff Diff = new PlayerDiff();
        public int Frames;
        /// <summary>Frames between two looks at the players; the plugin's is 15.</summary>
        public int PollEvery = 1;
        /// <summary>Set by a case whose pack calls the names of the other version on purpose.</summary>
        public bool OldNamesOnPurpose;

        public Rig(bool realClock = false, Options options = null)
        {
            Clock = realClock ? Clock.Real() : Clock.Fake();
            Host.Clock = Clock;
            options = options ?? new Options();
            if (options.Spawnables == null) options.Spawnables = () => Things;
            if (options.GrantApproved == null) options.GrantApproved = (pack, grant) => Approved.Contains(pack + "/" + grant);
            S = new Scheduler(Host, Clock, options);
            Modules = TestModules.Register(S.Modules);
            S.Init();
            S.Diff = Diff;
            Diff.Poll(S, Host);
        }

        /// <summary>What packs can spawn: three props, two vehicles, and an id with a second row for a newer prefab.</summary>
        public readonly List<SpawnRow> Things = new List<SpawnRow>
        {
            Thing("flag", SpawnRow.PropKind, "tv studio", "Flag Prop", "f1"),
            Thing("beach_ball", SpawnRow.PropKind, "sports", "BeachBall", "b1"),
            Thing("golf_cart", SpawnRow.VehicleKind, "land vehicles", "GolfCart", "g1"),
            Thing("apple", SpawnRow.PropKind, "food", "Apple", "a1"),
            Thing("apple", SpawnRow.PropKind, "food", "Apple", "a2"),
            Thing("taxi", SpawnRow.VehicleKind, "land vehicles", "Taxi", "t1"),
        };

        internal static SpawnRow Thing(string id, string kind, string group, string label, string prefab) =>
            new SpawnRow { Id = id, Kind = kind, Group = group, Label = label, Prefab = prefab };

        public static string Manifest(string id, string extra = "", string runtime = "0.1") =>
            "{ \"id\": \"" + id + "\", \"name\": \"" + id + "\", \"version\": \"0.1.0\", \"wobblyscript\": \"" + runtime + "\"" + extra + " }";

        /// <summary>What modules made with <see cref="Module"/> reported.</summary>
        public readonly List<(string What, Exception Error)> Reports = new List<(string, Exception)>();

        /// <summary>The permissions the host approved, by &lt;pack&gt;/&lt;grant&gt;.</summary>
        public readonly HashSet<string> Approved = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>A module of another mod, through the public facade.</summary>
        public ScriptModule Module(string name, int major = 1, string grant = null, string label = null,
            string owner = "testmod") => ScriptModule.Create(S, owner,
            (what, e) => Reports.Add((what, e)), name, major, 0, ScriptSide.Server, ScriptSession.Any, grant, label);

        /// <summary>A handle kind of another mod, through the public facade.</summary>
        public ScriptHandleKind<T> Kind<T>(string name, Func<T, bool> isValid) where T : class =>
            ScriptHandleKind<T>.Create(S, (what, e) => Reports.Add((what, e)), name, isValid);

        // Another mod's module is only there for a pack that lists it: the test modules are listed for the packs that use them.
        private static string WithUses(string manifestExtra, string main, (string Path, string Text)[] files)
        {
            if (manifestExtra.Contains("\"uses\"")) return manifestExtra;
            var used = new[] { "test.spawn", "test.boom", "test.call" }.Where(m =>
                (main != null && main.Contains("use('" + m + "'")) || files.Any(f => f.Text.Contains("use('" + m + "'"))).ToList();
            return used.Count == 0 ? manifestExtra
                : manifestExtra + ", \"uses\": { " + string.Join(", ", used.Select(m => "\"" + m + "\": 1")) + " }";
        }

        // 1.2 has the modes in the manifest: what a script registers is listed there, each id as its own name.
        private static string WithModes(string manifestExtra, string main)
        {
            if (manifestExtra.Contains("\"modes\"")) return manifestExtra;
            var ids = Regex.Matches(main, "modes\\.register\\s*\\{\\s*id\\s*=\\s*[\"']([a-z0-9_.-]+)[\"']").Cast<Match>()
                .Select(m => m.Groups[1].Value).Distinct().ToList();
            return ids.Count == 0 ? manifestExtra
                : manifestExtra + ", \"modes\": [" + string.Join(", ", ids.Select(i => "{ \"id\": \"" + i + "\", \"name\": \"" + i + "\" }")) + "]";
        }

        public static PackDir Dir(string id, string main, string manifestExtra = "", params (string Path, string Text)[] files)
        {
            manifestExtra = WithUses(manifestExtra, main, files);
            var memory = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                [PackManifest.FileName] = Encoding.UTF8.GetBytes(Manifest(id, manifestExtra)),
            };
            if (main != null) memory["server/main.lua"] = Encoding.UTF8.GetBytes(main);
            foreach (var f in files) memory[f.Path] = Encoding.UTF8.GetBytes(f.Text);
            return new PackDir { Id = id, Folder = id, Where = "memory/" + id, Memory = memory };
        }

        public static PackInfo Info(PackDir dir)
        {
            var info = new PackInfo { Id = dir.Id, Dir = dir, State = PackState.Off };
            info.Manifest = PackSource.ReadManifest(dir, out var error);
            if (error != null)
            {
                info.State = PackState.Refused;
                info.Reason = error;
            }
            return info;
        }

        public PackInfo Last;

        public PackRuntime Start(PackDir dir)
        {
            Last = Info(dir);
            if (Last.Manifest != null) CheckLogCalls(Last.Manifest.Old, Sources(dir));
            return S.StartPack(Last, Side.Server, Host.Session);
        }

        private static IEnumerable<string> Sources(PackDir dir) => dir.Memory != null
            ? dir.Memory.Where(f => f.Key.EndsWith(".lua", StringComparison.Ordinal)).Select(f => Encoding.UTF8.GetString(f.Value))
            : LuaFiles(new DirectoryInfo(dir.Folder)).Select(f => File.ReadAllText(f.FullName));

        // Links aren't followed: one case's pack links back to its own folder.
        private static IEnumerable<FileInfo> LuaFiles(DirectoryInfo folder) => folder.GetFiles("*.lua")
            .Concat(folder.GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).SelectMany(LuaFiles));

        // 1.2 packs write print and warn, older ones log.*: the log line is the same, so only this keeps them apart.
        private void CheckLogCalls(bool old, IEnumerable<string> sources)
        {
            if (OldNamesOnPurpose) return;
            var other = old ? @"(?<![.:\w])(print|warn)\s*\(" : @"\blog\.(info|warn|error)\b";
            if (sources.Any(text => Regex.IsMatch(text, other)))
                throw new GateFailure(old ? "an old pack uses print" : "a 1.2 pack uses log.*");
        }

        /// <summary>Starts a pack and runs its main chunk and add-on starts.</summary>
        public PackRuntime Load(string id, string main, string manifestExtra = "")
        {
            var pack = Start(Dir(id, main, manifestExtra));
            Check.That(pack != null, id + " didn't start: " + Last.Reason);
            Idle();
            return pack;
        }

        public void Frame()
        {
            if (Clock.TicksPerMs == 10_000 && Clock.Now >= 0) Clock.Advance(FrameSeconds * 1000);
            Host.Time += FrameSeconds;
            Frames++;
            if (Frames % PollEvery == 0) Diff.Poll(S, Host);
            S.Tick();
            Host.PumpViews();
        }

        public void Run(int frames)
        {
            for (int i = 0; i < frames; i++) Frame();
        }

        public bool Busy => S.Packs.Any(p => p.Live && p.Queue.Count > 0);

        /// <summary>Ticks until every queue is empty, at most 200 frames.</summary>
        public void Idle()
        {
            Frame();
            for (int i = 1; i < 200 && Busy; i++) Frame();
        }

        /// <summary>A pack that states 1.2 or <c>runtime</c>; <see cref="Load12"/> loads it.</summary>
        public static PackDir Dir12(string id, string main, string manifestExtra = "", string runtime = "1.2")
        {
            var dir = Dir(id, main, manifestExtra);
            dir.Memory[PackManifest.FileName] = Encoding.UTF8.GetBytes(Manifest(id, WithModes(WithUses(manifestExtra, main,
                new (string Path, string Text)[0]), main), runtime));
            return dir;
        }

        /// <summary><see cref="Load"/> for a pack that states 1.2.</summary>
        public PackRuntime Load12(string id, string main, string manifestExtra = "")
        {
            var pack = Start(Dir12(id, main, manifestExtra));
            Check.That(pack != null, id + " didn't start: " + Last.Reason);
            Idle();
            return pack;
        }

        public static string AddOn(string code, string id = "case") =>
            "addons.register{ id = \"" + id + "\", start = function()\n" + code + "\nend }\n";

        /// <summary>A fresh pack whose add-on runs the code; the runtime stays for inspection.</summary>
        public PackRuntime Case(string code)
        {
            var pack = Start(Dir("case", AddOn(code)));
            Check.That(pack != null, "didn't start: " + Last.Reason);
            Idle();
            Check.That(!Busy, "still busy after 200 frames");
            return pack;
        }

        /// <summary>Runs code as a new add-on work item of a loaded pack; returns its result, or null when it failed.</summary>
        public DynValue Eval(PackRuntime pack, string code)
        {
            Check.That(pack.Script != null, "the pack has no Script");
            CheckLogCalls(pack.Old, new[] { code });
            DynValue result = null;
            var scope = pack.NewScope("addon:eval" + Frames);
            S.Enqueue(new WorkItem
            {
                Pack = pack, Scope = scope, Fn = pack.Script.LoadString(code, null, "eval"), What = "eval",
                Done = r => result = r,
            });
            Idle();
            pack.EndScope(scope, "eval done", false);
            return result;
        }

        public void NextCallWorks(PackRuntime pack)
        {
            var r = Eval(pack, "return 1+1");
            Check.That(r != null && r.Number == 2, "the next call doesn't work: " + LastErrors());
        }

        public string LastErrors() =>
            string.Join(" | ", Host.Logs.Where(l => l.StartsWith("Error") || l.StartsWith("Warning")).Reverse().Take(3));

        /// <summary>The log holds an error or warning containing the text.</summary>
        public void Expect(string text)
        {
            Check.That(Host.Logs.Any(l => !l.StartsWith("Info") && l.Contains(text)),
                "no \"" + text + "\" in: " + LastErrors());
        }
    }
}
