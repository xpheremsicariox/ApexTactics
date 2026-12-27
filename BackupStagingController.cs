using System;
using System.Collections.Generic;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class BackupStagingController
    {
        private static uint _lastStagePulse;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            if (!Main.EnableBackupStaging) return;
            uint pulseInterval = (uint)(650 * StabilityGuard.PressureScaleMultiplier);
            if (Game.GameTime - _lastStagePulse < pulseInterval) return;
            _lastStagePulse = Game.GameTime;

            List<Vehicle> cruisers = ConvoyFormationManager.GetSortedPursuitCruisers(pursuit, suspect);
            if (cruisers.Count <= 2) return;

            Vehicle suspectVeh = Main.SafeGetVehicle(suspect);
            bool sceneStationary = PitController.IsBoxedIn || FelonyTakedownController.IsTakedownActive;

            for (int i = 2; i < cruisers.Count; i++)
            {
                Vehicle unit = cruisers[i];
                if (!SafeExecution.IsValidEntity(unit) || !SafeExecution.IsValidEntity(unit.Driver)) continue;

                float dist = unit.DistanceTo(suspect);

                if (sceneStationary)
                {
                    if (dist < Main.LateArrivalStageDistanceMeters + 8f && StabilityGuard.TryClaimCruiserTaskSlot(unit))
                    {
                        float sideSign = (i % 2 == 0) ? 1f : -1f;
                        float rad = (float)(Main.LateArrivalAngleDegrees * Math.PI / 180.0);
                        float lateralOffset = (float)Math.Sin(rad) * Main.LateArrivalStageDistanceMeters * sideSign;
                        float backOffset = -(float)Math.Cos(rad) * Main.LateArrivalStageDistanceMeters;

                        Vector3 anchor = SafeExecution.IsValidEntity(suspectVeh)
                            ? suspectVeh.GetOffsetPosition(new Vector3(lateralOffset, backOffset, 0f))
                            : suspect.GetOffsetPosition(new Vector3(lateralOffset, backOffset, 0f));

                        NativeFunction.Natives.TASK_VEHICLE_DRIVE_TO_COORD(
                            unit.Driver,
                            unit,
                            anchor.X,
                            anchor.Y,
                            anchor.Z,
                            11f,
                            0,
                            unit.Model.Hash,
                            786468,
                            2.5f,
                            1.0f
                        );
                    }
                }
                else if (i >= Main.MaxTrailUnits && SafeExecution.IsValidEntity(suspectVeh) && dist > 35f &&
                         StabilityGuard.TryClaimCruiserTaskSlot(unit))
                {
                    float flankSide = (i % 2 == 0) ? 18f : -18f;
                    Vector3 interceptPos = suspectVeh.GetOffsetPosition(new Vector3(flankSide, Main.FlankInterceptDistanceMeters, 0f));
                    NativeFunction.Natives.TASK_VEHICLE_DRIVE_TO_COORD(
                        unit.Driver,
                        unit,
                        interceptPos.X,
                        interceptPos.Y,
                        interceptPos.Z,
                        34f,
                        0,
                        unit.Model.Hash,
                        786468,
                        4.0f,
                        1.0f
                    );
                }
            }
        }

        internal static void Reset() { _lastStagePulse = 0; }
    }
}
