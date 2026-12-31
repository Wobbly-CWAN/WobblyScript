using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal sealed class CommandDef
    {
        public string Name;
        public string Help;
        public bool HostOnly;
        /// <summary>The mode of the same pack it works in, or null for always.</summary>
        public string Mode;
        public DynValue Fn;
    }

    /// <summary>
    /// The packs' commands: <c>commands.register</c>, and what the one console command <c>cmd &lt;name&gt; [words]</c> does with them.
    /// </summary>
    internal sealed class PackCommands
    {
        private static readonly Regex NameRule = new Regex("^[a-z0-9][a-z0-9_-]{0,31}\\z");

        private readonly Scheduler scheduler;

        public PackCommands(Scheduler scheduler) { this.scheduler = scheduler; }

        public static DynValue Register(CallCtx c)
        {
            var pack = c.Pack;
            if (pack.Phase != Phase.Loading) throw CoreApi.Late(c);
            var t = c.ArgTable(0);
            if (!pack.Old && !t.Get("name").IsNil()) throw new ScriptRuntimeException("name is called id since 1.2");
            var key = pack.Old ? "name" : "id";
            var name = Text(c, t, key, null);
            if (!NameRule.IsMatch(name))
                throw new ScriptRuntimeException(c.Name + ": " + key + " '" + name + "' must match [a-z0-9][a-z0-9_-]{0,31}");
            var help = Texts.Cut(Text(c, t, "help", ""), Limits.MaxHelpChars).Replace('\r', ' ').Replace('\n', ' ');
            var who = Text(c, t, "who", "host");
            if (who != "host" && who != "everyone") throw new ScriptRuntimeException(c.Name + ": who must be \"host\" or \"everyone\"");
            var mode = t.Get("mode").IsNil() ? null : Text(c, t, "mode", null);
            var run = t.Get("run");
            if (run.Type != DataType.Function) throw new ScriptRuntimeException(c.Name + ": run must be a function");
            if (pack.Commands.Any(x => x.Name == name)) throw new ScriptRuntimeException(c.Name + ": command '" + name + "' is already registered");
            if (pack.Commands.Count >= Limits.MaxCommands) throw new ScriptRuntimeException(c.Name + ": too many commands (max " + Limits.MaxCommands + ")");
            pack.Commands.Add(new CommandDef { Name = name, Help = help, HostOnly = who == "host", Mode = mode, Fn = run });
            return DynValue.Nil;
        }

        private static string Text(CallCtx c, Table t, string key, string fallback)
        {
            var v = t.Get(key);
            if (v.IsNil() && fallback != null) return fallback;
            if (v.Type != DataType.String) throw new ScriptRuntimeException(c.Name + ": " + key + " must be a string");
            return v.String;
        }

        /// <param name="words">What followed <c>cmd</c>.</param>
        /// <param name="typedBy">Who typed it, or null when they have no player (0 is a player: the host's first).</param>
        /// <param name="remote">A joined player: what goes wrong in the command isn't counted against the pack.</param>
        /// <param name="isHost">The host's player 1: may run the host-only commands.</param>
        /// <param name="error">Whether the answer is a refusal.</param>
        /// <returns>The answer for who typed it.</returns>
        public string Run(IReadOnlyList<string> words, uint? typedBy, bool remote, bool isHost, out bool error)
        {
            error = true;
            if (!typedBy.HasValue) return "join a world first";
            uint player = typedBy.Value;
            var all = scheduler.Packs.Where(p => p.Live && p.Info.State == PackState.Running)
                .SelectMany(p => p.Commands.Select(c => (Pack: p, Command: c))).ToList();
            if (words.Count == 0)
            {
                error = false;
                var lines = all.Where(x => (isHost || !x.Command.HostOnly) && (x.Command.Mode == null || ModeOf(x.Pack, x.Command) != null))
                    .Select(x => (all.Count(y => y.Command.Name == x.Command.Name) > 1 ? x.Pack.Info.Id + ":" : "") + x.Command.Name
                        + (x.Command.Help.Length == 0 ? "" : ": " + x.Command.Help)).ToList();
                return lines.Count == 0 ? "no commands" : string.Join("\n", lines);
            }
            var name = words[0];
            var matches = all.Where(x => x.Pack.Info.Id + ":" + x.Command.Name == name || x.Command.Name == name).ToList();
            if (matches.Count == 0) return "unknown command " + Texts.Cut(name, Limits.TraceNameChars);
            if (matches.Count > 1)
                return "more than one pack has " + name + ": " + string.Join(", ", matches.Select(x => x.Pack.Info.Id + ":" + x.Command.Name));
            var (pack, command) = matches[0];
            if (command.HostOnly && !isHost) return "only the host can use " + command.Name;
            if (words.Count - 1 > Limits.MaxCommandWords) return "too many words (max " + Limits.MaxCommandWords + ")";
            if (words.Skip(1).Any(w => w.Length > Limits.MaxWordChars)) return "a word is too long (max " + Limits.MaxWordChars + " characters)";
            var scope = command.Mode == null ? pack.CommandScope : ModeOf(pack, command);
            if (scope == null) return command.Name + " only works in game mode " + pack.Info.Id + ":" + command.Mode;
            if (remote && pack.ShutOut(player, scheduler.Host.RealTime))
                return pack.Info.Id + " refuses your commands for a while: too many of them failed";
            // One at a time: heavy commands typed faster than they run would hold up the pack's events. One that waits is still running.
            if (remote && (pack.Queue.Any(w => w.IsCommand && w.RemoteFrom == player)
                    || pack.Scopes.Any(s => s.Sleepers.Any(w => w.IsCommand && w.RemoteFrom == player))))
                return pack.Info.Id + " is still running your last command";
            if (pack.Queue.Capped >= Limits.MaxQueue) return pack.Info.Id + " is busy";
            var info = scheduler.Host.PlayerById(player);
            if (info == null) return "join a world first";

            var args = new Table(pack.Script);
            foreach (var word in words.Skip(1)) args.Append(DynValue.NewString(word));
            scheduler.Enqueue(new WorkItem
            {
                Pack = pack, Scope = scope, Fn = command.Fn, IsCommand = true, What = "command " + command.Name, Actor = player,
                RemoteFrom = remote ? player : (uint?)null, FromRemote = remote, About = player,
                Done = pack.Old ? (Action<DynValue>)null : result => Answer(player, remote, result),
                Args = new[] { pack.Handles.Get(player, info), DynValue.NewTable(args) },
            });
            error = false;
            return "sent to " + pack.Info.Id;
        }

        private const string NoAnswer = "a command answers with text, a number or false and a reason";

        // 1.2: what run returned goes to whoever typed the command.
        private void Answer(uint player, bool remote, DynValue result)
        {
            var values = result.Type == DataType.Tuple ? result.Tuple : new[] { result };
            var first = values.Length > 0 ? values[0].ToScalar() : DynValue.Nil;
            if (first.IsNil() || first.Type == DataType.Boolean && first.Boolean) return;
            bool refused = first.Type == DataType.Boolean;
            var said = !refused ? first : values.Length > 1 ? values[1].ToScalar() : DynValue.Nil;
            bool answers = said.Type == DataType.String || said.Type == DataType.Number;
            var text = answers ? said.CastToString() : NoAnswer;
            // A joined player's screen gets no tags or control characters from a script.
            if (remote) text = Texts.Clean(text);
            if (scheduler.Host.PlayerById(player) != null)
                scheduler.Host.Answer(player, Texts.Cut(text, Limits.AnswerChars), refused || !answers);
        }

        // The active mode's scope, when it is the one the command names.
        private Scope ModeOf(PackRuntime pack, CommandDef command)
        {
            var active = scheduler.ActiveMode;
            return active != null && active.Pack == pack && active.Mode.Id == command.Mode ? active.Scope : null;
        }
    }
}
