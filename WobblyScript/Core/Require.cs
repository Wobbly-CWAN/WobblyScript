using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    /// <summary>
    /// <c>require("shared/util")</c>: a file of the pack's own side or of shared/, out of what was compiled at load. The name is
    /// looked up exactly and no file is ever read, so no spelling reaches outside the pack.
    /// </summary>
    internal static class Require
    {
        public static DynValue Run(CallCtx c)
        {
            var pack = c.Pack;
            var name = c.ArgString(0);
            if (pack.Required.TryGetValue(name, out var cached)) return cached;
            var manifest = pack.Info.Manifest;
            var path = name + ".lua";
            if (path == (pack.Side == Side.Client ? PackManifest.EntryClient : PackManifest.EntryServer))
                throw new ScriptRuntimeException("the entry file can't be required");
            int at = pack.Requiring.IndexOf(name);
            if (at >= 0)
                throw new ScriptRuntimeException("require cycle: " + string.Join(" -> ", pack.Requiring.GetRange(at, pack.Requiring.Count - at)) + " -> " + name);
            if (!pack.Chunks.TryGetValue(path, out var chunk))
                throw new ScriptRuntimeException(c.Name + ": the pack has no file '" + Texts.Cut(name, Limits.TraceNameChars) + ".lua'");
            if (pack.Requiring.Count >= Limits.MaxRequireDepth)
                throw new ScriptRuntimeException(c.Name + ": nested more than " + Limits.MaxRequireDepth + " deep");

            pack.Requiring.Add(name);
            try
            {
                // Its own coroutine, never a nested Call: after one, MoonSharp lets the outer call yield, which ends in a raw
                // exception. The guard is already armed, so the file runs on the caller's time and budget.
                var co = Scheduler.Take(pack, chunk);
                co.Coroutine.AutoYieldCounter = 0;
                var result = co.Coroutine.Resume();
                if (co.Coroutine.State != CoroutineState.Dead) throw new ScriptRuntimeException("a required file can't yield");
                var value = result.ToScalar();
                value = value.IsNil() ? DynValue.True : value.AsReadOnly();
                if (pack.Script == null) return value;      // a module call in the file ended the world
                Scheduler.Return(pack, co);
                return pack.Required[name] = value;
            }
            finally { pack.Requiring.RemoveAt(pack.Requiring.Count - 1); }
        }
    }
}
