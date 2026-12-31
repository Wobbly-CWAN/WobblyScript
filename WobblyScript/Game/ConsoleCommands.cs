using System.Linq;
using ModdingToolkit;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>The console commands: ws and mode for the host, and cmd for the packs' own commands.</summary>
    internal static class ConsoleCommands
    {
        public static void Add(WobblyScriptPlugin plugin)
        {
            ModConsole.Add(plugin, new ModCommand("ws", "ws list|errors|budget|modules: the script packs; ws data: what they saved; ws reload|run: dev mode", c => Ws(plugin, c))
                { Audience = ModAudience.HostOnly });
            ModConsole.Add(plugin, new ModCommand("mode", "mode [<key>|<id>|none]: show or switch the game mode", c => Mode(plugin, c))
                { Audience = ModAudience.HostOnly });
            // One command for every pack's: the toolkit can't remove a console command again.
            ModConsole.Add(plugin, new ModCommand("cmd", "cmd [<name> [words]]: run a script pack's command", c => Cmd(plugin, c))
                { Runs = ModCommandRuns.OnHost, Audience = ModAudience.Everyone, Cooldown = 0.5f });
        }

        private static void Cmd(WobblyScriptPlugin plugin, ConsoleCall call)
        {
            bool remote = call.From != null;
            uint? player = call.Player?.NetworkId;
            bool isHost = !remote && call.Player != null && call.Player.CanChangeHostRules;
            var answer = plugin.Scheduler.Commands.Run(call.Words, player, remote, isHost, out bool error);
            if (!error && player.HasValue) plugin.Host.Asked(player.Value, call);
            foreach (var line in answer.Split('\n'))
                if (error) call.Error(line);
                else call.Reply(line);
        }

        private static void Ws(WobblyScriptPlugin plugin, ConsoleCall call)
        {
            if (call.Words.Count != 1 || call.Words[0] != "list")
            {
                uint? actor = call.Player?.NetworkId;
                WsCommands.Run(plugin.Scheduler, call.Words, call.Line, actor, plugin.DevMode, plugin.RequestReload, call.Reply, call.Error);
                return;
            }
            var packs = plugin.Registry.Packs;
            if (packs.Count == 0) call.Reply("no script packs in CWAN/scripts/");
            foreach (var info in packs)
            {
                var line = info.Id + " " + info.State + (info.Reason == null ? "" : ": " + info.Reason);
                var pack = info.State == PackState.Duplicate ? null : plugin.Scheduler.Get(info.Id);
                if (pack?.Files != null)
                    line += ", " + pack.Files.Files.Count + " files, " + pack.Files.Files.Sum(f => f.Bytes) + " bytes";
                if (pack != null && pack.AddOns.Count > 0)
                    line += ", add-ons: " + string.Join(" ", pack.AddOns.Select(a => a.Id + (a.Failed ? " (failed)" : "")));
                if (pack != null && pack.Modes.Count > 0) line += ", modes: " + string.Join(" ", pack.Modes.Select(m => m.Id + plugin.Scheduler.ModeNote(info.Id + ":" + m.Id)));
                call.Reply(line);
                if (pack == null) continue;
                foreach (var scope in pack.Scopes) call.Reply("  " + scope);
            }
            call.Reply("active mode: " + (plugin.Scheduler.ActiveMode?.Key ?? "none"));
        }

        private static void Mode(WobblyScriptPlugin plugin, ConsoleCall call)
        {
            var scheduler = plugin.Scheduler;
            if (call.Args.Count == 0)
            {
                call.Reply("active mode: " + (scheduler.ActiveMode?.Key ?? "none"));
                var keys = scheduler.ModeKeys().ToList();
                call.Reply(keys.Count == 0 ? "no game modes" : "modes: " + string.Join(" ", keys));
                return;
            }
            if (call.Args.Count > 1)
            {
                call.Error("usage: mode [<key>|<id>|none]");
                return;
            }
            if (!plugin.Flow.Started)
            {
                call.Error("no script packs run in this world (the game's own Host button stays vanilla; use Custom Game)");
                return;
            }
            var key = scheduler.ResolveModeKey(call.Args[0], out var error);
            if (key == null)
            {
                call.Error(error);
                return;
            }
            plugin.ModeSetting.Value = key;     // the page's path: Changed requests the switch
            scheduler.RequestMode(key);         // no Changed when the value is the same: "none" also drops a starting mode
            call.Reply("game mode: " + key);
        }
    }
}
