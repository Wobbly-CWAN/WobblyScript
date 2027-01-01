using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ModdingToolkit;
using UnityEngine;

namespace WobblyScript
{
    /// <summary>Puts players into vehicles. Ours until the toolkit does it.</summary>
    internal interface ISeats
    {
        /// <remarks><c>done</c> runs once: null when the host sees them drive, else "seat taken", "gone", "dead",
        /// "no character", "player left", "failed".</remarks>
        void Enter(ModPlayer player, GameObject vehicle, Action<string> done);

        /// <summary>Everyone changes over in this frame, the driver first. <c>done</c> as in Enter, for the driver.</summary>
        void Swap(GameObject from, GameObject to, Action<string> done);
    }

    /// <summary>The game's own seat and swap calls, one job per player.</summary>
    internal sealed class OwnSeats : ISeats
    {
        private const float BesideMetres = 3f, FarMetres = 100f;
        private const double OutSeconds = 0.5, SeatSeconds = 2;
        // A swap's "out" and "in" leave in the same millisecond, and a joined PC can drop "in". It is told once more, later.
        private const double TellSeconds = 0.15;
        private const string Going = "";

        private static readonly MethodInfo InformTransform =
            ModInterop.Method(typeof(PlayerController), "ServerInformPlayerTransform");

        private enum Step { Moving, Out, Entering }

        private sealed class Job
        {
            public ModPlayer Player;
            public GameObject Vehicle;
            public Action<string> Done;
            public Step Step;
            public double At;
            public double TellAt;       // 0: nothing to tell
        }

        private readonly GameHost host;
        private readonly WobblyScriptPlugin plugin;
        private readonly Dictionary<uint, Job> jobs = new Dictionary<uint, Job>();

        public OwnSeats(GameHost host, WobblyScriptPlugin plugin)
        {
            this.host = host;
            this.plugin = plugin;
        }

        public void Enter(ModPlayer player, GameObject vehicle, Action<string> done)
        {
            var job = Start(player, vehicle, done);
            Run(job, () => Begin(job));
        }

        public void Swap(GameObject from, GameObject to, Action<string> done)
        {
            var driver = host.Guarded("reading a vehicle's driver", () => DriverOf(from), null);
            if (driver == null)
            {
                done("failed");
                return;
            }
            var job = Start(driver, to, done);
            Run(job, () => Change(job, from));
        }

        public void Tick()
        {
            if (jobs.Count == 0) return;
            foreach (var job in jobs.Values.ToList()) Run(job, () => Next(job));
        }

        /// <summary>The world is going: nobody is waiting for an answer any more.</summary>
        public void Clear() => jobs.Clear();

        private Job Start(ModPlayer player, GameObject vehicle, Action<string> done)
        {
            if (jobs.TryGetValue(player.NetworkId, out var earlier)) End(earlier, "failed");
            return jobs[player.NetworkId] = new Job { Player = player, Vehicle = vehicle, Done = done };
        }

        private void Run(Job job, Func<string> step)
        {
            var word = host.Guarded("seating a player", step, "failed");
            if (word != Going) End(job, word);
        }

        // Only once, also when an answer comes for a job that has ended.
        private void End(Job job, string word)
        {
            if (!jobs.TryGetValue(job.Player.NetworkId, out var current) || current != job) return;
            jobs.Remove(job.Player.NetworkId);
            job.Done(word);
        }

