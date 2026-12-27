using System;
using System.Collections.Generic;
using System.Linq;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class PursuitTrafficYield
    {
        private const int BrakeAction = 24;
        private const int BrakeDurationMs = 1100;
        private const uint DriverCooldownMs = 3000;
        private const int MaxActionsPerScan = 4;
        private const float CorridorHalfWidth = 6f;
        private static readonly Dictionary<uint, uint> LastBrakeByDriver = new Dictionary<uint, uint>();
        private static uint _lastScanTime;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            var suspectVehicle = Main.SafeGetVehicle(suspect);
            if (!SafeExecution.IsValidEntity(suspectVehicle) || suspectVehicle.Driver != suspect ||
                suspectVehicle.Speed < 5f)
                return;

            uint now = Game.GameTime;
            uint scanInterval = (uint)(350 * StabilityGuard.PressureScaleMultiplier);
            if (now - _lastScanTime < scanInterval) return;
            _lastScanTime = now;

            foreach (var entry in new List<KeyValuePair<uint, uint>>(LastBrakeByDriver))
            {
                if (now - entry.Value >= DriverCooldownMs)
                    LastBrakeByDriver.Remove(entry.Key);
            }

            Vector3 origin = suspectVehicle.Position;
            Vector3 forward = suspectVehicle.ForwardVector;
            forward.Z = 0f;
            if (forward.Length() < 0.1f) return;
            forward.Normalize();
            Vector3 side = new Vector3(-forward.Y, forward.X, 0f);
            float maxDistance = Math.Min(Main.YieldConeDistanceMeters, suspectVehicle.Speed * 4f);
            if (!(maxDistance > 5f)) return;

            Vehicle[] nearby = WorldScanCache.GetNearbyVehicles(origin, maxDistance + 20f);
            if (nearby == null || nearby.Length == 0)
            {
                var entities = World.GetEntities(origin, maxDistance + 20f, GetEntitiesFlags.ConsiderGroundVehicles);
                if (entities == null) return;
                nearby = entities.OfType<Vehicle>().ToArray();
            }

            var pursuitPeds = new HashSet<uint>();
            AddParticipants(pursuitPeds, Functions.GetPursuitPeds(pursuit));
            AddParticipants(pursuitPeds, Functions.GetPursuitCops(pursuit));
            var candidates = new List<KeyValuePair<float, Vehicle>>();
            foreach (Vehicle vehicle in nearby)
            {
                if (!SafeExecution.IsValidEntity(vehicle) || vehicle == suspectVehicle || vehicle.HasSiren ||
                    vehicle.IsSirenOn || vehicle.Model.IsEmergencyVehicle || vehicle.Speed < 2f)
                    continue;

                Ped driver = vehicle.Driver;
                if (!SafeExecution.IsValidEntity(driver) || driver.IsPlayer || driver.IsDead ||
                    pursuitPeds.Contains(driver.Handle.Value) || LastBrakeByDriver.ContainsKey(driver.Handle.Value))
                    continue;

                Vector3 offset = vehicle.Position - origin;
                Vector3 velocity = vehicle.Velocity;
                if (TryFindConflict(offset, velocity, forward, side, suspectVehicle.Speed, maxDistance, out float distance))
                    candidates.Add(new KeyValuePair<float, Vehicle>(distance, vehicle));
            }

            candidates.Sort((left, right) => left.Key.CompareTo(right.Key));
            int actions = 0;
            foreach (var candidate in candidates)
            {
                if (actions >= MaxActionsPerScan) break;
                Vehicle vehicle = candidate.Value;
                if (!SafeExecution.IsValidEntity(vehicle)) continue;
                Ped driver = vehicle.Driver;
                if (!SafeExecution.IsValidEntity(driver) || driver.IsPlayer || driver.IsDead ||
                    pursuitPeds.Contains(driver.Handle.Value) || LastBrakeByDriver.ContainsKey(driver.Handle.Value))
                    continue;

                SafeExecution.TryInvoke("TrafficYield.Brake", () =>
                {
                    NativeFunction.Natives.TASK_VEHICLE_TEMP_ACTION(driver, vehicle, BrakeAction, BrakeDurationMs);
                    LastBrakeByDriver[driver.Handle.Value] = now;
                    actions++;
                });
            }
        }

        internal static bool TryFindConflict(Vector3 offset, Vector3 velocity, Vector3 forward, Vector3 side,
            float pursuitSpeed, float maxDistance, out float distance)
        {
            distance = 0f;
            if (Math.Abs(offset.Z) > 4f) return false;

            float along = Vector3.Dot(offset, forward);
            float across = Vector3.Dot(offset, side);
            float acrossSpeed = Vector3.Dot(velocity, side);
            float alongSpeed = Vector3.Dot(velocity, forward);
            if (Math.Abs(across) <= CorridorHalfWidth)
            {
                // Let vehicles already in the crossing clear it. Yield same-direction traffic ahead.
                if (alongSpeed <= 0f || Math.Abs(acrossSpeed) > alongSpeed) return false;
                distance = along;
                return distance > 5f && distance <= maxDistance;
            }

            if (Math.Abs(acrossSpeed) < 2f || across * acrossSpeed >= 0f) return false;

            float timeToCross = -across / acrossSpeed;
            if (timeToCross > 3f) return false;
            distance = along + alongSpeed * timeToCross;
            return distance > 5f && distance <= maxDistance &&
                Math.Abs(distance / pursuitSpeed - timeToCross) <= 1.1f;
        }

        private static void AddParticipants(HashSet<uint> handles, Ped[] peds)
        {
            if (peds == null) return;
            foreach (Ped ped in peds)
            {
                if (SafeExecution.IsValidEntity(ped)) handles.Add(ped.Handle.Value);
            }
        }

        internal static void Reset()
        {
            // Existing native actions expire on their own.
            _lastScanTime = 0;
        }
    }
}
