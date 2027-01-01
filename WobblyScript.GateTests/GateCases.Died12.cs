using System.Collections.Generic;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // players.died, also for a death the game answers with a new body before the next look. Player 1 is the host, 2 joined.
    internal static partial class GateCases
    {
        // Player 2, alive in body 1, heard on players and on the player.
        private static Rig Alive(out int from)
        {
            var rig = With(2);
            rig.Host.BodyIds[2] = 1;
            rig.Host.States[(2, PlayerState.Dead)] = false;
            rig.Load("case", "for _, e in ipairs{'died', 'respawned'} do players[e]:connect(function(p) print(e) end) " +
                "players.find('2')[e]:connect(function() print('own ' .. e) end) end");
            rig.Run(2);
            from = rig.Host.Logs.Count;
            return rig;
        }

        // The old body is gone and had died; body is the new one.
        private static void Killed(Rig rig, int body)
        {
            rig.Host.LastDied.Add(2);
            rig.Host.BodyIds[2] = body;
            rig.Run(2);
        }

        private const string Died = "own died died", Respawned = "own respawned respawned";

        private static void Died12(List<GateCase> list)
        {
            Add(list, "DI1", () =>
            {
                var rig = Alive(out int from);
                Killed(rig, 2);
                Check.Equal(Died + " " + Respawned, Marks(rig, from), "an instant death");
                return "";
            });

            Add(list, "DI2", () =>
            {
                var rig = Alive(out int from);
                rig.Host.States[(2, PlayerState.Dead)] = true;
                rig.Run(5);
                Check.Equal(Died, Marks(rig, from), "lying dead");
                rig.Host.States[(2, PlayerState.Dead)] = false;
                Killed(rig, 2);
                Check.Equal(Died + " " + Respawned, Marks(rig, from), "the new body");
                return "";
            });

            Add(list, "DI3", () =>
            {
                var rig = Alive(out int from);
                rig.Host.BodyIds[2] = 2;
                rig.Run(2);
                Check.Equal(Respawned, Marks(rig, from), "a new body without a death");
                return "";
            });

            Add(list, "DI4", () =>
            {
                var rig = Alive(out int from);
                Killed(rig, 2);
                Killed(rig, 3);
                var once = Died + " " + Respawned;
                Check.Equal(once + " " + once, Marks(rig, from), "two instant deaths");
                return "";
            });

            Add(list, "DI5", () =>
            {
                var rig = Alive(out int from);
                rig.Host.States[(2, PlayerState.Dead)] = true;
                rig.Host.LastDied.Add(2);
                rig.Host.BodyIds[2] = 2;
                rig.Run(5);
                var first = Died + " " + Respawned + " " + Died;
                Check.Equal(first, Marks(rig, from), "the new body dead already");
                Killed(rig, 3);
                Check.Equal(first + " " + Respawned + " " + Died, Marks(rig, from), "and the next one after a death that was seen");
                return "";
            });

            Add(list, "DI6", () =>
            {
                var rig = Alive(out int from);
                rig.Host.BodyIds.Remove(2);
                rig.Host.LastDied.Add(2);
                rig.Run(1);
                Check.Equal(Died, Marks(rig, from), "the new body's id can't be read yet");
                rig.Host.BodyIds[2] = 2;
                rig.Run(2);
                Check.Equal(Died + " " + Respawned, Marks(rig, from), "a look later");
                return "";
            });

            Add(list, "DI7", () =>
            {
                var rig = Alive(out int from);
                rig.Host.LastDiedThrows = true;
                rig.Host.BodyIds[2] = 2;
                rig.Run(5);
                Check.Equal(Respawned, Marks(rig, from), "respawned still comes");
                Check.Equal(1, Count(rig, "no old bodies here"), "one warning; " + rig.LastErrors());
                return "";
            });

            Add(list, "DI8", () =>
            {
                var rig = new Rig();
                rig.Load("case", "players.died:connect(function() print('died') end)");
                rig.Host.AddPlayer(2, "P2", false);
                int calls = rig.Host.LastDiedCalls;
                rig.Host.LastDied.Add(2);
                int from = rig.Host.Logs.Count;
                rig.Diff.Poll(rig.S, rig.Host);
                Check.Equal(2, rig.Host.LastDiedCalls - calls, "both looked at, the new one too");
                Check.Equal("", Marks(rig, from), "nothing raised at a first look");
                return "";
            });
        }
    }
}
