using System.Collections.Generic;

namespace WobblyScript.GateTests
{
    /// <summary>The offline gate cases; the in-game self-test links the same files.</summary>
    internal static partial class GateCases
    {
        public static List<GateCase> All()
        {
            var list = new List<GateCase>();
            Sandbox(list);
            Loops(list);
            Bombs(list);
            Compiling(list);
            Api(list);
            Lifecycle(list);
            return list;
        }

        private static void Add(List<GateCase> list, string name, System.Func<string> run) =>
            list.Add(new GateCase { Name = name, Run = run });
    }
}
