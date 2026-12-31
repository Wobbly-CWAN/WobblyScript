using System;
using System.Collections.Generic;
using System.Globalization;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// One write of a property, given to its setter. The readers check the value and write the error the script gets
    /// themselves. It is over when the setter returns.
    /// </summary>
    public sealed class ScriptSet
    {
        private readonly ScriptModule module;
        private readonly PackRuntime pack;
        private readonly string name;       // "part.member"
        private readonly ScriptValue value;
        private readonly uint? actor;
        internal string Problem;
        internal bool Ended;
        private readonly bool putBack;
        private List<string> warnings;

        // actor: the player the script acts for; null also when core puts a value back.
        internal ScriptSet(ScriptModule module, PackRuntime pack, string name, ScriptValue value, uint? actor, bool putBack = false)
        {
            this.putBack = putBack;
            this.module = module;
            this.pack = pack;
            this.name = name;
            this.value = value;
            this.actor = actor;
            Script = pack.ContextFor(module.Def);
        }

        /// <summary>As on <see cref="ScriptCall"/>.</summary>
        public ScriptContext Script { get; }
        public bool ForPlayer => actor.HasValue;

        /// <summary>
        /// Core shows an earlier value again because a newer one ended; no script is setting anything now. Take the value even
        /// where you would refuse a script: a refusal leaves the ended one in place.
        /// </summary>
        public bool PuttingBack => putBack;

        /// <summary>As on <see cref="ScriptCall"/>.</summary>
        public bool Require(string capability)
        {
            if (!module.OnMainThread()) return false;
            bool allowed = !actor.HasValue || pack.Host.PlayerById(actor.Value).HasValue && pack.Host.HasPermission(actor.Value, capability);
            if (!allowed && !Ended) Fail(name + ": not allowed");
            return allowed;
        }

        /// <summary>As on <see cref="ScriptCall"/>; when core puts a value back there is no line.</summary>
        public void Warn(string text)
        {
            if (!Usable()) return;
            if (text == null) module.Complain(name + " Warn", "no text was given");
            else if (putBack) pack.Warn(null, name + " put back: " + text);
            else (warnings ?? (warnings = new List<string>())).Add(text);
        }

        // MoonSharp gives a property write no line: the guard learns it from the next instruction, or from the error.
        internal void TellWarnings()
        {
            if (warnings == null) return;
            var from = pack;
            foreach (var text in warnings)
            {
                // No guard: the setter ended the world, and the pack with it.
                if (from.Guard == null) from.Warn(null, text);
                else from.Guard.AtLine(from.Script, line => from.Warn(line, text));
            }
        }

        /// <summary>The value as it is; never nil when a script sets it.</summary>
        public ScriptValue Value => Usable() ? value : ScriptValue.Nil;

        public bool Color(out ScriptColor c)
        {
            c = default;
            if (!Usable()) return false;
            if (value.AsColor.HasValue)
            {
                c = value.AsColor.Value;
                return true;
            }
            Fail(name + ": a color like color.red, not " + ScriptArgs.A(value));
            return false;
        }

        public bool Number(double min, double max, out double n)
        {
            n = 0;
            if (!Usable()) return false;
            bool number = value.Type == ScriptValueType.Number;
            if (number && value.AsNumber >= min && value.AsNumber <= max)      // never true for NaN
            {
                n = value.AsNumber;
                return true;
            }
            Fail(name + ": " + Invariant(min) + " to " + Invariant(max) + ", got " + (number ? Invariant(value.AsNumber) : ScriptArgs.A(value)));
            return false;
        }

        public bool Flag(out bool on)
        {
            on = false;
            if (!Usable()) return false;
            if (value.Type == ScriptValueType.Boolean)
            {
                on = value.AsBool;
                return true;
            }
            Fail(name + ": true or false, got " + ScriptArgs.A(value));
            return false;
        }

        public bool Text(int max, out string text)
        {
            text = null;
            if (!Usable()) return false;
            if (value.Type != ScriptValueType.Text) Fail(name + ": a string, got " + ScriptArgs.A(value));
            else if (value.AsText.Length > max) Fail(name + ": at most " + max.ToString(CultureInfo.InvariantCulture) + " characters");
            else
            {
                text = value.AsText;
                return true;
            }
            return false;
        }

        public bool OneOf(out string text, params string[] words)
        {
            text = null;
            if (!Usable()) return false;
            if (value.Type == ScriptValueType.Text && Array.IndexOf(words, value.AsText) >= 0)
            {
                text = value.AsText;
                return true;
            }
            Fail(name + ": one of " + string.Join(", ", words));
            return false;
        }

        /// <summary>The script gets this error once the setter returns. The first one wins.</summary>
        public void Error(string text)
        {
            if (Usable()) Fail(text ?? name + " failed");
        }

        private static string Invariant(double n) => n.ToString(CultureInfo.InvariantCulture);

        // The first problem wins.
        private void Fail(string text)
        {
            if (Problem == null) Problem = Texts.Cut(text, Limits.ReasonChars);
        }

        private bool Usable()
        {
            if (!module.OnMainThread()) return false;
            if (!Ended) return true;
            module.Complain(name + " used after it returned", "keep the values, not the set");
            return false;
        }
    }
}
