using System;
using BepInEx;
using ModdingToolkit;

namespace WobblyScript
{
    /// <summary>How other mods hand their own objects to script packs.</summary>
    public static class ScriptHandles
    {
        /// <summary>
        /// A kind of object that scripts hold as an opaque handle: return one with
        /// <see cref="ScriptValue.Of{T}(ScriptHandleKind{T}, T)"/>, read it back with <see cref="ScriptArgs.Handle"/>. The same
        /// object (by its <c>Equals</c>) gives a pack the same handle. Never null, never throws: see
        /// <see cref="ScriptHandleKind{T}.Registered"/> and <see cref="ScriptHandleKind{T}.Problem"/>.
        /// </summary>
        /// <param name="mod">Your mod; problems are logged under its name.</param>
        /// <param name="name">What a script sees, as in "vehicle#12": lowercase letters, digits and underscores.</param>
        /// <param name="isValid">Whether the object is still there; a script can't give a gone one back.</param>
        public static ScriptHandleKind<T> Kind<T>(BaseUnityPlugin mod, string name, Func<T, bool> isValid) where T : class
        {
            if (mod == null) return ScriptHandleKind<T>.Refused(null, name, "no mod was given");
            Action<string, Exception> report = (what, e) => ModSafe.Report(mod, what, e);
            try
            {
                var scheduler = WobblyScriptPlugin.Instance?.Scheduler;
                if (scheduler == null)
                    return ScriptHandleKind<T>.Refused(report, name,
                        "WobblyScript isn't loaded yet: add [BepInDependency(\"cwan.wobblyscript\")] to your mod");
                return ScriptHandleKind<T>.Create(scheduler, report, name, isValid);
            }
            catch (Exception e)
            {
                return ScriptHandleKind<T>.Refused(report, name, "registering failed: " + e.GetType().Name + ": " + e.Message);
            }
        }
    }
}
