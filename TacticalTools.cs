using System;
using ApexCommon;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class TacticalTools
    {
        private static uint _empCooldownUntil;

        internal static void Update(Ped suspect)
        {
            if (Main.EnableVehicleEmp && InputHelper.IsKeyComboJustPressed("TriggerEmp", Main.TriggerEmpModifier, Main.TriggerEmpKey))
            {
                TriggerEmpPulse(suspect);
            }
        }

        private static void TriggerEmpPulse(Ped suspect)
        {
            uint now = Game.GameTime;
            if (now < _empCooldownUntil)
            {
                int remSec = Math.Max(1, (int)Math.Ceiling((_empCooldownUntil - now) / 1000.0));
                NotificationHelper.DisplayStatus("Apex Tactics", $"~y~EMP RECHARGING ({remSec}s)...");
                return;
            }

            Ped player = Game.LocalPlayer.Character;
            Vehicle suspectVeh = Main.SafeGetVehicle(suspect);
            float maxRange = Math.Max(5f, Main.EmpRangeMeters);

            if (!SafeExecution.IsValidEntity(player) || !SafeExecution.IsValidEntity(suspectVeh) || player.DistanceTo(suspectVeh) > maxRange)
            {
                NotificationHelper.DisplayStatus("Apex Tactics", $"~y~EMP OUT OF RANGE (Must be within {maxRange:0}m)");
                return;
            }

            uint cooldownMs = (uint)(Math.Max(1f, Main.EmpCooldownSeconds) * 1000f);
            _empCooldownUntil = now + cooldownMs;

            if (Main.EnableEmpEffects)
            {
                PlayInitialEmpDischargeEffects(suspectVeh);
            }

            TireAndEngineDynamics.RegisterEmpHit(suspectVeh);
            NotificationHelper.DisplayStatus("Apex Tactics", "~b~EMP DISCHARGE — ELECTRONICS & ENGINE FAILING");
        }

        private static void PlayInitialEmpDischargeEffects(Vehicle suspectVeh)
        {
            SafeExecution.TryInvoke("TacticalTools.EmpFx", delegate
            {
                // Electronic discharge pulse sound + brief electrical horn short on target vehicle
                NativeFunction.Natives.PLAY_SOUND_FRONTEND(-1, "Power_Down", "DLC_HEIST_HACKING_SNAKE_SOUNDS", true);
                NativeFunction.Natives.START_VEHICLE_HORN(suspectVeh, 260, Game.GetHashKey("HELDDOWN"), false);

                // Request & fire native electrical spark burst on suspect's hood
                NativeFunction.Natives.REQUEST_NAMED_PTFX_ASSET("core");
                if (NativeFunction.Natives.HAS_NAMED_PTFX_ASSET_LOADED<bool>("core"))
                {
                    Vector3 hoodPos = suspectVeh.GetOffsetPosition(new Vector3(0f, 1.55f, 0.35f));
                    NativeFunction.Natives.USE_PARTICLE_FX_ASSET("core");
                    NativeFunction.Natives.START_PARTICLE_FX_NON_LOOPED_AT_COORD(
                        "ent_sht_electrical_box",
                        hoodPos.X,
                        hoodPos.Y,
                        hoodPos.Z,
                        0f,
                        0f,
                        suspectVeh.Heading,
                        1.45f,
                        false,
                        false,
                        false
                    );
                }
            });
        }

        internal static void Reset()
        {
            _empCooldownUntil = 0;
        }
    }
}
