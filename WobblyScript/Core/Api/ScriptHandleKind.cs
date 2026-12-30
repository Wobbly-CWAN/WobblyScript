using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using WobblyScript.Core;

namespace WobblyScript
{
    /// <summary>
    /// One kind of a mod's objects that scripts hold as opaque handles. A script can only keep one, compare it and give it
    /// back to a function that asks for this kind. A kind that didn't register (<see cref="Registered"/>) makes only nil.
    /// </summary>
    public class ScriptHandleKind<T> : IHandleKind where T : class
    {
        private static readonly Regex KindName = new Regex("^[a-z][a-z0-9_]{0,31}\\z");

        private readonly Action<string, Exception> report;
        private readonly Func<T, bool> isValid;
        private readonly string name;

        internal ScriptHandleKind(Action<string, Exception> report, string name, Func<T, bool> isValid, string problem)
        {
            this.report = report;
            this.name = name;
            this.isValid = isValid;
            Problem = problem;
        }

        public bool Registered => Problem == null;
        /// <summary>Why it didn't register, or null.</summary>
        public string Problem { get; }

        internal static ScriptHandleKind<T> Refused(Action<string, Exception> report, string name, string problem)
        {
            report?.Invoke("handle kind " + name, new InvalidOperationException(problem));
            return new ScriptHandleKind<T>(report, name, null, problem);
        }

        internal static ScriptHandleKind<T> Create(Scheduler scheduler, Action<string, Exception> report, string name, Func<T, bool> isValid)
        {
            if (!scheduler.OnMainThread) return Refused(report, name, "not registered on the main thread");
            if (name == null || !KindName.IsMatch(name)) return Refused(report, name, "the name must match [a-z][a-z0-9_]{0,31}");
            if (isValid == null) return Refused(report, name, "no isValid function was given");
            return new ScriptHandleKind<T>(report, name, isValid, null);
        }

        string IHandleKind.Name => name;

        bool IHandleKind.IsValid(object item)
        {
            try { return isValid((T)item); }
            catch (Exception e)
            {
                report?.Invoke("isValid of " + name, e);
                return false;
            }
        }

        bool IHandleKind.Same(object a, object b) => EqualityComparer<T>.Default.Equals((T)a, (T)b);

        int IHandleKind.Hash(object item) => EqualityComparer<T>.Default.GetHashCode((T)item);

        bool IHandleKind.HasPosition => false;

        ScriptPosition? IHandleKind.Where(object item) => null;
    }
}
