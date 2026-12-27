using System;
using System.Collections.Generic;
using System.Linq;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class ConvoyFormationManager
    {
        private static uint _lastConvoyPulse;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            uint pulseInterval = (uint)(400 * StabilityGuard.PressureScaleMultiplier);
            if (Game.GameTime - _lastConvoyPulse < pulseInterval) return;
            _lastConvoyPulse = Game.GameTime;

            List<Vehicle> cruisers = GetSortedPursuitCruisers(pursuit, suspect);
            if (cruisers.Count == 0) return;

            Vehicle suspectVeh = Main.SafeGetVehicle(suspect);
            float targetSpeedMps = SafeExecution.IsValidEntity(suspectVeh) ? suspectVeh.Speed : suspect.Speed;

            bool inSharpTurn = false;
            if (SafeExecution.IsValidEntity(suspectVeh))
            {
                Vector3 rotVel = NativeFunction.Natives.GET_ENTITY_ROTATION_VELOCITY<Vector3>(suspectVeh);
                if (Math.Abs(rotVel.Z) > 0.48f) inSharpTurn = true;
            }

            float convoyMaxSpeed = inSharpTurn
                ? Math.Max(11f, targetSpeedMps * Main.CornerSlowdownFactor)
                : Math.Max(16f, targetSpeedMps + 6.5f);

            Ped player = Game.LocalPlayer.Character;
            Vehicle playerVeh = NativeSafe.GetSeatedCruiserSafe(player, allowFrontPassenger: true);

            int startIndex = PrimaryLockController.PlayerIsPrimary ? 1 : 0;
            Vehicle leader = (PrimaryLockController.PlayerIsPrimary && SafeExecution.IsValidEntity(playerVeh))
                ? playerVeh
                : (SafeExecution.IsValidEntity(suspectVeh) ? suspectVeh : null);

            for (int i = startIndex; i < cruisers.Count && i < Main.MaxTrailUnits; i++)
            {
                Vehicle currentCruiser = cruisers[i];
                if (!SafeExecution.IsValidEntity(currentCruiser) || !SafeExecution.IsValidEntity(currentCruiser.Driver)) continue;

                // Do not throttle cruisers[0] when PIT or Box-In is actively authorized
                if (PitController.IsAssignedUnit(currentCruiser) || (i == 0 && PitController.IsBoxedIn))
                {
                    continue;
                }

                Ped driver = currentCruiser.Driver;
                NativeFunction.Natives.SET_DRIVER_ABILITY(driver, 1.0f);
                NativeFunction.Natives.SET_DRIVER_AGGRESSIVENESS(driver, 0.25f);
                float unitCornerSpeed = inSharpTurn
                    ? convoyMaxSpeed * LawVehicleRealism.CornerSpeedMultiplier(currentCruiser, 1f)
                    : convoyMaxSpeed;
                unitCornerSpeed = IntersectionIntelligence.LimitPursuitSpeed(currentCruiser, unitCornerSpeed);
                NativeFunction.Natives.SET_DRIVE_TASK_MAX_CRUISE_SPEED(driver, unitCornerSpeed);

                Vehicle targetAhead = (i == 0) ? leader : cruisers[i - 1];
                if (SafeExecution.IsValidEntity(targetAhead) && targetAhead != currentCruiser)
                {
                    float spacing = Main.BaseTrailSpacingMeters + (i * 2.5f);
                    // The player's lead vehicle influences spacing only; it receives no vehicle handling edits.
                    if (i == startIndex && PrimaryLockController.PlayerIsPrimary && !Main.ApplyToPlayerVehicles)
                        spacing = Main.BaseTrailSpacingMeters + (i * 2.5f);
                    else
                        spacing = LawVehicleRealism.EscortSpacing(currentCruiser, spacing);
                    float distToAhead = currentCruiser.DistanceTo(targetAhead);

                    if (distToAhead < 7.5f)
                    {
                        NativeFunction.Natives.SET_DRIVE_TASK_MAX_CRUISE_SPEED(driver, Math.Max(4f, targetAhead.Speed * 0.85f));
                    }
                    else if (i > 0 && StabilityGuard.TryClaimCruiserTaskSlot(currentCruiser))
                    {
                        NativeFunction.Natives.TASK_VEHICLE_ESCORT(
                            driver,
                            currentCruiser,
                            targetAhead,
                            -1,
                            unitCornerSpeed,
                            786468,
                            spacing,
                            0,
                            12.0f
                        );
                    }
                }
            }
        }

        internal static List<Vehicle> GetSortedPursuitCruisers(LHandle pursuit, Ped suspect)
        {
            Ped[] cops = Functions.GetPursuitCops(pursuit);
            if (cops == null || cops.Length == 0) return new List<Vehicle>();

            HashSet<uint> seen = new HashSet<uint>();
            List<Vehicle> vehicles = new List<Vehicle>();

            foreach (Ped cop in cops)
            {
                if (!SafeExecution.IsValidEntity(cop) || cop.IsPlayer) continue;
                Vehicle veh = Main.SafeGetVehicle(cop);
                if (!SafeExecution.IsValidEntity(veh) || veh.Driver != cop || veh.Model.IsHelicopter) continue;
                if (seen.Add(veh.Handle.Value))
                {
                    vehicles.Add(veh);
                }
            }

            return vehicles.OrderBy(v => v.DistanceTo(suspect)).ToList();
        }

        internal static void Reset() { }
    }
}
