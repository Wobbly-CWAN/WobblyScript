// Stage 3 hosts for real, but nobody else can join: direct IP (no lobby is made), its socket bound to this PC only, and the
// Steam lobby call blocked for the whole run. Desktop, Steam exe only; Game Pass: Il2Cpp/FriendsOnlyHost.cs.
using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using HarmonyLib;
using HawkNetworking;
using ModdingToolkit;
using ModdingToolkit.Testing;
using UnityEngine;

// Steam only: these are real fields here.
#pragma warning disable CWAN006

namespace WobblyScriptSelfTest
{
#if !NET6_0_OR_GREATER
    internal static class SafeHost
    {
        public const int Port = 27915;   // ws2/launch-desktop.sh watches the same port

        private static readonly BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static Harmony harmony;
        private static Type netManager;
        private static bool armed;

        public static int LobbyCalls { get; private set; }
        public static int SocketStarts { get; private set; }

        // The two-PC run only: the one address of this PC the socket may be on besides loopback, and how many other PCs may join.
        public static IPAddress Lan;
        public static int Guests;

        /// <summary>Call in Awake: from then on this process can't make a Steam lobby or open a direct-IP socket to the network.</summary>
        public static void Install()
        {
            harmony = new Harmony("cwan.wobblyscript.selftest.safehost");
            var lobby = AccessTools.DeclaredMethod(typeof(SteamP2PNetworkManager), "HostServer", new[] { typeof(int) })
                ?? throw new MissingMethodException("SteamP2PNetworkManager.HostServer");
            harmony.Patch(lobby, prefix: new HarmonyMethod(typeof(SafeHost), nameof(NoLobby)));
            netManager = AccessTools.TypeByName("LiteNetLib.NetManager") ?? throw new TypeLoadException("LiteNetLib.NetManager");
            var start = AccessTools.DeclaredMethod(netManager, "Start", new[] { typeof(IPAddress), typeof(IPAddress), typeof(int) })
                ?? throw new MissingMethodException("NetManager.Start(IPAddress, IPAddress, int)");
            harmony.Patch(start, prefix: new HarmonyMethod(typeof(SafeHost), nameof(ThisPcOnly)));
        }

        // The native-mode path (CwanNetworkManager's base call) ends here: no lobby.
        private static bool NoLobby() { LobbyCalls++; return false; }

        private static void ThisPcOnly(ref IPAddress __0, ref IPAddress __1)
        {
            SocketStarts++;
            __0 = Lan ?? IPAddress.Loopback;
            __1 = IPAddress.IPv6Loopback;
        }

        /// <summary>Switches to direct IP and proves both patches. Null when hosting is safe, else why not.</summary>
        public static string Prepare()
        {
            try
            {
                if (harmony == null) return "not installed";
                if (GameInfo.Flavour != BuildFlavour.Steam) return "not the Steam exe";
                var off = KitProbe.NetProxy("off");
                if (off != "") return "the toolkit's network manager is off: " + off;
                var settled = KitProbe.DirectIp("settled");
                if (settled != "") return "the main menu isn't settled: " + settled;
                var why = KitProbe.NetProxyDirect(true);
                if (why != null) return "no direct mode: " + why;
                why = ProbeSocket();
                if (why != null) return why;
                WobblyNetworkManager.Instance.SetPort((ushort)Port);
                // Left on by a Disconnect outside a game, it drops the next game at once; this host path doesn't clear it.
                AccessTools.Field(typeof(WobblyNetworkManager), "bDisconnectOnceConnected")?.SetValue(WobblyNetworkManager.Instance, false);
                if (!armed) { ModHostSetup.BeforeHost += LastCheck; armed = true; }
                return Problem();
            }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        // The same call the toolkit's transport makes, on the same port; its sockets must be on this PC's own addresses.
        private static string ProbeSocket()
        {
            var listener = Activator.CreateInstance(AccessTools.TypeByName("LiteNetLib.EventBasedNetListener"));
            var probe = Activator.CreateInstance(netManager, netManager.GetConstructors()[0].GetParameters()
                .Select((p, i) => i == 0 ? listener : p.HasDefaultValue ? p.DefaultValue : null).ToArray());
            try
            {
                if (!(bool)AccessTools.DeclaredMethod(netManager, "Start", new[] { typeof(int) }).Invoke(probe, new object[] { Port }))
                    return "UDP port " + Port + " can't be opened";
                return Open(probe);
            }
            finally { AccessTools.DeclaredMethod(netManager, "Stop", Type.EmptyTypes).Invoke(probe, null); }
        }

        // Null when every socket of a NetManager is on a loopback address.
        private static string Open(object manager)
        {
            var socket = netManager.GetField("_socket", Any).GetValue(manager);
            var v4 = (Socket)socket.GetType().GetField("_udpSocketv4", Any).GetValue(socket);
            var v6 = (Socket)socket.GetType().GetField("_udpSocketv6", Any).GetValue(socket);
            if (v4 == null) return "no IPv4 socket";
            foreach (var s in new[] { v4, v6 })
                if (s?.LocalEndPoint is IPEndPoint at && !IPAddress.IsLoopback(at.Address) && !at.Address.Equals(Lan)) return "the socket is open to the network: " + at;
            return null;
        }

        /// <summary>Null while nobody else can be in the game, else what's wrong. Before, during and after hosting.</summary>
        public static string Problem()
        {
            if (KitProbe.NetProxy("mode") != "Direct") return "the transport isn't direct IP: " + KitProbe.NetProxy("mode");
            if (LobbyCalls > 0) return "the game tried to make a Steam lobby";
            var m = HawkNetworkManager.InstanceExists ? HawkNetworkManager.DefaultInstance : null;
            if (m == null) return "no network manager";
            var lite = m.GetType().GetField("lite", Any)?.GetValue(m);
            var live = lite?.GetType().GetField("socket", Any)?.GetValue(lite);
            if (live != null)
            {
                var open = Open(live);
                if (open != null) return open;
            }
            else if (m.IsConnected() && !m.IsOffline()) return "the game's socket can't be read";
            int others = m.IsConnected() ? m.GetPlayers().Where(c => c != null && !c.Me).Select(c => c.Id).Distinct().Count() : 0;   // a count, never a name
            return others > Guests ? others + " other connection(s), " + Guests + " allowed" : null;
        }

        // Runs right before the game's Play: the last moment hosting can be stopped.
        private static void LastCheck(ModHostContext context)
        {
            var why = Problem();
            if (why != null) context.Cancel("self-test: " + why);
        }

        /// <summary>Leaves the game at once.</summary>
        public static void Leave()
        {
            if (HawkNetworkManager.InstanceExists && HawkNetworkManager.DefaultInstance.IsConnected()) WobblyNetworkManager.Instance.Disconnect();
        }
    }
#endif
}
