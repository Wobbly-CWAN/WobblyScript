using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // D9 needs Steam's switch compiled in, so it isn't a GateCases*.cs file: the self-test takes those.
    internal static partial class GateCases
    {
        static partial void CollectorSwitching(List<GateCase> list)
        {
            // Steam's switch: the mode from before is back however a compile ends, and it was off meanwhile.
            Add(list, "D9", () =>
            {
                Script Fresh() => new Script(MoonSharpSetup.AllowedModules);
                var one = new[] { new PackFile { Path = "server/main.lua", Source = "return 1" } };
                GarbageCollector.Mode during = GarbageCollector.Mode.Enabled;
                var ways = new (string Name, string Error, Func<CompileResult> Run)[]
                {
                    ("success", null, () => Compiler.CompileAll(Fresh(), "p", one)),
                    ("compile error", "p/server/main.lua:1:", () => Compile("local = 2")),
                    ("time limit", "longer than", () => Compiler.CompileAll(Fresh(), "p", Largest(), timeoutMs: 1)),
                    ("stack error", "InsufficientExecutionStackException", () => Compiler.CompileAll(Fresh(), "p", new Failing(() =>
                    {
                        during = GarbageCollector.GCMode;
                        return new InsufficientExecutionStackException();
                    }))),
                    ("exception in the thread", "InvalidOperationException", () => Compiler.CompileAll(Fresh(), "p",
                        new Failing(() => new InvalidOperationException()))),
                    // Join refuses this limit and throws on the caller's thread.
                    ("exception to the caller", "thrown", () =>
                    {
                        try { Compiler.CompileAll(Fresh(), "p", one, timeoutMs: -2); }
                        catch (ArgumentOutOfRangeException) { return new CompileResult { Error = "thrown" }; }
                        return new CompileResult { Error = "nothing thrown" };
                    }),
                };
                var real = CompileHold.UsedBytes;
                CollectorSwitch.Init();
                try
                {
                    var set = CompileHold.Switch;
                    Check.That(set != null, "Init set no switch");
                    foreach (var mode in new[] { GarbageCollector.Mode.Enabled, GarbageCollector.Mode.Manual })
                        foreach (var way in ways)
                        {
                            GarbageCollector.GCMode = mode;
                            var r = way.Run();
                            Check.That(way.Error == null ? r.Error == null : r.Error != null && r.Error.Contains(way.Error),
                                way.Name + ": " + r.Error);
                            Check.Equal(mode, GarbageCollector.GCMode, way.Name + ": the mode after");
                        }
                    Check.Equal(GarbageCollector.Mode.Disabled, during, "the mode in the compile thread");

                    // A collection comes before the mode goes off: GC.Collect does nothing after.
                    int before = GC.CollectionCount(GC.MaxGeneration);
                    set(true);
                    Check.That(GarbageCollector.CollectionsAtSet > before, "no collection before the mode went off");
                    Check.Equal(GarbageCollector.Mode.Disabled, GarbageCollector.GCMode, "held");
                    set(false);

                    // A group with a second collection ends in the same mode too.
                    long used = 0;
                    CompileHold.UsedBytes = () => used += Limits.CompileRecollectBytes + 1;
                    GarbageCollector.GCMode = GarbageCollector.Mode.Manual;
                    Group(() => { Compile("return 1"); Compile("return 1"); });
                    Check.Equal(GarbageCollector.Mode.Manual, GarbageCollector.GCMode, "after a second collection");
                }
                finally
                {
                    CompileHold.Switch = null;
                    CompileHold.UsedBytes = real;
                    GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
                }
                return ways.Length + " ways";
            });
        }
    }
}
