using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    /// <summary>A host in memory: players, a fake clock's time, recorded banners, feed lines and log.</summary>
    internal sealed class TestHost : IHost
    {
        public Clock Clock;
        /// <summary>Moved by the harness with each frame, also under the real clock.</summary>
        public double Time;
        public double GameTime { get; set; }
        public bool IsAuthority { get; set; } = true;
        public SessionKind Session { get; set; } = SessionKind.Offline;
        public readonly List<PlayerInfo> PlayerList = new List<PlayerInfo>();
        public readonly List<string> Logs = new List<string>();
        public readonly List<(double At, uint? Target, string Text)> Banners = new List<(double, uint?, string)>();
        public readonly List<string> Feeds = new List<string>();
        public readonly List<string> ModeKeys = new List<string>();
        public readonly List<TestScope> Scopes = new List<TestScope>();

        public TestHost() => AddPlayer(1, "Alice", true, primary: true);

        public void AddPlayer(uint id, string name, bool local, bool primary = false) =>
            PlayerList.Add(new PlayerInfo { Id = id, Name = name, IsLocal = local, IsPrimary = primary, HasPosition = true, X = id, Y = 2, Z = 3 });

        public void RemovePlayer(uint id) => PlayerList.RemoveAll(p => p.Id == id);

        /// <summary>"id capability" of everyone who may.</summary>
        public readonly HashSet<string> Permissions = new HashSet<string>();
        public int PermissionCalls;
        public bool PermissionThrows;
        public bool HasPermission(uint id, string capability)
        {
            PermissionCalls++;
            if (PermissionThrows) throw new InvalidOperationException("no permissions here");
            return Permissions.Contains(id + " " + capability);
        }

        public void Log(LogLevel l, string msg) => Logs.Add(l + " " + msg);
        public double RealTime => Time;
        public IReadOnlyList<PlayerInfo> Players() => PlayerList.ToList();

        public PlayerInfo? PlayerById(uint id)
        {
            foreach (var p in PlayerList)
                if (p.Id == id) return p;
            return null;
        }

        public string Banner(uint? target, string text)
        {
            Banners.Add((Time, target, text));
            return "Queued";
        }

        public void Feed(string text) => Feeds.Add(text);
        public void ModeChanged(string key) => ModeKeys.Add(key);

        public IHostScope BeginScope(string name)
        {
            var s = new TestScope { Name = name };
            Scopes.Add(s);
            return s;
        }

        public bool Logged(string part) => Logs.Any(l => l.Contains(part));
        public int LogCount(string part) => Logs.Count(l => l.Contains(part));
    }

    internal sealed class TestScope : IHostScope
    {
        public string Name;
        public int EndCalls;
        private readonly List<Action> ends = new List<Action>();

        public void OnEnd(Action a) => ends.Add(a);

        public void End()
        {
            EndCalls++;
            for (int i = ends.Count - 1; i >= 0; i--) ends[i]();
            ends.Clear();
        }
    }

    /// <summary>Modules only the tests register.</summary>
    internal sealed class TestModules
    {
        /// <summary>The objects test.spawn made and hasn't removed.</summary>
        public readonly List<int> Spawned = new List<int>();
        private int next;

        public static TestModules Register(ModuleRegistry reg)
        {
            var t = new TestModules();
            var boom = Def("test.boom");
            boom.Functions["go"] = new ModuleFn(c => throw new InvalidOperationException("boom"));
            var cs = Def("test.cs");
            cs.Needs = SessionNeeds.CustomServers;
            cs.Functions["hello"] = new ModuleFn(c => MoonSharp.Interpreter.DynValue.Nil);
            var spawn = Def("test.spawn");
            spawn.Functions["spawn"] = new ModuleFn(c =>
            {
                int id = ++t.next;
                t.Spawned.Add(id);
                c.Scope.OnEnd(() => t.Spawned.Remove(id));
                return MoonSharp.Interpreter.DynValue.NewNumber(id);
            });
            var client = Def("test.client");
            client.Side = Side.Client;
            client.Functions["hello"] = new ModuleFn(c => MoonSharp.Interpreter.DynValue.Nil);
            // Calls a script function from C#, as a module with a callback does.
            var call = Def("test.call");
            call.Functions["go"] = new ModuleFn(c => c.Exec.Call(c.Args[0]));
            foreach (var d in new[] { boom, cs, spawn, client, call }) reg.Register(d);
            return t;
        }

        private static ModuleDef Def(string name) => new ModuleDef { Name = name, Major = 1, Owner = "wobblyscript-tests" };
    }
}
