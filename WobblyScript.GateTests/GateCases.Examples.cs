using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using WobblyScript.Core;

namespace WobblyScript.GateTests
{
    // EX1: the three example packs of docs/examples/, loaded from their embedded files, each through a scene.
    internal static partial class GateCases
    {
        private static PackDir ExamplePack(string id)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var memory = new Dictionary<string, byte[]>(System.StringComparer.Ordinal);
            foreach (var path in new[] { PackManifest.FileName, "server/main.lua" })
            {
                using (var stream = assembly.GetManifestResourceStream("examples/" + id + "/" + path))
                {
                    Check.That(stream != null, "not embedded: " + id + "/" + path);
                    var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    memory[path] = bytes.ToArray();
                }
            }
            return new PackDir { Id = id, Folder = id, Where = "docs/examples/" + id, Memory = memory };
        }

        // The pack, started with every permission its manifest asks for ticked.
        private static PackRuntime StartExample(Rig rig, string id)
        {
            var dir = ExamplePack(id);
            var manifest = Rig.Info(dir).Manifest;
            Check.That(manifest != null, id + ": bad manifest");
            foreach (var grant in new[] { "world.spawn", "players.control", "world.weather" }) rig.Approved.Add(id + "/" + grant);
            var pack = rig.Start(dir);
            Check.That(pack != null, id + " didn't start: " + rig.Last.Reason);
            rig.Idle();
            return pack;
        }

        private static void Seconds(Rig rig, double seconds)
        {
            double end = rig.Host.Time + seconds - 0.01;
            while (rig.Host.Time < end)
            {
                rig.Host.Time += 0.1 - Rig.FrameSeconds;
                rig.Frame();
            }
        }

        private static void Clean(Rig rig, PackRuntime pack)
        {
            Check.Equal(PackState.Running, pack.Info.State, pack.Info.Id + ": " + rig.LastErrors());
            Check.That(!rig.Host.Logs.Any(l => l.StartsWith("Error") || l.StartsWith("Warning")),
                pack.Info.Id + ": " + rig.LastErrors());
        }

        private static List<TestHost.TestObject> Alive(Rig rig, string kind) =>
            rig.Host.Objects.Values.Where(o => o.Alive && o.Row.Id == kind).ToList();

        private static void Examples(List<GateCase> list)
        {
            Add(list, "EX1", () =>
            {
                DashScene();
                HillScene();
                StormScene();
                return "dash, hill and storm";
            });
        }

        private static void DashScene()
        {
            var rig = new Rig();
            var host = rig.Host;
            host.AddPlayer(2, "<size=90>x", false);
            host.Place(2, 500, 1, 0);
            host.BodyIds[2] = 20;
            host.TeleportsNow = true;
            var pack = StartExample(rig, "checkpoint-dash");
            int Said(string text) => host.Banners.Count(b => b.Text == text);

            void Gate(float x)
            {
                host.Place(1, x, 1, 0);
                Seconds(rig, 1);
                var answer = rig.S.Commands.Run(new[] { "gate" }, 1, false, true, out bool error);
                Check.That(!error, "cmd gate: " + answer);
                Seconds(rig, 1);
            }
            Gate(0);
            Gate(100);
            var flags = Alive(rig, "flag");
            Check.Equal("2 102", string.Join(" ", flags.Select(o => o.X)), "flags, beside the gates' middles");
            Check.That(flags.All(o => o.Fixed), "the flags are fixed");

            host.Place(1, 300, 1, 0);
            rig.S.RequestMode("checkpoint-dash:dash");
            Seconds(rig, 1);

            // A death before any gate moves nobody.
            host.BodyIds[2] = 21;
            Seconds(rig, 5);
            Check.Equal(0, host.Teleports.Count, "respawned with no gate reached");

            host.Place(2, 0, 1, 0);
            Seconds(rig, 5);
            Check.Equal(1, Said("Checkpoint 1 of 2"), "the first gate");

            // Dies past gate 1 and comes back far off: brought to gate 1.
            host.Place(2, 40, 1, 0);
            Seconds(rig, 1);
            host.States[(2, PlayerState.Dead)] = true;
            Seconds(rig, 1);
            host.States[(2, PlayerState.Dead)] = false;
            host.BodyIds[2] = 22;
            host.Place(2, 700, 1, 0);
            Seconds(rig, 2);
            Check.Equal("2:0,0,0", string.Join(" ", host.Teleports.Select(t => t.Id + ":" + t.X + "," + t.Y + "," + t.Z)),
                "back at the last gate");

            // The game takes gate 2's flag; walking into the gate puts it back.
            host.Lose(host.Objects.Values.First(o => o.Alive && o.X == 103).Key);
            Seconds(rig, 1);
            Check.Equal(1, Alive(rig, "flag").Count, "flags after one was lost");
            host.Place(2, 100, 1, 0);
            Seconds(rig, 5);
            Check.Equal(2, Alive(rig, "flag").Count, "flags after someone walked in");
            Check.Equal(1, Said("size=90x finished!"), "the finish banner");
            Clean(rig, pack);
        }

