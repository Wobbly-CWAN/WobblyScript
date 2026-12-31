using System;
using System.Collections.Generic;
using System.Globalization;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>One call of a module function. It is over when the function returns.</summary>
    public sealed partial class ScriptCall
    {
        private readonly ScriptModule module;
        private readonly string name;       // "module.fn"
        private readonly ScriptArgs args;
        private readonly PackRuntime pack;
        private readonly Scope scope;       // the calling add-on's or mode's
        private readonly HandleValue thing; // the thing and the part whose method this is; null for a module's function
        private readonly PartDef part;
        private readonly ScriptExecutionContext exec;   // for the script's line
        internal readonly uint? ActorId;    // the player the script is acting for, or null; 0 is a player
        internal readonly string Function;
        internal ScriptValue[] Returns;
        internal string Problem;
        /// <summary>Why the script gets <c>nil, why</c> and not what the function returned; the first one wins.</summary>
        internal string Refusal;
        internal bool Ended;
        /// <summary>Its thing was gone while it ran: an undo by key would be for nothing.</summary>
        internal bool ThingGone;
        internal HandleValue Thing => thing;

        // shown: what errors call it; "module.fn" when null.
        internal ScriptCall(ScriptModule module, CallCtx c, string function, ScriptValue[] values, string shown = null,
            HandleValue thing = null, PartDef part = null)
        {
            this.module = module;
            this.thing = thing;
            this.part = part;
            pack = c.Pack;
            exec = c.Exec;
            scope = c.Scope;
            ActorId = pack.CurrentActor;
            Script = pack.ContextFor(c.Def);
            Function = function;
            name = shown ?? module.Name + "." + function;
            args = new ScriptArgs(this, values);
        }

        public ScriptContext Script { get; }
        public ScriptArgs Args => args;

        /// <summary>
        /// What the script gets back; the last call wins. To refuse, give nil or false and the reason as text: with dev mode
        /// on, the log then has it with the script's line.
        /// </summary>
        public void Return(params ScriptValue[] v)
        {
            if (Usable()) Returns = v ?? new ScriptValue[0];
        }

        /// <summary>The script gets this error once the function returns. The first one wins.</summary>
        public void Error(string text)
        {
            if (Usable()) Fail(text ?? name + " failed");
        }

        /// <summary>
        /// Writes <c>main.lua:12: text</c>, with the script's line, to the log and the host's feed, once per pack, line and text.
        /// At most 5 at once and then one every 10 seconds; the others are dropped.
        /// </summary>
        public void Warn(string text)
        {
            if (!Usable()) return;
            if (text == null) module.Complain(name + " Warn", "no text was given");
            else pack.Warn(exec?.CallingLocation?.FormatLocation(exec.GetScript(), true), text);
        }

        /// <summary>Whether the script acts for a player, one who has left included. False: it acts for itself.</summary>
        public bool ForPlayer => ActorId.HasValue;

        internal ObjectRef Spawned(long key) => pack.Scheduler.Objects.ByKey(key);

        internal Core.NoPosition Refuse(string reason)
        {
            if (Refusal == null) Refusal = reason;
            return new Core.NoPosition(call: name, reason: reason);
        }

        // The first problem wins.
        internal void Fail(string text)
        {
            if (Problem == null) Problem = Texts.Cut(text, Limits.ReasonChars);
        }

        /// <summary>
        /// False, and the script gets "not allowed", when the script acts for a player who doesn't have the capability or
        /// has left. True when it acts for no player.
        /// <para>This stops honest packs from lending their rights by accident. It is no boundary against the pack: a command
        /// handler can leave a value for an existing timer to act on. Grants decide what a pack may do.</para>
        /// </summary>
        public bool Require(string capability)
        {
            if (!module.OnMainThread()) return false;
            bool allowed = !ActorId.HasValue || pack.Host.PlayerById(ActorId.Value).HasValue && pack.Host.HasPermission(ActorId.Value, capability);
            if (!allowed && !Ended) Error(name + ": not allowed");
            return allowed;
        }

        /// <summary>
        /// Runs <paramref name="undo"/> when the calling add-on or game mode ends, newest first; at once when it has ended.
        /// An add-on can run for hours and may hold 1,024 of these.
        /// When the thing is gone before that, <see cref="ScriptUndo.Cancel"/> or <see cref="ScriptUndo.Run"/> what this returned.
        /// Undos with a key are dropped by <c>ScriptThing.Gone</c>. Never null.
        /// </summary>
        public ScriptUndo OnEnd(Action undo)
        {
            if (!module.OnMainThread()) return ScriptUndo.Nothing;
            if (undo != null) return Undo(undo) ?? ScriptUndo.Nothing;
            module.Complain(name + " OnEnd", "no undo was given");
            return ScriptUndo.Nothing;
        }

        /// <summary>
        /// Like <see cref="OnEnd(Action)"/>, once per mode or pack, thing, part and <paramref name="key"/>; the first one
        /// counts. Never null.
        /// <para>For what this method made or switched on. When two packs or modes can want the same state (a door that is open,
        /// a lamp that is on), declare a settable property instead: it keeps one value for each and shows the newest.</para>
        /// <para>When the thing is gone before that, <see cref="ScriptUndo.Cancel"/> or <see cref="ScriptUndo.Run"/> what this
        /// returned. Undos with a key are dropped by <c>ScriptThing.Gone</c>.</para>
        /// </summary>
        public ScriptUndo OnEnd(string key, Action undo)
        {
            if (!module.OnMainThread()) return ScriptUndo.Nothing;
            if (string.IsNullOrEmpty(key) || undo == null)
            {
                module.Complain(name + " OnEnd", undo == null ? "no undo was given" : "no key was given");
                return ScriptUndo.Nothing;
            }
            if (ThingGone) return ScriptUndo.Nothing;
            var id = (module.Name, module.Def.Major, thing, part, key);
            // On an ended scope each one runs at once and none is kept.
            if (!scope.Ended && scope.Keyed.TryGetValue(id, out var known)) return known;
            var made = Undo(undo);
            if (made == null) return ScriptUndo.Nothing;
            if (scope.Ended) return made;
            scope.Keyed.Add(id, made);
            var item = thing;
            var into = scope;
            List<ScriptUndo> ofItem = null;
            if (item != null)
            {
                if (!into.KeyedThings.TryGetValue(item, out ofItem)) into.KeyedThings.Add(item, ofItem = new List<ScriptUndo>());
                ofItem.Add(made);
            }
            made.Forget = () =>
            {
                into.Keyed.Remove(id);
                if (ofItem == null) return;
                ofItem.Remove(made);
                if (ofItem.Count == 0) into.KeyedThings.Remove(item);
            };
            return made;
        }

        /// <summary>
        /// Counts one of <paramref name="name"/> for this pack, unless it already has <paramref name="max"/>. It is given back
        /// when the calling add-on or game mode ends. False once that has ended. Undos with a key are dropped by
        /// <c>ScriptThing.Gone</c>.
        /// </summary>
        public bool Quota(string name, int max) => Quota(name, max, out _);

        /// <summary>
        /// The same. When the thing it counts is gone before the add-on or mode ends, <c>slot.Run()</c> gives it back at once.
        /// (<c>slot.Cancel()</c> would forget the give-back, and it stays counted.) Never null.
        /// </summary>
        public bool Quota(string name, int max, out ScriptUndo slot)
        {
            slot = ScriptUndo.Nothing;
            if (!module.OnMainThread() || scope.Ended) return false;
            var key = module.Name + " " + module.Def.Major.ToString(CultureInfo.InvariantCulture) + " " + name;
            pack.Quotas.TryGetValue(key, out int used);
            if (used >= max) return false;
            pack.Quotas[key] = used + 1;
            var held = Undo(() => pack.Quotas[key]--);
            if (held == null) return false;
            slot = held;
            return true;
        }

        // null when the scope holds too many: the undo ran at once.
        private ScriptUndo Undo(Action undo)
        {
            Action safe = () =>
            {
                try { undo(); }
                catch (Exception e) { module.Report(name + " undo", e); }
            };
            if (!scope.Ended && scope.ModuleUndos >= Limits.MaxScopeUndos)
            {
                safe();
                var why = "too many things to undo (max " + Limits.MaxScopeUndos + ")";
                if (Ended) module.Complain(name, why);
                else Error(name + ": " + why);
                return null;
            }
            return new ScriptUndo(module, scope, safe);
        }

        internal bool Usable()
        {
            if (!module.OnMainThread()) return false;
            if (!Ended) return true;
            module.Complain(name + " used after it returned", "keep the values, not the call");
            return false;
        }
    }
}
