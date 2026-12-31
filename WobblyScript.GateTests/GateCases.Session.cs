using System;
using System.Collections.Generic;
using System.Linq;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // Group F: the session core: when packs start and stop, the picks, the starting mode and faults.
    internal static partial class GateCases
    {
        private static readonly NetState Solo = new NetState { InSession = true, Authority = true, Offline = true };
        private static readonly NetState Hosting = new NetState { InSession = true, Authority = true };
        private static readonly NetState CustomHosting = new NetState { InSession = true, Authority = true, CustomWindow = true };
        private static readonly NetState CustomNotYetUp = new NetState { InSession = true, Authority = true, Offline = true, CustomWindow = true };
        private static readonly NetState Joined = new NetState { InSession = true };

        private static SessionFlow InWorld()
        {
            var flow = new SessionFlow();
            flow.WorldLoaded(false);
            return flow;
        }

        private static void Trip(SessionFlow flow)
        {
            flow.WorldUnloading();
            flow.WorldLoaded(false);
        }

        private static void ToMenu(SessionFlow flow)
        {
            flow.WorldUnloading();
            flow.WorldLoaded(true);
        }

        private static List<FlowAction> Updates(SessionFlow flow, int n, NetState s, bool settings = true)
        {
            var list = new List<FlowAction>();
            for (int i = 0; i < n; i++) list.Add(flow.Update(s, settings));
            return list;
        }

        private static void Session(List<GateCase> list)
        {
            Add(list, "F1", () =>
            {
                var table = new (string Name, NetState Net, SessionKind? Kind, FlowAction Action)[]
                {
                    ("offline", Solo, SessionKind.Offline, FlowAction.Start),
                    ("custom", CustomHosting, SessionKind.CustomGame, FlowAction.Start),
                    ("vanilla", Hosting, SessionKind.Vanilla, FlowAction.None),
                    ("client", Joined, SessionKind.Vanilla, FlowAction.None),
                    ("custom client", new NetState { InSession = true, CustomWindow = true }, SessionKind.Vanilla, FlowAction.None),
                    ("custom, still offline", CustomNotYetUp, null, FlowAction.None),
                    ("no session", new NetState { Authority = true }, null, FlowAction.None),
                };
                foreach (var row in table)
                {
                    var flow = InWorld();
                    Check.Equal(row.Action, flow.Update(row.Net, true), row.Name + " action");
                    Check.Equal(row.Kind, flow.Kind, row.Name + " kind");
                    Check.Equal(row.Action == FlowAction.Start, flow.Started, row.Name + " started");
                    if (flow.Started) Check.Equal(row.Kind.Value, flow.RunningAs, row.Name + " running as");
                    Check.Equal(FlowAction.None, flow.Update(row.Net, true), row.Name + " again");
                }

                var late = InWorld();
                var actions = Updates(late, 3, CustomNotYetUp);
                actions.AddRange(Updates(late, 3, CustomHosting));
                Check.Equal(1, actions.Count(a => a == FlowAction.Start), "starts");
                Check.That(!actions.Contains(FlowAction.Stop) && actions[3] == FlowAction.Start, "the start is at CustomGame");
                Check.Equal(SessionKind.CustomGame, late.RunningAs, "running as");
                Check.That(late.FirstWorld, "first world");

                var menu = new SessionFlow();
                menu.WorldLoaded(true);
                Check.Equal(FlowAction.None, menu.Update(Solo, true), "at the menu");

                var ended = InWorld();
                ended.Update(CustomHosting, true);
                Check.Equal(FlowAction.Stop, ended.Update(Solo, true), "the hosted game drops");
                Check.Equal("the hosted game ended", ended.StopReason, "reason");

                var dropped = InWorld();
                dropped.Update(Solo, true);
                Check.Equal(FlowAction.Stop, dropped.Update(new NetState(), true), "the offline session ends");
                Check.Equal("the session ended", dropped.StopReason, "reason");

                var client = InWorld();
                int sessions = 0;
                client.SessionEnded = () => sessions++;
                client.Update(Solo, true);
                Check.Equal(FlowAction.Stop, client.Update(Joined, true), "became a client");
                Check.Equal("not the host any more", client.StopReason, "reason");
                client.Update(Joined, true);
                Check.Equal(1, sessions, "SessionEnded once");

                var joined = InWorld();
                joined.Update(CustomHosting, true);
                joined.Update(Joined, true);
                Trip(joined);
                Check.Equal(FlowAction.None, joined.Update(Hosting, true), "a vanilla host after joining someone");
                Check.Equal(SessionKind.Vanilla, joined.Kind, "the latch after joining someone");
                return "";
            });

            Add(list, "F2", () =>
            {
                var settingsFirst = new SessionFlow();
                var actions = Updates(settingsFirst, 2, Solo);
                settingsFirst.WorldLoaded(false);
                actions.AddRange(Updates(settingsFirst, 2, Solo));
                Check.Equal("None None Start None", string.Join(" ", actions), "settings, then world");

                var worldFirst = InWorld();
                actions = Updates(worldFirst, 2, Solo, false);
                Check.That(!worldFirst.Started, "started without settings");
                actions.AddRange(Updates(worldFirst, 2, Solo));
                Check.Equal("None None Start None", string.Join(" ", actions), "world, then settings");
                return "";
            });

            Add(list, "F3", () =>
            {
                var flow = InWorld();
                Check.Equal(FlowAction.Start, flow.Update(CustomHosting, true), "first");
                Check.That(flow.FirstWorld, "first world");
                Trip(flow);
                Check.Equal(FlowAction.Start, flow.Update(Hosting, true), "after the trip");
                Check.Equal(SessionKind.CustomGame, flow.RunningAs, "running as");
                Check.That(!flow.FirstWorld, "still the first world");
                return "";
            });

            Add(list, "F4", () =>
            {
                var flow = InWorld();
                flow.Update(CustomHosting, true);
                ToMenu(flow);
                flow.WorldUnloading();
                flow.WorldLoaded(false);
                Check.Equal(FlowAction.None, flow.Update(Hosting, true), "a vanilla host");
                Check.Equal(SessionKind.Vanilla, flow.Kind, "kind");
                ToMenu(flow);
                flow.WorldUnloading();
                flow.WorldLoaded(false);
                Check.Equal(FlowAction.Start, flow.Update(CustomHosting, true), "the next custom game");
                Check.That(flow.FirstWorld, "its first world");
                return "";
            });

            Add(list, "F5", () =>
            {
                var flow = InWorld();
                flow.Update(Solo, true);
                Check.Equal(FlowAction.Stop, flow.Update(Hosting, true), "online");
                Check.That(!flow.Started, "still started");
                Check.Equal("the session went online; packs picked for offline play stop", flow.StopReason, "reason");
                Check.That(Updates(flow, 3, Solo).All(a => a == FlowAction.None), "restarted");
                Trip(flow);
                Check.Equal(FlowAction.Start, flow.Update(Solo, true), "the next world");
                return "";
            });

            Add(list, "F6", () =>
            {
                var flow = InWorld();
                Updates(flow, 2, Hosting);
                Check.That(Updates(flow, 3, Solo).All(a => a == FlowAction.None) && !flow.Started, "started after the drop");
                return "";
            });

            Add(list, "F7", () =>
            {
                var rig = new Rig();
                var pack = rig.Start(Rig.Dir12("p", "for i = 1, 150000 do end modes.register{ id='m', on_start=function() end }"));
                rig.S.StartingMode = "p:m";
                rig.Frame();
                Check.Equal(PackState.Loading, pack.Info.State, "after one frame: " + rig.LastErrors());
                rig.Frame();
                rig.Idle();
                rig.Run(2);
                Check.That(pack.Pauses >= 2, "loaded in too few frames: " + pack.Pauses);
                Check.Equal("p:m", rig.S.ActiveMode?.Key ?? "none", "mode: " + rig.LastErrors());
                Check.Equal(null, rig.S.StartingMode, "starting mode left");

                // A request or a stop drops it.
                rig.S.RequestMode("none");
                rig.Run(1);
                rig.S.StartingMode = "p:m";
                rig.S.RequestMode("none");
                Check.Equal(null, rig.S.StartingMode, "a request leaves the starting mode");
                rig.Run(2);
                Check.That(rig.S.ActiveMode == null && rig.S.StartingMode == null, "a request doesn't clear it");
                rig.S.StartingMode = "p:m";
                rig.S.StopAll("test", false);
                Check.Equal(null, rig.S.StartingMode, "StopAll doesn't clear it");
                return "";
            });

            Add(list, "F8", () =>
            {
                var rig = new Rig();
                var bad = rig.Start(Rig.Dir12("bad", "error('nope')"));
                var badInfo = rig.Last;
                var good = rig.Start(Rig.Dir12("good", "modes.register{ id='m', on_start=function() end }"));
                rig.S.StartingMode = "bad:m";
                rig.Idle();
                rig.Run(2);
                Check.Equal(PackState.Faulted, bad.Info.State, "bad");
                Check.Equal(PackState.Running, good.Info.State, "good");
                Check.That(rig.S.ActiveMode == null, "a mode is active");
                Check.Equal("none", rig.Host.ModeKeys.Last(), "ModeChanged");
                var line = "game mode bad:m can't start: " + badInfo.Reason;
                Check.That(rig.Host.Feeds.Contains(line), "feed: " + string.Join(" | ", rig.Host.Feeds));
                rig.Expect(line);
                rig.S.RequestMode("good:x");
                rig.Run(1);
                rig.Expect("game mode good:x can't start: the pack has no such mode");
                rig.S.RequestMode("gone:m");
                rig.Run(1);
                rig.Expect("game mode gone:m can't start: unknown");
                return "";
            });

            Add(list, "F9", () =>
            {
                foreach (var net in new[] { Solo, CustomHosting })
                {
                    var rig = new Rig();
                    var flow = new SessionFlow();
                    flow.SessionEnded = () => rig.S.SessionFaults.Clear();
                    flow.WorldLoaded(true);
                    flow.WorldLoaded(false);
                    Check.Equal(FlowAction.Start, flow.Update(net, true), "start");
                    var dir = Rig.Dir12("p", "error('nope')");
                    rig.Start(dir);
                    var first = rig.Last;
                    rig.Idle();
                    Check.Equal(PackState.Faulted, first.State, "faulted");

                    for (int trip = 0; trip < 2; trip++)
                    {
                        rig.S.StopAll("world unloading", true);
                        rig.S.Packs.Clear();
                        Trip(flow);
                        Check.Equal(FlowAction.Start, flow.Update(net, true), "start after the trip");
                        Check.That(rig.Start(dir) == null, "started again");
                        Check.Equal(PackState.Faulted, rig.Last.State, "state after the trip");
                        Check.Equal("stopped earlier in this session: " + first.Reason, rig.Last.Reason, "reason");
                    }

                    rig.S.StopAll("world unloading", true);
                    rig.S.Packs.Clear();
                    ToMenu(flow);
                    flow.WorldUnloading();
                    flow.WorldLoaded(false);
                    flow.Update(net, true);
                    Check.That(rig.Start(dir) != null, "still dropped after the menu: " + rig.Last.Reason);
                }
                return "";
            });

            // Goes in 3c: in 1.2 connect lists those there whether the poll ran or not (M4), so only an old pack shows the poll.
            Add(list, "F10", () =>
            {
                var rig = new Rig();
                rig.S.BeforeModeSwitch = () => rig.Diff.Poll(rig.S, rig.Host);
                rig.Load("p", "modes.register{ id='m', on_start=function() " +
                    "for _, p in ipairs(players.all()) do log.info('saw', p.name) end " +
                    "events.on('player_joined', function(p) log.info('saw', p.name) end) end }");
                rig.Host.AddPlayer(2, "Bob", false);
                rig.S.RequestMode("p:m");
                rig.S.Tick();       // no poll before this switch
                rig.Run(5);
                Check.Equal("p:m", rig.S.ActiveMode?.Key ?? "none", "mode: " + rig.LastErrors());
                Check.Equal(1, rig.Host.LogCount("saw Bob"), "Bob seen");
                return "";
            });

            Add(list, "F11", () =>
            {
                string long64 = new string('a', 64);
                var picks = HostPicks.Parse("a,b,,A,x y, c,d\n," + long64 + "a," + long64 + ",a,b.c-d_e", "b:round");
                Check.Equal("a,b,c," + long64 + ",b.c-d_e", picks.Format(), "ids");
                Check.Equal("b:round", picks.Mode, "mode");
                foreach (var mode in new[] { null, "", "none", "z:round", "b", "b:", "b:Round", "b:round:x", "b:round\n", ":round" })
                    Check.Equal("none", HostPicks.Parse("a,b", mode).Mode, "mode " + mode);
                var again = HostPicks.Parse(picks.Format(), picks.Mode);
                Check.Equal(picks.Format(), again.Format(), "round trip");
                Check.Equal(picks.Mode, again.Mode, "round trip mode");
                var empty = HostPicks.Parse(null, null);
                Check.That(empty.Packs.Count == 0 && empty.Format() == "" && empty.Mode == "none", "empty");
                var spaced = HostPicks.Parse("a, b , c d", "b:round");
                Check.Equal("a,b", spaced.Format(), "spaces around names");
                Check.Equal("b:round", spaced.Mode, "mode of a spaced name");
                return "";
            });

            Add(list, "F12", () =>
            {
                string Modes(IEnumerable<string> entries) => ", \"modes\": [" + string.Join(",", entries) + "]";
                string M(string id, string name = "N") => "{\"id\": \"" + id + "\", \"name\": \"" + name + "\"}";

                var good = Rig.Info(Rig.Dir12("p", "", Modes(Enumerable.Range(0, 16).Select(i => M("m" + i)))));
                Check.Equal(PackState.Off, good.State, "16 modes: " + good.Reason);
                Check.Equal(16, good.Manifest.Modes.Count, "declared");

                var bad = new (string Name, string Extra, string Reason)[]
                {
                    ("bad id", Modes(new[] { M("Round") }), "id must match"),
                    ("no id", Modes(new[] { "{\"name\": \"N\"}" }), "id must match"),
                    ("no name", Modes(new[] { "{\"id\": \"m\"}" }), "name must be"),
                    ("long name", Modes(new[] { M("m", new string('n', 65)) }), "name must be"),
                    ("17 modes", Modes(Enumerable.Range(0, 17).Select(i => M("m" + i))), "too many modes"),
                    ("duplicate", Modes(new[] { M("m"), M("m") }), "declared twice"),
                    ("not an object", Modes(new[] { "\"m\"" }), "needs an id and a name"),
                    ("not a list", ", \"modes\": {}", "must be a list"),
                };
                foreach (var row in bad)
                {
                    var info = Rig.Info(Rig.Dir12("p", "", row.Extra));
                    Check.That(info.State == PackState.Refused && info.Reason.Contains(row.Reason), row.Name + ": " + info.State + " " + info.Reason);
                }

                const string Warning = "no modes.register is for it";
                const string Register = "modes.register{ id='a', on_start=function() end }";
                var same = new Rig();
                same.Load12("p", Register, Modes(new[] { M("a") }));
                Check.Equal(0, same.Host.LogCount(Warning), "matching modes");
                var missing = new Rig();
                var pack = missing.Load12("p", Register, Modes(new[] { M("a"), M("b"), M("c") }));
                Check.Equal(PackState.Running, pack.Info.State, "state");
                Check.Equal(2, missing.Host.LogCount(Warning), "a warning each");
                missing.Expect("lists the mode 'b'");
                missing.Expect("lists the mode 'c'");
                var extra = new Rig();
                var refused = extra.Load12("p", Register, Modes(new[] { M("b") }));
                Check.That(refused.Info.State == PackState.Faulted && refused.Info.Reason.Contains("no mode 'a'"), refused.Info.State + " " + refused.Info.Reason);
                return "[" + refused.Info.Reason + "]";
            });

            Add(list, "F13", () =>
            {
                var draft = new HostDraft();
                draft.Load("a", "none");
                draft.SetMode("b:round");
                Check.Equal("b:round", draft.Picks.Mode, "mode");
                Check.Equal("a,b", draft.Picks.Format(), "the mode ticks its pack");
                draft.SetMode("b:other");
                Check.Equal("a,b", draft.Picks.Format(), "ticked once");

                var snapshot = draft.Snapshot();
                draft.SetPack("a", false);
                Check.Equal("b:other", draft.Picks.Mode, "unticking another pack keeps the mode");
                draft.SetPack("b", false);
                Check.Equal("none", draft.Picks.Mode, "unticking the mode's pack");
                Check.Equal("", draft.Picks.Format(), "unticked");
                draft.SetPack("c", true);
                Check.Equal("a,b", snapshot.Format(), "snapshot packs");
                Check.Equal("b:other", snapshot.Mode, "snapshot mode");

                draft.SetMode("none");
                Check.Equal("c", draft.Picks.Format(), "none leaves the ticks");
                // Stepping through the modes on the way to another leaves nothing ticked.
                draft.SetMode("d:one");
                draft.SetMode("d:two");
                draft.SetMode("e:round");
                Check.Equal("c,e", draft.Picks.Format(), "a mode passed on the way");
                draft.SetMode("c:mode");
                Check.Equal("c", draft.Picks.Format(), "the player's own tick");
                draft.SetMode("none");
                Check.Equal("c", draft.Picks.Format(), "stays without its mode");
                draft.SetMode("e:round");
                draft.SetPack("e", false);
                draft.SetPack("e", true);
                draft.SetMode("none");
                Check.Equal("c,e", draft.Picks.Format(), "a pack ticked by hand after its mode");
                draft.SetMode("d:one");
                draft.Load("d", "d:one");
                draft.SetMode("none");
                Check.Equal("d", draft.Picks.Format(), "loaded picks count as the player's");
                draft.SetPack("d", false);
                draft.SetPack("c", true);
                // "b" isn't "bb": only the unticked pack's own mode is reset.
                draft.SetMode("bb:round");
                draft.SetPack("b", false);
                Check.Equal("bb:round", draft.Picks.Mode, "a longer id");
                return "";
            });
        }
    }
}
