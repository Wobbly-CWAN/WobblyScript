using System;
using System.Collections.Generic;

// The game's traffic as far as Game/Traffic.cs uses it, so TRF1 runs the mod's own file.
namespace ModdingToolkit
{
    internal static class ModInterop
    {
        public static IEnumerable<T> Items<T>(IEnumerable<T> list) => list;
    }
}

namespace WobblyScript
{
    internal static class UnitySingleton<T> where T : class
    {
        public static T Instance;
        public static T GetRawInstance() => Instance;
    }

    internal sealed class TrafficManager
    {
        public uint maxVehicles;
        public readonly List<PlayerVehicleRoadAI> active_aiVehicles = new List<PlayerVehicleRoadAI>();
        /// <summary>Putting a car away fails, as a car in a bad state would.</summary>
        public bool Broken;

        public void MakeAvaliable(PlayerVehicleRoadAI driver)
        {
            if (Broken) throw new InvalidOperationException("broken car");
            active_aiVehicles.Remove(driver);
        }

        public static implicit operator bool(TrafficManager x) => x != null;
    }

    internal sealed class PlayerVehicleRoadAI
    {
        public readonly Seats Seats = new Seats();
        public PlayerVehicleRoadAI GetPlayerVehicle() => this;
        public Seats GetActionEnterExitInteract() => Seats;
        public static implicit operator bool(PlayerVehicleRoadAI x) => x != null;
    }

    internal sealed class Seats
    {
        public int Players;
        public int GetControllersInVehicleCount() => Players;
        public static implicit operator bool(Seats x) => x != null;
    }
}
