using System.Collections.Generic;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class PrimaryLockController
    {
        private static bool _manualLock;
        private static uint _lastTaskPulse;

        internal static bool PlayerIsPrimary { get; private set; }

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            if (InputHelper.IsKeyComboJustPressed("TogglePrimaryLock", Main.TogglePrimaryLockModifier, Main.TogglePrimaryLockKey))
            {
                _manualLock = !_manualLock;
                NotificationHelper.DisplayStatus("Apex Tactics", _manualLock ? "~g~PLAYER PRIMARY LOCKED" : "~y~AUTO PRIMARY DETECTION");
            }

            Ped player = Game.LocalPlayer.Character;
            Vehicle playerVeh = NativeSafe.GetSeatedCruiserSafe(player, allowFrontPassenger: true);

            if (!SafeExecution.IsValidEntity(playerVeh) || !playerVeh.HasSiren)
            {
                PlayerIsPrimary = false;
                ApexSuiteBus.PlayerHoldsPrimary = false;
                return;
            }

            float playerDist = playerVeh.DistanceTo(suspect);
            bool withinRange = playerDist <= Main.PlayerPrimaryRangeMeters;

            if (_manualLock)
            {
                PlayerIsPrimary = true;
            }
            else if (Main.AutoLockPlayerPrimary && withinRange)
            {
                PlayerIsPrimary = true;
            }
            else if (playerDist > Main.PlayerPrimaryRangeMeters + 18f)
            {
                PlayerIsPrimary = false;
            }

            ApexSuiteBus.PlayerHoldsPrimary = PlayerIsPrimary;

            if (!PlayerIsPrimary) return;
            uint pulseInterval = (uint)(450 * StabilityGuard.PressureScaleMultiplier);
            if (Game.GameTime - _lastTaskPulse < pulseInterval) return;
            _lastTaskPulse = Game.GameTime;

            List<Vehicle> aiCruisers = ConvoyFormationManager.GetSortedPursuitCruisers(pursuit, suspect);
            for (int i = 0; i < aiCruisers.Count; i++)
            {
                Vehicle cruiser = aiCruisers[i];
                if (!SafeExecution.IsValidEntity(cruiser) || !SafeExecution.IsValidEntity(cruiser.Driver)) continue;

                // When PIT Assist (Ctrl+P) or Box-In is active, free cruisers[0] so the secondary unit can surge forward and PIT!
                if (PitController.IsAssignedUnit(cruiser) || (i == 0 && PitController.IsBoxedIn))
                {
                    NativeFunction.Natives.SET_DRIVER_AGGRESSIVENESS(cruiser.Driver, 0.85f);
                    NativeFunction.Natives.SET_DRIVER_ABILITY(cruiser.Driver, 1.0f);
                    continue;
                }

                NativeFunction.Natives.SET_DRIVER_AGGRESSIVENESS(cruiser.Driver, 0.20f);
                NativeFunction.Natives.SET_DRIVER_ABILITY(cruiser.Driver, 1.0f);

                if (i == 0 && StabilityGuard.TryClaimCruiserTaskSlot(cruiser))
                {
                    NativeFunction.Natives.TASK_VEHICLE_ESCORT(
                        cruiser.Driver,
                        cruiser,
                        playerVeh,
                        -1,
                        32.0f,
                        786468,
                        Main.EscortTrailDistanceMeters,
                        0,
                        15.0f
                    );
                }
            }
        }

        internal static void Reset()
        {
            _manualLock = false;
            PlayerIsPrimary = false;
        }
    }
}
