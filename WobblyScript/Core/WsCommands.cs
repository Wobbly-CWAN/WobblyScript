using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WobblyScript.Core
{
    /// <summary>What <c>ws</c> does besides listing the packs: errors, budget, modules, spawnables and saved data;
    /// reload and run in dev mode.</summary>
    internal static class WsCommands
    {
        public const string Usage = "usage: ws list | errors [pack] | budget <pack> | modules | spawnables [filter] | reload | run <pack> <lua> | " + DataCommands.Usage;
        private const string NeedsDev = " needs dev mode: set DevMode = true under [Dev] in WobblyScript's config";
        private const string RunScope = "dev:run";
        private static int runs;

        /// <summary>
        /// <c>words</c> is what followed <c>ws</c>; <c>line</c> the whole line as typed, since the words lose quotes;
        /// <c>confirmed</c> whether it ended with "confirm", which the words don't keep; <c>actor</c> the player who typed it, or null; <c>reload</c> asks for a reload, false when no packs run in this world.
        /// </summary>
        public static void Run(Scheduler scheduler, IReadOnlyList<string> words, string line, bool confirmed, uint? actor, bool devMode, Func<bool> reload,
            Action<string> reply, Action<string> error)
        {
            var what = words.Count > 0 ? words[0] : "";
            if (what == "errors" && words.Count <= 2) Errors(scheduler, words.Count == 2 ? words[1] : null, reply);
            else if (what == "budget" && words.Count == 2) Budget(scheduler, words[1], reply, error);
            else if (what == "modules" && words.Count == 1) Modules(scheduler, reply);
            else if (what == "spawnables" && words.Count <= 2) Spawnables(scheduler, words.Count == 2 ? words[1] : "", reply);
            else if (what == "data") DataCommands.Run(scheduler, words.Skip(1).ToList(), confirmed, reply, error);
            else if (what == "reload" && words.Count == 1)
            {
                if (!devMode) error("ws reload" + NeedsDev);
                else if (!reload()) error("no script packs run in this world");
                else reply("reloading the script packs");
            }
            else if (what == "run")
            {
                var lua = LuaOf(line);
                if (!devMode) error("ws run" + NeedsDev);
                else if (words.Count < 2 || lua.Length == 0) error(Usage);
                else RunLua(scheduler, words[1], lua, actor, reply, error);
            }
            else error(Usage);
        }

        private static void Errors(Scheduler scheduler, string pack, Action<string> reply)
        {
            var ids = pack != null ? new List<string> { pack } : scheduler.Errors.Keys.OrderBy(id => id, StringComparer.Ordinal).ToList();
            bool any = false;
            foreach (var id in ids)
            {
                if (!scheduler.Errors.TryGetValue(id, out var kept)) continue;
                any = true;
                foreach (var entry in kept)
                    foreach (var text in ("[" + id + "] " + entry).Split('\n')) reply(text);
            }
            if (!any) reply(pack == null ? "no script errors" : "no errors from " + pack);
        }

        private static void Budget(Scheduler scheduler, string id, Action<string> reply, Action<string> error)
        {
            var pack = scheduler.Get(id);
            if (pack == null || !pack.Live)
            {
                error(id + " isn't running");
                return;
            }
            reply(id + ": last frame " + Cost(pack.FrameInstructions, pack.FrameMs, pack.FrameAlloc)
                + "; peak " + Cost(pack.PeakInstructions, pack.PeakMs, pack.PeakAlloc));
        }

        private static string Cost(long instructions, double ms, long alloc) =>
            string.Format(CultureInfo.InvariantCulture, "{0} instructions, {1:F2} ms, {2:F2} MB", instructions, ms, alloc / 1048576.0);

        private static void Modules(Scheduler scheduler, Action<string> reply)
        {
            foreach (var m in scheduler.Modules.All.OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Major))
                reply(m.Name + " " + m.Major + "." + m.Minor + ", " + m.Owner + (m.Grant == null ? "" : ", permission " + m.Grant) +
                    (m.Lua.Count == 0 ? "" : ", Lua: " + string.Join(" ", m.Lua.Select(f => f.Name))));
        }

        private static void Spawnables(Scheduler scheduler, string filter, Action<string> reply)
        {
            bool any = false;
            foreach (var row in scheduler.Objects.Listed(filter))
            {
                any = true;
                reply(row.Id + " (" + row.Kind + ", " + row.Group + ") " + row.Label);
            }
            if (!any) reply("nothing to spawn matches");
        }

        /// <summary>Everything after the line's third word: <c>ws run &lt;pack&gt; &lt;lua&gt;</c>.</summary>
        private static string LuaOf(string line)
        {
            int i = 0;
            for (int word = 0; word < 3; word++)
            {
                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
            }
            return line.Substring(i).Trim();
        }

        // Queued like any other work, so the same limits hold. What it makes lasts until the next run.
        private static void RunLua(Scheduler scheduler, string id, string lua, uint? actor, Action<string> reply, Action<string> error)
        {
            var pack = scheduler.Get(id);
            if (pack == null || !pack.Live || pack.Info.State != PackState.Running)
            {
                error(id + " isn't running");
                return;
            }
            foreach (var old in pack.Scopes.Where(s => s.Id == RunScope).ToList()) pack.EndScope(old, "ws run", false);
            const string file = "ws run";
            var compiled = Compiler.CompileAll(pack.Script, id, new[] { new PackFile { Path = file, Source = lua } });
            if (compiled.Error != null)
            {
                error(compiled.Error);
                return;
            }
            if (pack.Queue.Capped >= Limits.MaxQueue)
            {
                error(id + " is busy");
                return;
            }
            // Numbered: the same error from the next run is logged again.
            scheduler.Enqueue(new WorkItem
            {
                Pack = pack, Scope = pack.NewScope(RunScope), Fn = compiled.Chunks[file], What = file + " " + ++runs, Actor = actor,
            });
            reply("running in " + id);
        }
    }
}
