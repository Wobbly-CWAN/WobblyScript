using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Platforms;

namespace WobblyScript.Core
{
    /// <summary>MoonSharp's process-wide settings, set once, on the main thread, before any Script exists.</summary>
    internal static class MoonSharpSetup
    {
        private static bool done;

        public const CoreModules AllowedModules =
            CoreModules.GlobalConsts | CoreModules.TableIterators | CoreModules.Metatables | CoreModules.String |
            CoreModules.Table | CoreModules.Basic | CoreModules.Math | CoreModules.Bit32 | CoreModules.ErrorHandling |
            CoreModules.Coroutine;

        public const string ExpectedSnapshot =
            "platform=WsPlatform; loader=NoFileLoader; checkThread=True; rethrowNested=False; registration=DefaultRegistrationPolicy; " +
            // MoonSharp's own five (its math.random keeps its Random in one): we register none.
            "types=MoonSharp.Interpreter.Interop.AnonWrapper,MoonSharp.Interpreter.Interop.EnumerableWrapper," +
            "MoonSharp.Interpreter.Interop.StandardDescriptors.EventFacade,MoonSharp.Interpreter.Serialization.Json.JsonEmptyArray," +
            "MoonSharp.Interpreter.Serialization.Json.JsonNull";

        /// <returns>The time MoonSharp's static constructor took, in ms.</returns>
        public static double Init(Action<string> warn)
        {
            if (done) return 0;
            done = true;
            var watch = Stopwatch.StartNew();
            RuntimeHelpers.RunClassConstructor(typeof(Script).TypeHandle);
            double ms = watch.Elapsed.TotalMilliseconds;

            AllocMeter.Init();

            Script.GlobalOptions.Platform = new WsPlatform(warn);
            Script.DefaultOptions.ScriptLoader = new NoFileLoader();
            Script.DefaultOptions.DebugPrint = warn;
            Script.DefaultOptions.CheckThreadAccess = true;
            Script.GlobalOptions.RethrowExceptionNested = false;
            // The same object as the obsolete InteropRegistrationPolicy.Explicit: only registered types cross into Lua.
            UserData.RegistrationPolicy = InteropRegistrationPolicy.Default;
            return ms;
        }

        /// <summary>Every static we set, plus the registered types count, to catch another mod changing them.</summary>
        public static string Snapshot() =>
            "platform=" + Script.GlobalOptions.Platform?.GetType().Name +
            "; loader=" + Script.DefaultOptions.ScriptLoader?.GetType().Name +
            "; checkThread=" + Script.DefaultOptions.CheckThreadAccess +
            "; rethrowNested=" + Script.GlobalOptions.RethrowExceptionNested +
            "; registration=" + UserData.RegistrationPolicy?.GetType().Name +
            "; types=" + string.Join(",", UserData.GetRegisteredTypes().Select(t => t.FullName).OrderBy(n => n, StringComparer.Ordinal));
    }

    internal sealed class WsPlatform : LimitedPlatformAccessor
    {
        private readonly Action<string> warn;
        public WsPlatform(Action<string> warn) { this.warn = warn; }

        public override string GetPlatformNamePrefix() => "wobblyscript";
        public override void DefaultPrint(string content) => warn(content);
        public override string DefaultInput(string prompt) => null;
        public override CoreModules FilterSupportedCoreModules(CoreModules module) => module & MoonSharpSetup.AllowedModules;
        public override bool IsRunningOnAOT() => false;
    }

    internal sealed class NoFileLoader : IScriptLoader
    {
        public object LoadFile(string file, Table globalContext) => throw new ScriptRuntimeException("files can't be loaded");

#pragma warning disable 618
        public string ResolveFileName(string filename, Table globalContext) => null;
#pragma warning restore 618

        public string ResolveModuleName(string modname, Table globalContext) => throw new ScriptRuntimeException("files can't be loaded");
    }
}
