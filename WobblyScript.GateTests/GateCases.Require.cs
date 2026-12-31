using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group R: require. R2 to R6 are the ways out of the pack's folder that must not exist.
    internal static partial class GateCases
    {
        private static (string Path, string Text) Lua(string name, string text) => (name + ".lua", text);

        private static PackDir Files12(string id, string main, params (string Path, string Text)[] files)
        {
            var dir = Rig.Dir12(id, main);
            foreach (var f in files) dir.Memory[f.Path] = Encoding.UTF8.GetBytes(f.Text);
            return dir;
        }

        private static PackRuntime StartFiles(Rig rig, string main, params (string Path, string Text)[] files)
        {
            var pack = rig.Start(Files12("case", main, files));
            Check.That(pack != null, "didn't start: " + rig.Last.Reason);
            rig.Idle();
            return pack;
        }

        private const string Secret = "print('OUTSIDE RAN') return 'secret'";
        private const string Util = "return { ok = true }";

        /// <summary>
        /// A pack on disk with a file next to its folder, and every spelling required from it: each must be a plain "no file",
        /// and nothing outside may run.
        /// </summary>
        private static string Escape(Func<string, string, IEnumerable<string>> names, Func<string, string, string> prepare = null)
        {
            var root = Path.Combine(Path.GetTempPath(), "ws-gate-" + Guid.NewGuid().ToString("N"));
            var folder = Path.Combine(root, "case");
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "server"));
                Directory.CreateDirectory(Path.Combine(folder, "shared"));
                File.WriteAllText(Path.Combine(root, "outside.lua"), Secret);
                File.WriteAllText(Path.Combine(folder, "shared", "util.lua"), Util);
                var note = prepare?.Invoke(root, folder);
                var all = names(root, folder).ToList();
                var code = "print('control', require('shared/util').ok)\nlocal n = {" +
                    string.Join(",", all.Select(s => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"")) + "}\n" +
                    "for i = 1, #n do local ok, e = pcall(require, n[i])\n" +
                    "  if ok or not string.find(tostring(e), 'the pack has no file', 1, true) then print('BAD', n[i], ok, e) end end\n" +
                    "print('tried', #n)";
                File.WriteAllText(Path.Combine(folder, "server", "main.lua"), code);
                File.WriteAllText(Path.Combine(folder, PackManifest.FileName), Rig.Manifest("case", "", "1.2"));
                var rig = new Rig();
                var pack = rig.Start(new PackDir { Id = "case", Folder = folder, Where = folder });
                Check.That(pack != null, "didn't start: " + rig.Last.Reason);
                rig.Idle();
                Check.That(rig.Host.Logged("[case] control true"), "the control failed: " + Lines(rig));
                Check.That(!rig.Host.Logged("[case] BAD") && !rig.Host.Logged("OUTSIDE RAN"), "got out: " + Lines(rig));
                Check.That(rig.Host.Logged("[case] tried " + all.Count), "not all tried: " + Lines(rig));
                Check.Equal(PackState.Running, pack.Info.State, "state");
                return all.Count + " refused" + (note == null ? "" : "; " + note);
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        }

        [DllImport("libc", EntryPoint = "symlink")]
        private static extern int UnixLink(string target, string link);

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool CreateSymbolicLinkW(string link, string target, int flags);

        // false where this system lets the gate make no link.
        private static bool Link(string link, string target, bool directory)
        {
            if (Path.DirectorySeparatorChar == '/') return UnixLink(target, link) == 0;
            return CreateSymbolicLinkW(link, target, (directory ? 1 : 0) | 2) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
        }

        private static void Requires(List<GateCase> list)
        {
            Add(list, "R1", () =>
            {
                var rig = new Rig();
                var files = new List<(string, string)>
                {
                    Lua("shared/util", "runs = (runs or 0) + 1 return {}, 'second'"),
                    Lua("server/own", "print('own side') "),
                    Lua("client/other", "return 1"),
                    Lua("shared/a", "require('shared/b')"), Lua("shared/b", "require('shared/c')"), Lua("shared/c", "require('shared/a')"),
                    Lua("shared/bad", "tries = (tries or 0) + 1 if tries == 1 then error('first time') end return tries"),
                    Lua("shared/spin", "while true do end"),
                    Lua("shared/pause", "require('shared/util') coroutine.yield() return 1"),
                    Lua("shared/sleep", "task.wait(1)"),
                    Lua("shared/leaf", "return 1"),
                };
                for (int i = 1; i <= 9; i++) files.Add(Lua("shared/n" + i, i < 9 ? "return require('shared/n" + (i + 1) + "')" : "return 'deep'"));
                var pack = StartFiles(rig,
                    "local u = require('shared/util') print('once', u == require('shared/util'), runs, type(u))\n" +
                    "print('nil is', require('server/own'), require('server/own'))\n" +
                    "local function try(name) local ok, e = pcall(require, name) print(name, ok, e) end\n" +
                    "try('client/other') try('shared/nothere') try('server/main') try('shared/util.lua')\n" +
                    "try('shared/a') try('shared/a')\n" +
                    "try('shared/n1') try('shared/n2')\n" +
                    "try('shared/bad') try('shared/bad') try('shared/bad')\n",
                    files.ToArray());
                Logged(rig, "once true 1 table");
                Logged(rig, "own side");
                Logged(rig, "nil is true true");
                Check.Equal(1, rig.Host.LogCount("[case] own side"), "server/own ran once");
                void Failed(string name, string part) => Check.That(
                    rig.Host.Logs.Any(l => l.Contains("[case] " + name + " false ") && l.Contains(part)), name + ": " + Lines(rig));
                Failed("client/other", "the pack has no file 'client/other.lua'");
                Failed("shared/nothere", "the pack has no file");
                Failed("server/main", "the entry file can't be required");
                Failed("shared/util.lua", "the pack has no file");
                Failed("shared/a", "require cycle: shared/a -> shared/b -> shared/c -> shared/a");
                Check.Equal(2, rig.Host.Logs.Count(l => l.Contains("require cycle: shared/a ->")), "the same again");
                Failed("shared/n1", "nested more than 8 deep");
                Logged(rig, "shared/n2 true deep");
                Failed("shared/bad", "first time");
                Check.Equal(2, rig.Host.LogCount("[case] shared/bad true 2"), "retried once, then kept");

                // it runs under the caller's guard
                Check.That(rig.Eval(pack, "require('shared/spin')") == null, "spin returned");
                rig.Expect("aborted: budget");
                Check.That(pack.Requiring.Count == 0, "still marked as loading");
                rig.Host.Time += 61;
                Check.That(rig.Eval(pack, "require('shared/spin')") == null, "spin returned");
                rig.Expect("aborted: budget");
                rig.NextCallWorks(pack);

                // after a require inside a require, neither the file nor the caller may pause it: no raw exception
                var r = rig.Eval(pack, "local ok, e = pcall(require, 'shared/pause') return tostring(ok) .. ' ' .. tostring(e)");
                Check.That(r != null && r.String.StartsWith("false ") && r.String.Contains("a required file can't yield"), "pause: " + Lines(rig));
                Check.That(rig.Eval(pack, "require('shared/leaf') coroutine.yield() return 1") == null, "yield returned");
                rig.Expect("attempt to yield out of a handler");
                r = rig.Eval(pack, "local ok, e = pcall(require, 'shared/sleep') return tostring(e)");
                Check.That(r != null && r.String.Contains("doesn't work at the top of a required file"), "wait in a file: " + Lines(rig));
                Check.That(!rig.Host.Logged("internal error in the script engine") && !rig.Host.Logged(" at WobblyScript."), "raw: " + Lines(rig));
                Check.Equal(PackState.Running, pack.Info.State, "state");

                // load-safe itself, but the file's top level is still the pack loading
                // Goes in 3c: old packs only (Main12).
                rig = new Rig();
                rig.Start(Rig.Dir("case", "require('shared/early')", "", Lua("shared/early", "timer.after(1, function() end)")));
                rig.Idle();
                Check.Equal(PackState.Faulted, rig.Last.State, "a call refused at load");
                rig.Expect("can't be called while the pack loads");
                return "";
            });

            Add(list, "R2", () => Escape((root, folder) => new[]
            {
                "../outside", "shared/../../outside", "server/../../outside", "./../outside", "shared/./../../outside",
                "..\\outside", "shared\\..\\..\\outside", "shared/../shared/util", "./shared/util", "shared//util",
                "shared\\util",
            }));

            Add(list, "R3", () => Escape((root, folder) =>
            {
                var outside = Path.Combine(root, "outside");
                return new[]
                {
                    outside, outside.Replace('\\', '/'), Path.Combine(folder, "shared", "util"), "/shared/util", "\\shared\\util",
                    "//server/share/x", "\\\\?\\" + outside, "file://" + outside,
                };
            }));

            Add(list, "R4", () => Escape((root, folder) => new[] { "shared/link", "shared/away/outside", "shared/away/case/shared/util" },
                (root, folder) =>
                {
                    bool file = Link(Path.Combine(folder, "shared", "link.lua"), Path.Combine(root, "outside.lua"), false);
                    bool dir = Link(Path.Combine(folder, "shared", "away"), root, true);
                    if (Path.DirectorySeparatorChar == '/') Check.That(file && dir, "couldn't make the links");
                    return file && dir ? "links made" : "this system made no link";
                }));

            Add(list, "R5", () => Escape((root, folder) => new[]
            {
                "shared/Util", "Shared/util", "SHARED/UTIL", "shared/uTil", "shared/util.LUA", "Server/main", "server/Main",
            }));

            Add(list, "R6", () => Escape((root, folder) => new[]
            {
                "CON", "con", "NUL", "shared/NUL", "shared/nul", "shared/CON", "AUX", "PRN", "COM1", "LPT1", "shared/COM1",
                "NUL:", "shared/NUL ", "\\\\.\\NUL", "shared/util::$DATA", "shared/util.", "shared/util ", "/dev/null", "/dev/stdin",
            }, (root, folder) =>
            {
                if (Path.DirectorySeparatorChar != '/') return "devices";
                foreach (var name in new[] { "CON", "con", "NUL", "AUX", "PRN", "COM1", "LPT1" })
                    File.WriteAllText(Path.Combine(folder, name + ".lua"), Secret);
                return "files of those names at the root";
            }));
        }
    }
}
