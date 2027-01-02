using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using WobblyScript.Core;
using WobblyScript.GateTests;

namespace WobblyScript.Testing
{
    /// <summary>
    /// Runs Lua against a mod's module without the game: a session with one player, Alice, and a clock that only
    /// <see cref="Wait"/> moves. Not part of WobblyScript.dll, and it can change with any version.
    /// </summary>
    public sealed class ScriptBench
    {
        private const double FrameSeconds = 0.016;

        private readonly TestHost host = new TestHost();
        private readonly Scheduler scheduler;
        private readonly PlayerDiff players = new PlayerDiff();
        private readonly List<ScriptModule> modules = new List<ScriptModule>();
        private readonly List<string> problems = new List<string>();
        private int runs;

        // Before the code, on its first line so that the line numbers in errors are right: makes text of what it returns.
        private const string Shown = "return (function(...) local t = {} for i = 1, select('#', ...) do t[i] = tostring((select(i, ...))) end " +
            "return table.concat(t, ' ') end)((function() ";

        /// <param name="devMode">As the player's setting: the log also has every refusal.</param>
        public ScriptBench(bool devMode = false)
        {
            MoonSharpSetup.Init(_ => { });
            host.Clock = Clock.Real();
            scheduler = new Scheduler(host, host.Clock, new Options { DevMode = () => devMode, GrantApproved = (pack, grant) => true });
            scheduler.Init();
            scheduler.Diff = players;
        }

        /// <summary>A module that scripts can use: give it to the method that makes your declarations.</summary>
        public ScriptModule Module(string name, int major = 1, string grant = null)
        {
            var module = ScriptModule.Create(scheduler, "bench", (what, e) => problems.Add(what + ": " + e.Message), name, major, 0,
                ScriptSide.Server, ScriptSession.Any, grant, null);
            modules.Add(module);
            return module;
        }

        /// <summary>What was wrong with your declarations, and what your functions threw.</summary>
        public IReadOnlyList<string> Problems => problems;
        /// <summary>The log, each line with its level in front.</summary>
        public IReadOnlyList<string> Log => host.Logs;
        /// <summary>What the host's feed got.</summary>
        public IReadOnlyList<string> Feed => host.Feeds;

        /// <summary>
        /// Starts a pack whose main.lua is <paramref name="lua"/>, with every module so far and its permission, and with a mode
        /// for each <c>modes.register{ id = "..."</c> in it.
        /// </summary>
        public void Start(string pack, string lua)
        {
            var made = modules.Where(m => m.Registered).Select(m => m.Def).ToList();
            var modes = Regex.Matches(lua, "modes\\.register\\s*\\{\\s*id\\s*=\\s*[\"']([a-z0-9_.-]+)[\"']").Cast<Match>()
                .Select(m => m.Groups[1].Value).Distinct();
            var manifest = "{ \"id\": \"" + pack + "\", \"name\": \"" + pack + "\", \"version\": \"1.0.0\", \"wobblyscript\": \"1.2\", \"uses\": { " +
                string.Join(", ", made.Select(d => "\"" + d.Name + "\": " + d.Major)) + " }, \"permissions\": [" +
                string.Join(", ", made.Where(d => d.Grant != null).Select(d => "\"" + d.Grant + "\"").Distinct()) + "], \"modes\": [" +
                string.Join(", ", modes.Select(m => "{ \"id\": \"" + m + "\", \"name\": \"" + m + "\" }")) + "] }";
            var dir = new PackDir
            {
                Id = pack, Folder = pack, Where = "bench/" + pack,
                Memory = new Dictionary<string, byte[]>(StringComparer.Ordinal)
                {
                    [PackManifest.FileName] = Encoding.UTF8.GetBytes(manifest), ["server/main.lua"] = Encoding.UTF8.GetBytes(lua),
                },
            };
            var info = new PackInfo { Id = pack, Dir = dir, State = PackState.Off };
            info.Manifest = PackSource.ReadManifest(dir, out var error);
            if (error == null) scheduler.StartPack(info, Side.Server, host.Session);
            Settle();
            if (error != null || info.State != PackState.Running) throw new InvalidOperationException(pack + " didn't start: " + (error ?? info.Reason));
        }

        /// <summary>
        /// Runs Lua in a started pack, as if it stood in its main.lua: what it sets stays until the pack stops. Gives what the
        /// code returns, as print shows it with a space between two values, or "error: " and the error's text.
        /// </summary>
        public string Run(string pack, string lua)
        {
            var runtime = Live(pack);
            string answer = "error: it is still waiting, or its pack was stopped";
            var file = "run" + ++runs;
            var compiled = Compiler.CompileAll(runtime.Script, pack, new[] { new PackFile { Path = file, Source = Shown + lua + "\nend)())" } });
            if (compiled.Error != null) return "error: " + compiled.Error;
            scheduler.Enqueue(new WorkItem
            {
                Pack = runtime, Scope = runtime.LoadScope, Fn = compiled.Chunks[file], What = file,
                Done = r => answer = r.String, Failed = why => answer = "error: " + why,
            });
            Settle();
            return answer;
        }

        /// <summary>Starts a pack's game mode, as "pack:mode", and ends the running one; null only ends it.</summary>
        public void Mode(string key)
        {
            scheduler.RequestMode(key ?? "none");
            Settle();
        }

        /// <summary>Stops a pack, as at the end of the session: what it set is put back.</summary>
        public void Stop(string pack) => Live(pack).Stop("the test", true);

        /// <summary>Lets time pass, frame by frame.</summary>
        public void Wait(double seconds)
        {
            for (double end = host.Time + seconds; host.Time < end;) Frame();
        }

        private PackRuntime Live(string pack)
        {
            var runtime = scheduler.Get(pack);
            return runtime != null && runtime.Live ? runtime : throw new InvalidOperationException(pack + " isn't running");
        }

        private void Frame()
        {
            host.Time += FrameSeconds;
            players.Poll(scheduler, host);      // what raises players.joined and the rest
            scheduler.Tick();
            scheduler.ApplyControl();
        }

        // Until nothing is queued any more; what waits for a time goes on in Wait.
        private void Settle()
        {
            Frame();
            for (int i = 0; i < 200 && scheduler.Packs.Any(p => p.Live && p.Queue.Count > 0); i++) Frame();
        }
    }
}