        private static void HillScene()
        {
            var rig = new Rig();
            var host = rig.Host;
            host.AddPlayer(2, "<size=90>x", false);
            host.Place(1, 300, 1, 0);
            host.Place(2, 500, 1, 0);
            host.FreeSpots.Add(new Vec3 { X = 0, Y = 1, Z = 0 });
            host.NewBody(1);
            host.NewBody(2);
            string Gold() => string.Join(" ", host.Bodies.Where(b => b.Value.Now.B == 0).Select(b => b.Key));
            var pack = StartExample(rig, "king-of-the-hill");
            rig.S.RequestMode("king-of-the-hill:hill");
            Seconds(rig, 2);
            var first = Alive(rig, "flag");
            Check.Equal(1, first.Count, "one flag");

            // Two on the hill score nothing and nobody is tinted; Bo alone does, until the win banner.
            host.Place(1, 1, 1, 0);
            host.Place(2, 0, 1, 1);
            Seconds(rig, 10);
            Check.Equal("", Gold(), "tinted while two stand there");
            host.Place(1, 300, 1, 0);
            Seconds(rig, 3);
            Check.Equal("2", Gold(), "the king");
            host.Place(2, 500, 1, 0);
            Seconds(rig, 2);
            Check.Equal("", Gold(), "still tinted after leaving");

            // The hill moves at 60 s: the old flag goes, a new one stands at the new place.
            host.FreeSpots[0] = new Vec3 { X = 50, Y = 1, Z = 0 };
            Seconds(rig, 45);
            Check.That(!first[0].Alive, "the old flag is still there");
            Check.Equal("50", string.Join(" ", Alive(rig, "flag").Select(o => o.X)), "the new flag");
            Check.Equal(2, host.Banners.Count(b => b.Text == "The hill moved!"), "moves");

            host.Place(2, 50, 1, 0);
            int Won() => host.Banners.Count(b => b.Text == "size=90x wins! New round, the hill moved.");
            for (int i = 0; i < 80 && Won() == 0; i++) Seconds(rig, 1);
            Check.Equal(1, Won(), "the winner: " + rig.LastErrors() + " " + string.Join(" | ", host.Banners.Select(b => b.Text)));
            Check.That(!host.Banners.Any(b => b.Text.Contains("<")), "a name reached a banner as a tag");
            Check.Equal("", Gold(), "the gold after the win");

            // The next round starts at 0: 59 s more on the hill win nothing, the 60th does.
            void Stand() => host.Place(2, Alive(rig, "flag")[0].X, 1, 0);
            host.FreeSpots[0] = new Vec3 { X = 50, Y = 1, Z = 0 };
            for (int i = 0; i < 55; i++) { Stand(); Seconds(rig, 1); }
            Check.Equal(1, Won(), "a second win before 60 new points");
            for (int i = 0; i < 20 && Won() == 1; i++) { Stand(); Seconds(rig, 1); }
            Check.Equal(2, Won(), "the second round's winner");
            Clean(rig, pack);
        }

        private static void StormScene()
        {
            var rig = new Rig();
            var host = rig.Host;
            host.Place(1, 0, 1, 0);
            for (uint id = 2; id <= 16; id++)
            {
                host.AddPlayer(id, "P" + id, false);
                host.Place(id, 100 * id, 1, 0);
            }
            var pack = StartExample(rig, "prop-storm");
            Seconds(rig, 12);
            Check.Equal(0, host.Objects.Count, "balls in clear weather");

            host.WeatherNow = host.WeatherList.IndexOf("storm");
            Seconds(rig, 5);
            var balls = Alive(rig, "beach_ball");
            Check.Equal(System.Math.Min(16, Limits.SpawnBurst), balls.Count, "balls of the first fall");
            Check.That(balls.All(b => b.Y == 13 && System.Math.Abs(b.X % 100 > 50 ? b.X % 100 - 100 : b.X % 100) <= 6),
                "balls above the players");
            Check.That(host.Shakes.Count >= 16, "cameras shaken: " + host.Shakes.Count);

            Seconds(rig, 15);
            Check.That(balls.All(b => b.Alive), "swept up before 20 s");
            host.WeatherNow = 0;
            Seconds(rig, 6);
            Check.That(balls.All(b => !b.Alive), "not swept up after 20 s");
            Seconds(rig, 20);
            Check.Equal(0, Alive(rig, "beach_ball").Count, "balls left after the storm");
            Clean(rig, pack);

            // A game without a storm: one log line and nothing more.
            var calm = new Rig();
            calm.Host.WeatherList = new List<string> { "clear", "rain" };
            var idle = StartExample(calm, "prop-storm");
            Seconds(calm, 6);
            Check.That(calm.Host.Logged("this game has no storm weather"), "no word about the missing storm");
            Clean(calm, idle);
        }
    }
}