        private string Next(Job job)
        {
            if (!job.Player.IsValid) return "player left";
            if (job.Player.IsDead == true) return "dead";
            if (!job.Vehicle) return "gone";
            if (job.Step == Step.Out) return host.RealTime < job.At ? Going : Request(job);
            if (job.Step == Step.Moving) return Going;
            if (job.Player.IsSeated != true || !Drives(job)) return host.RealTime < job.At ? Going : "failed";
            if (host.RealTime < job.TellAt) return Going;
            if (job.TellAt > 0) host.Guarded("telling the other PCs about a swap", () => Tell(job.Vehicle));
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Begin(Job job)
        {
            var character = ((PlayerController)job.Player.GameController).GetPlayerCharacter();
            if (!character) return "no character";
            var ragdoll = character.GetRagdollController();
            if (ragdoll && !ragdoll.IsActiveRagdoll()) ragdoll.Wakeup(true);
            var vehicle = job.Vehicle.transform;
            var at = job.Player.Position;
            if (job.Player.IsSeated != true && !(at.HasValue && Vector3.Distance(at.Value, vehicle.position) > FarMetres))
                return Request(job);
            // The toolkit gets them out unhurt. "Out" and "in" are two messages, so a moment lies between.
            job.Step = Step.Moving;
            job.Player.Teleport(plugin, vehicle.position + vehicle.right * BesideMetres,
                Quaternion.Euler(0f, vehicle.eulerAngles.y, 0f), r =>
                {
                    if (r.Status != ModMoveStatus.Done)
                    {
                        End(job, Word(r.Status));
                        return;
                    }
                    job.Step = Step.Out;
                    job.At = host.RealTime + OutSeconds;
                });
            return Going;
        }

        private static string Word(ModMoveStatus status)
        {
            switch (status)
            {
                case ModMoveStatus.Dead: return "dead";
                case ModMoveStatus.NoCharacter: return "no character";
                case ModMoveStatus.TargetLeft: return "player left";
                default: return "failed";
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Request(Job job)
        {
            var controller = (PlayerController)job.Player.GameController;
            if (!controller.GetPlayerCharacter()) return "no character";
            var seats = SeatsOf(job.Vehicle);
            if (seats.GetDriversSeat().GetOccupier()) return "seat taken";
            seats.RequestEnter(controller);
            job.Step = Step.Entering;
            job.At = host.RealTime + SeatSeconds;
            return Going;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private string Change(Job job, GameObject from)
        {
            var old = SeatsOf(from);
            var next = SeatsOf(job.Vehicle);
            if (Riders(next).Count > 0) return "seat taken";
            old.SetShouldKnockoutbPlayerIfGoingFast(false);
            var riders = Riders(old);
            for (int i = riders.Count - 1; i >= next.GetSeatCount(); i--)
                riders[i].GetPlayerControllerInteractor().ForceRequestExit();
            ActionEnterExitInteract.Transfer(old, next);
            from.GetComponent<PlayerVehicle>().ServerSetGameObjectActive(false);
            job.Step = Step.Entering;
            job.At = host.RealTime + SeatSeconds;
            job.TellAt = host.RealTime + TellSeconds;
            return Going;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Tell(GameObject vehicle)
        {
            if (InformTransform == null) throw new MissingMethodException("PlayerController.ServerInformPlayerTransform");
            foreach (var rider in Riders(SeatsOf(vehicle))) ModInterop.Call(InformTransform, rider);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ActionEnterExitInteract SeatsOf(GameObject vehicle) =>
            vehicle.GetComponent<PlayerVehicle>().GetActionEnterExitInteract();

        // In the order of the seats, the driver's first.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<PlayerController> Riders(ActionEnterExitInteract vehicle)
        {
            var riders = new List<PlayerController>();
            var seats = vehicle.GetSeats();
            for (int i = 0; i < seats.Length; i++)
            {
                var rider = seats[i] ? seats[i].GetOccupier() : null;
                if (rider) riders.Add(rider);
            }
            return riders;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ModPlayer DriverOf(GameObject vehicle)
        {
            var driver = SeatsOf(vehicle).GetDriverController();
            if (!driver) return null;
            foreach (var p in Net.Players)
                if (p.IsValid && (PlayerController)p.GameController == driver) return p;
            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Drives(Job job) =>
            job.Vehicle.GetComponent<PlayerVehicle>().GetDriverPlayerController() == (PlayerController)job.Player.GameController;
    }
}
