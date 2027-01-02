using System.Collections.Generic;
using System.Linq;

namespace WobblyScript.GateTests
{
    /// <summary>The offline gate cases; the in-game self-test links the same files.</summary>
    internal static partial class GateCases
    {
        /// <summary>
        /// The in-game self-test sets this: the time limits of B10, C8, C15 and D2 are then recorded as numbers, not checked.
        /// </summary>
        internal static System.Action<string, double> TimeSink = null;

        private static void Record(string key, double value) => TimeSink?.Invoke(key, value);

        private static void TimeLimit(string key, double ms, double max, bool applies, string what)
        {
            if (TimeSink != null) TimeSink(key, ms);
            else if (applies) Check.That(ms < max, what + "took " + ms + " ms");
        }

        public static List<GateCase> All()
        {
            var list = new List<GateCase>();
            Sandbox(list);
            Loops(list);
            Stack(list);
            Bombs(list);
            Compiling(list);
            Api(list);
            Modules(list);
            Callbacks(list);
            GrantCases(list);
            Requires(list);
            Tasks(list);
            Timers(list);
            TimerQueue(list);
            Dev(list);
            Review(list);
            Lifecycle(list);
            Session(list);
            Docs(list);
            SpawnDocs(list);
            Actions(list);
            Tag(list);
            Numbers(list);
            Fixtures12(list);
            Values12(list);
            Break12(list);
            Players12(list);
            Positions(list);
            Direction12(list);
            Colors(list);
            OldNameCases(list);
            Extra12(list);
            Stays(list);
            Arrivals12(list);
            Died12(list);
            Stacks12(list);
            Tasks12(list);
            Errors12(list);
            Events12(list);
            Events12b(list);
            Guides12(list);
            LettingGo(list);
            Main12(list);
            ParkedCases(list);
            Moves12(list);
            Anchors12(list);
            Camera12(list);
            Drive12(list);
            Momentum13(list);
            Boards12(list);
            LuaModules12(list);
            Respawn12(list);
            Builtins12(list);
            Modes12(list);
            ModeCalls(list);
            Needs12(list);
            Remote12(list);
            Review12(list);
            Review12b(list);
            LibraryCases(list);
            ThingCases(list);
            ThingReviewCases(list);
            ThingEvents(list);
            Review12c(list);
            Shared12(list);
            Names12(list);
            Status(list);
            Linked12(list);
            ModCases12(list);
            ThingSampleCases(list);
            VoteKick(list);
            Permissions(list);
            ObjectCases(list);
            PlayerEvents(list);
            AreaCases(list);
            AreaObjectCases(list);
            WorldCases(list);
            Examples(list);
            Saved12(list);
            Storage12(list);
            Data12(list);
            LaunchPacks(list);
            OldPacks(list);
            Manifest13Cases(list);
            Modes13Cases(list);
            ScriptModes13(list);
            World13Cases(list);
            Pieces13Cases(list);
            Columns13Cases(list);
            TrafficSwitch(list);
            Cheats13Cases(list);
            Icons13Cases(list);
            Control14(list);
            return list;
        }

        // Cases that can't pass until something outside this piece is there. A release has none.
        // Here and not in Program.cs: the in-game self-test skips them too.
        internal static readonly (string Name, string Reason)[] Parked = System.Array.Empty<(string, string)>();

        // In DocExamples.cs, which only the offline suite compiles.
        static partial void Docs(List<GateCase> list);
        // In GateCases.Fixtures12.cs, which the self-test leaves out: it has no embedded fixtures.
        static partial void Fixtures12(List<GateCase> list);
        static partial void Values12(List<GateCase> list);
        static partial void OldPacks(List<GateCase> list);

        // In LaunchPacks.cs, likewise: LT4 reads the self-test's own sources.
        static partial void LaunchPacks(List<GateCase> list);

        // In TrafficCases.cs, likewise: it needs the game's types stood in.
        static partial void TrafficSwitch(List<GateCase> list);

        // In Program.cs, likewise.
        static partial void ParkedCases(List<GateCase> list);

        // In DocSpawns.cs, likewise.
        static partial void SpawnDocs(List<GateCase> list);

        private static void Add(List<GateCase> list, string name, System.Func<string> run) =>
            list.Add(new GateCase { Name = name, Run = run });
    }
}
