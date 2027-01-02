using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal sealed class ActiveMode
    {
        public PackRuntime Pack;
        public ModeDef Mode;
        public Scope Scope;
        /// <summary>What <c>modes.stop</c> was given, "" without a text, null while nobody asked.</summary>
        public string StopText;
        /// <summary>The run that asked.</summary>
        public WorkItem StopItem;
        /// <summary>The map <c>modes.start</c> passed on, or null.</summary>
        public string Map;
        public string Key => Pack.Info.Id + ":" + Mode.Id;
    }

    /// <summary>A mode a script asked for with <c>modes.start</c>, until it is switched on.</summary>
    internal sealed class PendingStart
    {
        public string Key;
        /// <summary>The pack whose script asked; null when a mod did.</summary>
        public PackRuntime Pack;
        /// <summary>The mod that asked, by name; null when a script did.</summary>
        public string By;
        public double At;
        public string Map;
    }

    /// <summary>A mode that starts from free roam, while the other mods are told to step back.</summary>
    internal sealed class WaitingStart
    {
        public string Key;
        public string Map;
        public ModeDecl Mode;
        public string PackId;
        /// <summary>The start that was noted; null for the host's pick and the starting mode.</summary>
        public PendingStart Note;
        /// <summary>Ticks until it is switched on.</summary>
        public int Ticks;
    }

    // The part of the scheduler that switches game modes: one at a time, and what its pack is told.
    internal sealed partial class Scheduler
    {
        /// <summary>From the page or the console; applied at the start of the next Tick.</summary>
        public void RequestMode(string key)
        {
            DropNoted(Replaced);
            DropWaiting(Replaced);
            pendingMode = key;
            stopWhy = null;
            StartingMode = null;
        }

        private const string Replaced = "another game mode was chosen";

        /// <summary>
        /// A mod's start of a mode that a Running pack has. It takes the place of any other wish and is switched on in the next
        /// Tick.
        /// </summary>
        /// <returns>null, or why not.</returns>
        public string RequestHostStart(string by, string key, string map)
        {
            // With "none" still to come, the same mode ends first and starts again.
            if (key == ActiveMode?.Key && pendingMode != "none") return Reasons.ModeRunning;
            DropNoted(Replaced);
            DropWaiting(Replaced);
            StartingMode = null;
            if (pendingMode != "none") pendingMode = null;
            pendingStart = new PendingStart { Key = key, By = by, Map = map, At = Host.RealTime };
            return null;
        }

        /// <summary>A mod's stop: the running mode ends, and a start that waits is taken back.</summary>
        /// <returns>False when no mode runs and none is wanted.</returns>
        public bool RequestHostStop(string by, string why)
        {
            var wanted = waiting?.Key ?? pendingStart?.Key ?? Wish(pendingMode) ?? Wish(StartingMode);
            var key = ActiveMode?.Key ?? wanted;
            if (key == null) return false;
            why = string.IsNullOrEmpty(why) ? null : Texts.Cut(why, Limits.ReasonChars);
            DropNoted(why);
            DropWaiting(why);
            RequestMode("none");
            stopWhy = why;
            Host.Log(LogLevel.Info, "[" + by + "] ended " + key + (why == null ? "" : ": " + why));
            return true;
        }

        private static string Wish(string key) => key == "none" ? null : key;

        // Empties the slot. A mod is waiting to hear about its start; a script isn't.
        private void DropNoted(string why)
        {
            var noted = pendingStart;
            pendingStart = null;
            Refused(noted, why);
        }

        private void DropWaiting(string why)
        {
            var noted = waiting?.Note;
            waiting = null;
            Refused(noted, why);
        }

        private void Refused(PendingStart noted, string why)
        {
            if (noted?.By == null) return;
            var pack = noted.Key.Substring(0, noted.Key.IndexOf(':'));
            var name = Asked(pack)?.Manifest?.Modes.Find(m => pack + ":" + m.Id == noted.Key)?.Name;
            News.Ended(new ScriptModeEnd { Id = noted.Key, Name = name ?? noted.Key, Map = noted.Map, How = "refused", Why = why });
        }

        /// <summary>
        /// A script's <c>modes.start</c>: <paramref name="id"/> is a mode of the pack itself, else what
        /// <see cref="ResolveModeKey"/> finds. It's switched on in a later Tick.
        /// </summary>
        /// <returns>null, or why not.</returns>
        public string RequestStart(PackRuntime pack, string id, string map)
        {
            if (pendingStart != null && pendingStart.Pack != pack) return Reasons.Busy;
            var key = pack.Info.Id + ":" + id;
            if (!ModeKeys().Contains(key))
            {
                key = ResolveModeKey(id, out var error);
                if (key == null) return Texts.Cut(error, Limits.ReasonChars);
                if (key == "none") return "unknown game mode none";
            }
            if (key == (ActiveMode?.Key ?? waiting?.Key)) return Reasons.ModeRunning;
            pendingStart = new PendingStart
            {
                Key = key, Pack = pack, Map = map, At = Math.Max(Host.RealTime, lastScriptStart + Limits.ModeStartSeconds),
            };
            return null;
        }

        /// <summary>A stopped pack's wish goes with it.</summary>
        public void DropStart(PackRuntime pack)
        {
            if (pendingStart?.Pack == pack) pendingStart = null;
            if (waiting?.Note?.Pack == pack) waiting = null;
        }

        // The wishes for a mode, at the start of a Tick. While a start from free roam waits, the later ones wait too.
        private void StartModes()
        {
            var noted = pendingStart;
            if (waiting != null)
            {
                if (--waiting.Ticks > 0) return;
                var due = waiting;
                waiting = null;
                GoTo(due.Key, due.Map, due.Note);
            }
            if (StartingMode != null && !Packs.Any(p => p.Live && p.Info.State == PackState.Loading))
            {
                var key = StartingMode;
                StartingMode = null;
                if (key != "none") Ask(key, null, null);
            }
            if (pendingMode != null)
            {
                var key = pendingMode;
                var why = stopWhy;
                pendingMode = stopWhy = null;
                // A stop never waits, and it alone has a reason.
                if (key == "none")
                {
                    waiting = null;
                    SwitchMode(key, null, why);
                }
                else Ask(key, null, null);
            }
            if (waiting == null) StartNoted(noted);
        }

        // <paramref name="before"/> is what was noted before this Tick: a mod's start that came during it waits for the next.
        private void StartNoted(PendingStart before)
        {
            var noted = pendingStart;
            if (noted == null || Host.RealTime < noted.At || (noted.By != null && noted != before)) return;
            pendingStart = null;
            if (noted.By == null) lastScriptStart = Host.RealTime;
            Ask(noted.Key, noted.Map, noted);
        }

        // From free roam a mode starts Limits.ControlTicks later, so that other mods have stepped back by then. With control
        // already ours, and for a mode that can't start, at once.
        private void Ask(string key, string map, PendingStart note)
        {
            waiting = null;
            if (ActiveMode == null && !Rule.InControl)
            {
                var (pack, mode) = FindMode(key);
                if (mode != null)
                {
                    waiting = new WaitingStart
                    {
                        Key = key, Map = map, Mode = mode.Decl, PackId = pack.Info.Id, Note = note, Ticks = Limits.ControlTicks,
                    };
                    return;
                }
            }
            GoTo(key, map, note);
        }

        private void GoTo(string key, string map, PendingStart note)
        {
            SwitchMode(key, map);
            if (note == null || ActiveMode?.Key != key) return;
            Host.Feed((note.By ?? note.Pack.Name) + " started " + ActiveMode.Mode.Name);
            if (map != null) Host.Log(LogLevel.Info, "[" + (note.By ?? note.Pack.Info.Id) + "] started " + key + ", map " + map);
        }

        /// <summary>Every mode in a Running pack.</summary>
        public IEnumerable<(PackRuntime Pack, ModeDef Mode)> RunningModes() =>
            Packs.Where(p => p.Live && p.Info.State == PackState.Running)
                .SelectMany(p => p.Modes.Select(m => (p, m)));

        public void ModeEnded(ActiveMode ended, string how, string why, string kept = null) =>
            ModeEnded(ended.Key, ended.Mode.Name, ended.Pack.Info.Id, ended.Mode.Decl, ended.Map, how, why, kept);

        // Raises modes.ended. Call it once the mode's scope has ended, so that its own connections don't hear it.
        // <paramref name="kept"/> is a reason for other mods only.
        private void ModeEnded(string key, string name, string pack, ModeDecl decl, string map, string how, string why, string kept = null)
        {
            News.Ended(new ScriptModeEnd { Id = key, Name = name, Map = map, How = how, Why = kept ?? why });
            RaiseCore("modes.ended", null, null, null, null, listener => new[]
            {
                ModeCalls.ModeEntry(listener.Script, key, name, pack, decl, false, map),
                DynValue.NewString(how),
                why == null ? DynValue.Nil : DynValue.NewString(why),
            }, false);
        }

        /// <summary>The keys of every mode in a Running pack.</summary>
        public IEnumerable<string> ModeKeys() => RunningModes().Select(m => m.Pack.Info.Id + ":" + m.Mode.Id);

        /// <summary>A full key, "none", or a bare mode id that exactly one Running pack has.</summary>
        /// <returns>The key, or null with why not.</returns>
        public string ResolveModeKey(string text, out string error)
        {
            error = null;
            var keys = ModeKeys().ToList();
            if (text == "none" || keys.Contains(text)) return text;
            var matches = keys.Where(k => k.Substring(k.IndexOf(':') + 1) == text).ToList();
            if (matches.Count == 1) return matches[0];
            error = matches.Count == 0 ? "unknown game mode " + text : "more than one pack has " + text + ": " + string.Join(", ", matches);
            return null;
        }

        /// <summary>The note of <see cref="ModeNotes"/> in brackets, or nothing.</summary>
        public string ModeNote(string key) => ModeNotes.TryGetValue(key, out var why) ? " (" + why + ")" : "";

        public void SwitchMode(string key, string map = null, string stopped = null)
        {
            // Before the return below: the host may pick None in the second after a game.
            if (key == "none") Rule.LetGo();
            string activeKey = ActiveMode?.Key ?? "none";
            if (key == activeKey) return;
            BeforeModeSwitch?.Invoke();
            PackRuntime pack = null;
            ModeDef mode = null;
            if (key != "none")
            {
                (pack, mode) = FindMode(key);
                if (mode == null)
                {
                    Unknown(key, map);
                    return;
                }
            }
            if (ActiveMode != null)
            {
                var old = ActiveMode;
                old.Pack.EndScope(old.Scope, "mode switch", true);
                // Not when its on_stop got the pack faulted: that has told already.
                if (ActiveMode == old)
                {
                    ActiveMode = null;
                    ModeEnded(old, key == "none" ? "stopped" : "switched", null, key == "none" ? stopped : null);
                }
            }
            if (mode != null)
            {
                // The old mode's on_stop may have faulted this pack.
                if (!pack.Live)
                {
                    Unknown(key, map);
                    return;
                }
                StartMode(pack, mode, map);
            }
            Host.ModeChanged(ActiveMode?.Key ?? "none");
        }

        private (PackRuntime, ModeDef) FindMode(string key) =>
            RunningModes().FirstOrDefault(m => m.Pack.Info.Id + ":" + m.Mode.Id == key);

        private void Unknown(string key, string map)
        {
            int colon = key.IndexOf(':');
            var reason = "unknown";
            var packId = colon > 0 ? key.Substring(0, colon) : "";
            if (asked.TryGetValue(packId, out var info)) reason = info.Reason ?? "the pack has no such mode";
            var text = "game mode " + key + " can't start: " + reason;
            Host.Log(LogLevel.Warning, text);
            Host.Feed(text);
            Host.ModeChanged(ActiveMode?.Key ?? "none");
            var decl = info?.Manifest?.Modes.Find(m => packId + ":" + m.Id == key);
            // With a mode still on, nothing ended: a script would take this for the end of that one. Other mods hear it.
            if (ActiveMode != null)
            {
                News.Ended(new ScriptModeEnd { Id = key, Name = decl?.Name ?? key, Map = map, How = "refused", Why = reason });
                return;
            }
            ModeEnded(key, decl?.Name ?? key, packId, decl, map, "refused", reason);
        }

        private void StartMode(PackRuntime pack, ModeDef mode, string map)
        {
            var scope = pack.NewScope("mode:" + mode.Id);
            scope.Mode = mode;
            var active = new ActiveMode { Pack = pack, Mode = mode, Scope = scope, Map = map };
            var options = new Table(pack.Script);
            if (map != null) options["map"] = map;
            ActiveMode = active;
            ModeNotes.Remove(active.Key);
            News.Moved();
            scope.StartItem = new WorkItem
            {
                Pack = pack, Scope = scope, Fn = mode.OnStart, Args = new[] { DynValue.NewTable(options) }, What = "mode:" + mode.Id + " on_start", IsStart = true,
                Failed = message =>
                {
                    if (scope.Ended) return;
                    // A mode that had waited was running, so it gets its on_stop.
                    pack.EndScope(scope, "on_start failed", scope.StartItem.Waited);
                    // Not the active one any more when on_stop got the pack faulted: that has told already.
                    if (ActiveMode == active)
                    {
                        ActiveMode = null;
                        ModeEnded(active, "failed", Texts.Cut(message, Limits.ReasonChars));
                    }
                    Host.ModeChanged("none");
                    Host.Feed(Texts.Cut(mode.Name + " stopped: " + message, Limits.ReasonChars));
                },
            };
            scope.StartItem.Done = result => Answered(active, result);
            Enqueue(scope.StartItem);
        }

        // on_start refuses with "false, why"; after a wait only in a pack made for 1.3. Anything else than false goes on.
        private void Answered(ActiveMode active, DynValue result)
        {
            var scope = active.Scope;
            if (scope.Ended) return;
            var values = result.Type == DataType.Tuple ? result.Tuple : new[] { result };
            var first = values.Length > 0 ? values[0].ToScalar() : DynValue.Nil;
            if (first.Type != DataType.Boolean || first.Boolean) return;
            var pack = active.Pack;
            if (scope.StartItem.Waited && pack.Info.Manifest.MinRuntime < PackManifest.LateRefusal)
            {
                Once.Log(LogLevel.Warning, pack.Info.Id + " on_start", active.Mode.Id, "[" + pack.Info.Id +
                    "] on_start answered false after a wait, which does nothing: use modes.stop(\"why\")");
                return;
            }
            var second = values.Length > 1 ? values[1].ToScalar() : DynValue.Nil;
            var why = second.Type == DataType.String ? Texts.Cut(second.String, Limits.ReasonChars) : "the mode didn't start";
            EndMode(active, why, true);
        }

        // The script ends its own mode, or keeps it from starting. An empty text leaves no note and no ": why".
        private void EndMode(ActiveMode active, string text, bool refused)
        {
            var verb = refused ? "didn't start" : "ended";
            // A mode that had waited was running, so it gets its on_stop.
            active.Pack.EndScope(active.Scope, verb, !refused || active.Scope.StartItem.Waited);
            if (active.Pack.Script == null) return;      // on_stop ended the pack or the session
            if (ActiveMode == active) ActiveMode = null;
            ModeEnded(active, refused ? "refused" : "finished", text.Length > 0 ? text : null);
            Host.ModeChanged("none");
            var line = active.Mode.Name + " " + verb;
            if (text.Length > 0)
            {
                ModeNotes[active.Key] = text;
                line += ": " + text;
            }
            Host.Log(LogLevel.Info, "[" + active.Pack.Info.Id + "] " + line);
            Host.Feed(line);
        }
    }
}
