using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class FelonyTakedownController
    {
        private static uint _suspectStoppedSince;
        private static bool _takedownDeployed;

        private const float MpsToMph = 2.23694f;

        internal static bool IsTakedownActive => _takedownDeployed;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            if (!Main.EnableFelonyTakedown) return;

            Vehicle suspectVeh = Main.SafeGetVehicle(suspect);
            float speedMph = SafeExecution.IsValidEntity(suspectVeh) ? suspectVeh.Speed * MpsToMph : suspect.Speed * MpsToMph;

            if (speedMph <= Main.StoppedSpeedThresholdMph)
            {
                if (_suspectStoppedSince == 0) _suspectStoppedSince = Game.GameTime;

                if (!_takedownDeployed && (Game.GameTime - _suspectStoppedSince) >= (uint)(Main.StoppedHoldSeconds * 1000f))
                {
                    _takedownDeployed = true;
                    DeployTacticalCover(pursuit, suspect);
                }
            }
            else
            {
                _suspectStoppedSince = 0;
                _takedownDeployed = false;
            }
        }

        private static void DeployTacticalCover(LHandle pursuit, Ped suspect)
        {
            Ped[] cops = Functions.GetPursuitCops(pursuit);
            if (cops == null) return;

            int aimingUnits = 0;
            foreach (Ped cop in cops)
            {
                if (!SafeExecution.IsValidEntity(cop) || cop.IsPlayer || aimingUnits >= 6) continue;
                Vehicle copVeh = Main.SafeGetVehicle(cop);
                if (SafeExecution.IsValidEntity(copVeh) && copVeh.Model.IsHelicopter) continue;
                if (cop.DistanceTo(suspect) > 35f) continue;

                aimingUnits++;
                if (cop.IsInAnyVehicle(false))
                {
                    NativeFunction.Natives.TASK_LEAVE_ANY_VEHICLE(cop, 0, 256);
                }

                NativeFunction.Natives.TASK_AIM_GUN_AT_ENTITY(cop, suspect, 18000, true);
            }

            if (aimingUnits > 0)
            {
                NotificationHelper.DisplayStatus("Apex Tactics", $"~r~FELONY TAKEDOWN — {aimingUnits} UNITS HOLDING COVER");
            }
        }

        internal static void Reset()
        {
            _suspectStoppedSince = 0;
            _takedownDeployed = false;
        }
    }
}
