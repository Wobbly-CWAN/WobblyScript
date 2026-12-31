using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using MoonSharp.Interpreter;

namespace WobblyScript.Core
{
    internal sealed class CompileResult
    {
        /// <summary>Compiled chunks by pack-relative path. Null on error.</summary>
        public Dictionary<string, DynValue> Chunks;
        public string Error;
        public long Ms;
    }

    /// <summary>Compiles a pack's files on a thread with a large stack, after the nesting pre-scan.</summary>
    internal static class Compiler
    {
        /// <param name="prefix">What the files' paths stand under in errors: the pack's id, or a module's name.</param>
        /// <param name="globals">The files' globals; the pack's when null.</param>
        public static CompileResult CompileAll(Script s, string prefix, IReadOnlyList<PackFile> files,
            int timeoutMs = Limits.CompileTimeoutMs, Table globals = null)
        {
            var watch = Stopwatch.StartNew();
            foreach (var f in files)
            {
                var refused = PreScan.Check(f.Source, prefix + "/" + f.Path);
                if (refused != null) return new CompileResult { Error = refused };
            }

            var chunks = new Dictionary<string, DynValue>(StringComparer.Ordinal);
            string error = null;
            var worker = new Thread(() =>
            {
                try
                {
                    foreach (var f in files)
                        chunks[f.Path] = s.LoadString(LocalNil.Apply(f.Source), globals, prefix + "/" + f.Path);
                }
                catch (SyntaxErrorException e) { error = Location(e.DecoratedMessage ?? e.Message); }
                catch (Exception e) { error = "compile failed: " + e.GetType().Name + ": " + e.Message; }
            }, Limits.CompileStackBytes) { IsBackground = true, Name = "WobblyScript compile" };
            CompileHold.Enter();
            try
            {
                worker.Start();
                if (!worker.Join(timeoutMs))
                    return new CompileResult { Error = "compile took longer than " + timeoutMs / 1000 + " s" };
            }
            finally { CompileHold.Leave(); }

            return error != null
                ? new CompileResult { Error = error, Ms = watch.ElapsedMilliseconds }
                : new CompileResult { Chunks = chunks, Ms = watch.ElapsedMilliseconds };
        }

        // MoonSharp writes "file:(line,col-col): ..."; keep "file:line: ...".
        private static string Location(string message) => Regex.Replace(message, @":\((\d+),[^)]*\)", ":$1");
    }
}
