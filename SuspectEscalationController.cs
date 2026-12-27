using System;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class SuspectEscalationController
    {
        private static readonly Random Rng = new Random();
        private static uint _handledSuspectHandle;
        private static uint _immobilizedSince;

        private const float MpsToMph = 2.23694f;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            if (!Main.EnableEscalationBehavior) return;
            if (_handledSuspectHandle == suspect.Handle.Value) return;

            Vehicle veh = Main.SafeGetVehicle(suspect);
            if (!SafeExecution.IsValidEntity(veh)) return;

            float speedMph = veh.Speed * MpsToMph;
            bool immobilized = speedMph <= Main.StoppedSpeedThresholdMph &&
                               (PitController.IsBoxedIn || !veh.IsDriveable || veh.EngineHealth <= 160f);

            if (!immobilized)
            {
                _immobilizedSince = 0;
                return;
            }

            if (_immobilizedSince == 0)
            {
                _immobilizedSince = Game.GameTime;
                return;
            }

            if (Game.GameTime - _immobilizedSince < 2200) return;

            _handledSuspectHandle = suspect.Handle.Value;
            int roll = Rng.Next(1, 101);

            if (roll <= Main.SurrenderChancePercent)
            {
                NativeFunction.Natives.TASK_LEAVE_VEHICLE(suspect, veh, 0);
                NativeFunction.Natives.TASK_HANDS_UP(suspect, 30000, 0, -1, false);
                NotificationHelper.DisplayStatus("Apex Tactics", "~g~SUSPECT SURRENDERING — HANDS UP");
            }
            else if (SafeExecution.IsValidEntity(Game.LocalPlayer.Character))
            {
                NativeFunction.Natives.TASK_LEAVE_VEHICLE(suspect, veh, 256);
                NativeFunction.Natives.TASK_SMART_FLEE_PED(suspect, Game.LocalPlayer.Character, 250f, -1, false, false);
                NotificationHelper.DisplayStatus("Apex Tactics", "~r~SUSPECT BAILED OUT ON FOOT");
            }
        }

        internal static void Reset()
        {
            _handledSuspectHandle = 0;
            _immobilizedSince = 0;
        }
    }
}
