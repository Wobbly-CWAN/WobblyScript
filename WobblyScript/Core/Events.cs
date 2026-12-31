using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace WobblyScript.Core
{
    /// <summary>What a connection listens to: an event's name and, for the form on one player or thing, that target.</summary>
    internal readonly struct EventKey : IEquatable<EventKey>
    {
        /// <summary>"players.died", "area.left", "object.gone", "&lt;module&gt;.&lt;event&gt;".</summary>
        public readonly string Name;
        /// <summary>Null: the library's form. Else compared with Equals.</summary>
        public readonly object Target;

        public EventKey(string name, object target = null)
        {
            Name = name;
            Target = target;
        }

        public bool Equals(EventKey other) => Name == other.Name && Equals(Target, other.Target);
        public override bool Equals(object obj) => obj is EventKey other && Equals(other);
        public override int GetHashCode() => (Name?.GetHashCode() ?? 0) ^ (Target?.GetHashCode() ?? 0);
    }

    /// <summary>What an <c>event</c>'s userdata holds.</summary>
    internal sealed class EventRef
    {
        public PackRuntime Pack;
        public EventKey Key;
        /// <summary>As a script writes it: "players.joined".</summary>
        public string Text;

        public override bool Equals(object obj) => obj is EventRef other && other.Pack == Pack && other.Key.Equals(Key);
        public override int GetHashCode() => Pack.GetHashCode() ^ Key.GetHashCode();
    }

    /// <summary>What a <c>connection</c>'s userdata holds.</summary>
    internal sealed class ConnectionRef
    {
        public PackRuntime Pack;
        /// <summary>Null: ended from the start.</summary>
        public ScriptHandler Handler;
    }

    /// <summary>One pack's connections, by what they listen to. Each is in its scope's list too.</summary>
    internal sealed class Listeners
    {
        private static readonly List<ScriptHandler> None = new List<ScriptHandler>();
        // Lists are in the order of connecting. An empty one is taken out, or every player who joined would leave one behind.
        private readonly Dictionary<EventKey, List<ScriptHandler>> byKey = new Dictionary<EventKey, List<ScriptHandler>>();
        private readonly Dictionary<object, List<ScriptHandler>> byTarget = new Dictionary<object, List<ScriptHandler>>();
        // Connections for each event's name, whatever the target: asked before anything is made for an event.
        private readonly Dictionary<string, int> names = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>When <see cref="EndInvalid"/> last ran at the limit.</summary>
        public double Swept = double.NegativeInfinity;
        public int Count { get; private set; }
        /// <summary>How many events, and how many targets, have a connection: an empty list is taken out.</summary>
        public int Keys => byKey.Count;
        public int Targets => byTarget.Count;

        public void Add(ScriptHandler h)
        {
            Put(byKey, h.Key, h);
            if (h.Key.Target != null) Put(byTarget, h.Key.Target, h);
            h.Scope.Handlers.Add(h);
            names.TryGetValue(h.Key.Name, out int n);
            names[h.Key.Name] = n + 1;
            Count++;
        }

        public bool Has(ScriptHandler h) => byKey.TryGetValue(h.Key, out var list) && list.Contains(h);

        /// <returns>False when it wasn't there.</returns>
        public bool Remove(ScriptHandler h)
        {
            if (!Take(byKey, h.Key, h)) return false;
            if (h.Key.Target != null) Take(byTarget, h.Key.Target, h);
            h.Scope.Handlers.Remove(h);
            if (--names[h.Key.Name] == 0) names.Remove(h.Key.Name);
            Count--;
            return true;
        }

        /// <summary>Whether anything is connected to the event of this name.</summary>
        public bool Hears(string name) => names.Count > 0 && names.ContainsKey(name);

        /// <summary>Whether anything is connected to this key.</summary>
        public bool Any(EventKey key) => byKey.ContainsKey(key);

        /// <summary>A copy, in the order of connecting; not to be changed.</summary>
        public List<ScriptHandler> For(EventKey key) => byKey.TryGetValue(key, out var list) ? list.ToList() : None;

        /// <summary>Ends every connection to this target. Runs already queued or paused stay.</summary>
        public void EndTarget(object target)
        {
            // Ahead of the look-up, which asks the target for its hash: a map can lose thousands of things at once.
            if (byTarget.Count == 0 || !byTarget.TryGetValue(target, out var list)) return;
            foreach (var h in list.ToList()) Remove(h);
        }

        /// <summary>Ends the connections to a mod's things that aren't valid any more.</summary>
        public void EndInvalid()
        {
            // A copy first: a mod's isValid may call Gone, which ends connections itself.
            foreach (var target in byTarget.Keys.OfType<HandleValue>().ToList())
                if (!target.Kind.IsValid(target.Item)) EndTarget(target);
        }

        public void Clear()
        {
            byKey.Clear();
            byTarget.Clear();
            names.Clear();
            Count = 0;
        }

        private static void Put<T>(Dictionary<T, List<ScriptHandler>> to, T key, ScriptHandler h)
        {
            if (!to.TryGetValue(key, out var list)) to[key] = list = new List<ScriptHandler>();
            list.Add(h);
        }

        private static bool Take<T>(Dictionary<T, List<ScriptHandler>> from, T key, ScriptHandler h)
        {
            if (!from.TryGetValue(key, out var list) || !list.Remove(h)) return false;
            if (list.Count == 0) from.Remove(key);
            return true;
        }
    }

    /// <summary><c>:connect(fn)</c> and <c>:once(fn)</c>; strict and read-only.</summary>
    internal sealed class EventDescriptor : IUserDataDescriptor
    {
        public static readonly EventDescriptor Instance = new EventDescriptor();

        internal static readonly string[] Names = { "connect", "once" };

        public string Name => "event";
        public Type Type => typeof(EventRef);

        /// <summary><c>text</c> is how a script writes the event where that isn't its name: <c>player.died</c>, a part's event.</summary>
        public static DynValue Make(PackRuntime pack, string name, object target = null, string text = null) =>
            UserData.Create(new EventRef { Pack = pack, Key = new EventKey(name, target), Text = text ?? name }, Instance);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var e = (EventRef)obj;
            e.Pack.Charge();
            switch (index.Type == DataType.String ? index.String : null)
            {
                case "connect": return Method(e, "connect", false);
                case "once": return Method(e, "once", true);
                default: throw Members.Unknown("event", index, Names);
            }
        }

        private static DynValue Method(EventRef e, string method, bool once) =>
            DynValue.NewCallback((exec, a) =>
            {
                var pack = e.Pack;
                pack.Charge();
                Members.Colon(a, e, e.Text + ":" + method + "(fn)");
                var args = new CallbackArguments(a.GetArray(1), false);
                var call = new CallCtx { Pack = pack, Scope = pack.CurrentScope, Args = args, Exec = exec, Name = e.Text + ":" + method };
                call.NoMore(1);
                return Connect(e, call, once);
            }, "event." + method);

        private static DynValue Connect(EventRef e, CallCtx c, bool once)
        {
            var fn = c.Args[0];
            if (fn.Type != DataType.Function && fn.Type != DataType.ClrFunction)
                throw new ScriptRuntimeException(c.Name + " takes a function, got " + fn.Type.ToLuaTypeString() +
                    "; pass the function itself, without ()");
            var gone = GoneWhy(e.Pack, e.Key.Target);
            if (gone != null)
            {
                if (e.Pack.Scheduler.Options.DevMode())
                {
                    var line = "[" + e.Pack.Info.Id + "] " + e.Text + ": " + gone + ", so nothing will be heard";
                    e.Pack.Scheduler.Once.Log(LogLevel.Info, e.Pack.Info.Id + " gone", e.Text, line);
                }
                return UserData.Create(new ConnectionRef { Pack = e.Pack }, ConnectionDescriptor.Instance);
            }
            var h = CoreApi.Connect(c, e.Key, fn, e.Text);
            h.Once = once;
            if (!c.Scope.Ended)
            {
                e.Pack.Listeners.Add(h);
                if (e.Key.Name == "players.joined" && e.Key.Target == null) e.Pack.Scheduler.JoinedAlready(e.Pack, h);
            }
            return UserData.Create(new ConnectionRef { Pack = e.Pack, Handler = c.Scope.Ended ? null : h }, ConnectionDescriptor.Instance);
        }

        // Why nothing will ever be heard about this player or thing, or null.
        private static string GoneWhy(PackRuntime pack, object target)
        {
            if (target is AreaRef area) return area.Removed ? "this area is gone" : null;
            if (target is ObjectRef o) return o.State == ObjectRef.Life.Gone ? "this object is gone" : null;
            if (!(target is uint id)) return null;
            var diff = pack.Scheduler.Diff;
            // One who isn't on the host but was at the last look still gets their left.
            if (diff == null || !diff.HasLeft(id))
            {
                if (diff?.Known?.ContainsKey(id) == true) return null;
                try
                {
                    if (pack.Host.PlayerById(id).HasValue) return null;
                }
                catch (Exception) { return null; }      // not known: connect
            }
            return "this player has left";
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((EventRef)obj).Pack.Charge();
            throw Members.Set("event", index, Names);
        }

        public string AsString(object obj) => "event " + ((EventRef)obj).Text;

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var e = (EventRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    e.Pack.Charge();
                    return DynValue.NewString(AsString(e));
                }, "event.__tostring");
            if (metaname == "__call")
                return DynValue.NewCallback((c, a) =>
                {
                    e.Pack.Charge();
                    throw new ScriptRuntimeException(e.Text + " is an event, use " + e.Text + ":connect(fn)");
                }, "event.__call");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    e.Pack.Charge();
                    return DynValue.NewBoolean(a[0].UserData?.Object is EventRef x && a[1].UserData?.Object is EventRef y && x.Equals(y));
                }, "event.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }

    /// <summary><c>:disconnect()</c>; strict and read-only.</summary>
    internal sealed class ConnectionDescriptor : IUserDataDescriptor
    {
        public static readonly ConnectionDescriptor Instance = new ConnectionDescriptor();

        internal static readonly string[] Names = { "disconnect" };

        public string Name => "connection";
        public Type Type => typeof(ConnectionRef);

        public DynValue Index(Script script, object obj, DynValue index, bool isDirectIndexing)
        {
            var connection = (ConnectionRef)obj;
            connection.Pack.Charge();
            if (index.Type != DataType.String || index.String != "disconnect") throw Members.Unknown("connection", index, Names);
            return DynValue.NewCallback((c, a) =>
            {
                connection.Pack.Charge();
                Members.Colon(a, connection, "connection:disconnect()");
                new CallCtx { Args = new CallbackArguments(a.GetArray(1), false), Name = "connection:disconnect" }.NoMore(0);
                var h = connection.Handler;
                if (h == null) return DynValue.Nil;
                connection.Pack.Listeners.Remove(h);
                // A "once" is out already when its run is queued. The handler that disconnects itself goes on: it is still in
                // the queue, and a run that needs more than one slice has to find its place there.
                var current = connection.Pack.CurrentItem;
                connection.Pack.Queue.RemoveAll(w => w.Handler == h && w != current && !w.Started);
                return DynValue.Nil;
            }, "connection.disconnect");
        }

        public bool SetIndex(Script script, object obj, DynValue index, DynValue value, bool isDirectIndexing)
        {
            ((ConnectionRef)obj).Pack.Charge();
            throw Members.Set("connection", index, Names);
        }

        public string AsString(object obj) => "connection";

        public DynValue MetaIndex(Script script, object obj, string metaname)
        {
            var connection = (ConnectionRef)obj;
            if (metaname == "__tostring")
                return DynValue.NewCallback((c, a) =>
                {
                    connection.Pack.Charge();
                    return DynValue.NewString("connection");
                }, "connection.__tostring");
            if (metaname == "__eq")
                return DynValue.NewCallback((c, a) =>
                {
                    connection.Pack.Charge();
                    return DynValue.NewBoolean(ReferenceEquals(a[0].UserData?.Object, a[1].UserData?.Object));
                }, "connection.__eq");
            return null;
        }

        public bool IsTypeCompatible(Type type, object obj) => type.IsInstanceOfType(obj);
    }
}
