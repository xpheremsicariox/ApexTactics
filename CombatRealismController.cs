using System;
using System.Collections.Generic;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    /// <summary>
    /// Conservative pursuit-only combat tuning inspired by the user's combatbehaviour.meta.
    /// Does not alter combatbehaviour.meta, spawn entities, or replace LSPDFR combat tasks.
    /// </summary>
    internal static class CombatRealismController
    {
        private static readonly HashSet<uint> Applied = new HashSet<uint>();
        private static uint _lastUpdate;
        private const uint ScanIntervalMs = 1250;
        private const float MaxDistanceMeters = 100f;

        internal static void Update(LHandle pursuit)
        {
            if (!Main.EnableCombatRealism || StabilityGuard.IsUnderFramePressure) return;

            uint now = Game.GameTime;
            if (unchecked(now - _lastUpdate) < ScanIntervalMs) return;
            _lastUpdate = now;
            // Bound cached handles for long duty sessions / high turnover.
            if (Applied.Count > 256) Applied.Clear();

            Ped player = Game.LocalPlayer.Character;
            if (!SafeExecution.IsValidEntity(player)) return;

            // LSPDFR owns pursuit/AI behavior; only adjust bounded parameters,
            // never assign tasks or change player/civilian combat behavior.
            if (Main.EnableOfficerCoverBehavior || Main.EnableTacticalUnitBehavior)
                ApplyOfficers(Functions.GetPursuitCops(pursuit), player);

            if (Main.EnableSuspectCombatBehavior)
                ApplySuspects(Functions.GetPursuitPeds(pursuit), player);
        }

        private static void ApplyOfficers(Ped[] officers, Ped player)
        {
            if (officers == null) return;
            int budget = Math.Max(1, Math.Min(12, Main.CombatMaxPedsPerScan));
            foreach (Ped officer in officers)
            {
                if (budget <= 0) break;
                if (!Eligible(officer, player)) continue;
                uint handle = officer.Handle.Value;
                if (Applied.Contains(handle)) continue;
                budget--;

                // Only a known SWAT model is treated as tactical, rather than
                // guessing unit type from vehicle, outfit or current task.
                bool tactical = officer.Model.Hash == Game.GetHashKey("s_m_y_swat_01");
                if (tactical ? !Main.EnableTacticalUnitBehavior : !Main.EnableOfficerCoverBehavior)
                    continue;

                ConfigurePed(officer, tactical ? 40 : 25,
                    tactical && Main.EnableTacticalUnitBehavior, false);
                Applied.Add(handle);
            }
        }

        private static void ApplySuspects(Ped[] suspects, Ped player)
        {
            if (suspects == null) return;
            int budget = Math.Max(1, Math.Min(12, Main.CombatMaxPedsPerScan));
            foreach (Ped suspect in suspects)
            {
                if (budget <= 0) break;
                if (!Eligible(suspect, player)) continue;
                uint handle = suspect.Handle.Value;
                if (Applied.Contains(handle)) continue;
                budget--;

                // Stable per-entity variety; no random stream or repeated changes.
                bool defensive = Main.EnableCombatAggressionVariation && (handle % 3 == 0);
                ConfigurePed(suspect, 14 + (int)(handle % 12), false, defensive);
                Applied.Add(handle);
            }
        }

        private static bool Eligible(Ped ped, Ped player)
        {
            if (!SafeExecution.IsValidEntity(ped) || ped.IsPlayer || ped.IsDead) return false;
            if (ped.DistanceTo(player) > MaxDistanceMeters) return false;
            // Do not disrupt officers/suspects in vehicles, arrests or surrender.
            if (ped.IsInAnyVehicle(false)) return false;
            return true;
        }

        private static void ConfigurePed(Ped ped, int accuracy, bool tactical, bool defensive)
        {
            SafeExecution.TryInvoke("CombatRealism.Configure", delegate
            {
                if (!SafeExecution.IsValidEntity(ped) || ped.IsDead || ped.IsPlayer) return;

                // Attribute 0: use cover; 34: peek variations; 42: can flank.
                // These are parameters, not task/animation overrides.
                NativeFunction.Natives.SET_PED_COMBAT_ATTRIBUTES(ped, 0, true);
                NativeFunction.Natives.SET_PED_COMBAT_ATTRIBUTES(ped, 34, true);
                if (tactical)
                {
                    NativeFunction.Natives.SET_PED_COMBAT_ATTRIBUTES(ped, 42, true);
                    NativeFunction.Natives.SET_PED_COMBAT_ABILITY(ped, 2);
                }
                if (Main.EnableRealisticAccuracy)
                    NativeFunction.Natives.SET_PED_ACCURACY(ped, Math.Max(5, Math.Min(65, accuracy)));

                // 1 = defensive; only selected pursuit suspects, never officers.
                if (defensive)
                    NativeFunction.Natives.SET_PED_COMBAT_MOVEMENT(ped, 1);
            });
        }

        internal static void Reset()
        {
            Applied.Clear();
            _lastUpdate = 0;
        }
    }
}
