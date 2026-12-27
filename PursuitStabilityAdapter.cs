using System;
using System.Collections.Generic;
using System.Reflection;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class StabilityGuard
    {
        private static readonly HashSet<uint> TaskedCruisersThisTick = new HashSet<uint>();
        private static readonly HashSet<uint> ManagedCruiserHandles = new HashSet<uint>();
        private static readonly HashSet<uint> SpikeShieldedVehicles = new HashSet<uint>();
        private static uint _lastShieldPulse;
        // Shared FPS and task-slot bookkeeping is provided by ApexCommon when
        // installed. Legacy fallback keeps this build compatible with older DLLs.
        private static bool _checkedSharedBudget;
        private static object _sharedBudget;
        private static MethodInfo _sharedBegin;
        private static MethodInfo _sharedClaim;
        private static MethodInfo _sharedPressure;

        private static void EnsureSharedBudget()
        {
            if (_checkedSharedBudget) return;
            _checkedSharedBudget = true;
            try
            {
                Type t = typeof(ApexSuiteBus).Assembly.GetType("ApexCommon.FrameTaskBudget", false);
                if (t == null) return;
                _sharedBudget = Activator.CreateInstance(t);
                _sharedBegin = t.GetMethod("BeginCycle", BindingFlags.Public | BindingFlags.Instance);
                _sharedClaim = t.GetMethod("TryClaim", BindingFlags.Public | BindingFlags.Instance);
                _sharedPressure = t.GetMethod("IsUnderPressure", BindingFlags.Public | BindingFlags.Static);
                if (_sharedBegin == null || _sharedClaim == null)
                {
                    _sharedBudget = null;
                    _sharedBegin = null;
                    _sharedClaim = null;
                }
            }
            catch (Exception ex)
            {
                _sharedBudget = null;
                Game.LogTrivial("[ApexTactics] Stability budget fallback: " + ex.GetType().Name);
            }
        }

        internal static bool IsUnderFramePressure
        {
            get
            {
                if (!Main.EnableStabilityGuard) return false;
                float fps = Game.FrameRate;
                EnsureSharedBudget();
                if (_sharedBudget != null && _sharedPressure != null)
                {
                    try
                    {
                        return (bool)_sharedPressure.Invoke(null,
                            new object[] { true, fps, Main.LowFpsThreshold });
                    }
                    catch (Exception ex)
                    {
                        _sharedBudget = null;
                        Game.LogTrivial("[ApexTactics] FPS pressure fallback: " + ex.GetType().Name);
                    }
                }
                return fps > 1f && fps < Main.LowFpsThreshold;
            }
        }

        internal static float PressureScaleMultiplier => IsUnderFramePressure ? 2.0f : 1.0f;

        internal static void BeginTick()
        {
            TaskedCruisersThisTick.Clear();
            EnsureSharedBudget();
            if (_sharedBudget != null)
            {
                try { _sharedBegin.Invoke(_sharedBudget, null); }
                catch (Exception ex)
                {
                    _sharedBudget = null;
                    Game.LogTrivial("[ApexTactics] Stability budget fallback: " + ex.GetType().Name);
                }
            }
        }

        /// <summary>
        /// Shields player and AI pursuit cruisers from friendly-fire tire bursts caused by
        /// Policing Redefined or vanilla roadblock spike strips.
        /// </summary>
        internal static void UpdateConvoySpikeShield(LHandle pursuit)
        {
            if (!Main.ProtectConvoyFromSpikes) return;

            uint now = Game.GameTime;
            if (now - _lastShieldPulse < 500) return;
            _lastShieldPulse = now;

            Ped player = Game.LocalPlayer.Character;
            Vehicle pVeh = NativeSafe.GetSeatedCruiserSafe(player, allowFrontPassenger: true);
            if (SafeExecution.IsValidEntity(pVeh) && pVeh.HasSiren && SpikeShieldedVehicles.Add(pVeh.Handle.Value))
            {
                NativeSafe.SetTiresCanBurst(pVeh, false);
            }

            Ped[] cops = Functions.GetPursuitCops(pursuit);
            if (cops == null) return;

            foreach (Ped cop in cops)
            {
                if (!SafeExecution.IsValidEntity(cop)) continue;
                Vehicle cVeh = Main.SafeGetVehicle(cop);
                if (!SafeExecution.IsValidEntity(cVeh) || cVeh.Model.IsHelicopter) continue;

                if (SpikeShieldedVehicles.Add(cVeh.Handle.Value))
                {
                    NativeSafe.SetTiresCanBurst(cVeh, false);
                }
            }
        }

        internal static bool TryClaimCruiserTaskSlot(Vehicle cruiser)
        {
            if (!SafeExecution.IsValidEntity(cruiser)) return false;
            if (!Main.EnableStabilityGuard) return true;

            uint handle = cruiser.Handle.Value;
            EnsureSharedBudget();
            if (_sharedBudget != null)
            {
                try
                {
                    bool acquired = (bool)_sharedClaim.Invoke(_sharedBudget,
                        new object[] { handle, true, Main.MaxControlledUnitsPerTick });
                    if (acquired) ManagedCruiserHandles.Add(handle);
                    return acquired;
                }
                catch (Exception ex)
                {
                    _sharedBudget = null;
                    Game.LogTrivial("[ApexTactics] Stability claim fallback: " + ex.GetType().Name);
                }
            }

            if (TaskedCruisersThisTick.Count >= Main.MaxControlledUnitsPerTick &&
                !TaskedCruisersThisTick.Contains(handle))
                return false;
            if (TaskedCruisersThisTick.Add(handle))
            {
                ManagedCruiserHandles.Add(handle);
                return true;
            }
            return false;
        }

        internal static void ReleaseAllManagedCruisers()
        {
            foreach (uint handle in ManagedCruiserHandles)
            {
                SafeExecution.TryInvoke("StabilityGuard.Release", delegate
                {
                    Vehicle veh = World.GetEntityByHandle<Vehicle>(new PoolHandle(handle));
                    if (SafeExecution.IsValidEntity(veh) && SafeExecution.IsValidEntity(veh.Driver) && !veh.Driver.IsPlayer)
                    {
                        NativeFunction.Natives.SET_DRIVE_TASK_MAX_CRUISE_SPEED(veh.Driver, 30f);
                        NativeFunction.Natives.SET_DRIVER_AGGRESSIVENESS(veh.Driver, 0.5f);
                    }
                });
            }

            foreach (uint handle in SpikeShieldedVehicles)
            {
                SafeExecution.TryInvoke("StabilityGuard.RestoreTires", delegate
                {
                    Vehicle veh = World.GetEntityByHandle<Vehicle>(new PoolHandle(handle));
                    if (SafeExecution.IsValidEntity(veh))
                    {
                        NativeSafe.SetTiresCanBurst(veh, true);
                    }
                });
            }

            ManagedCruiserHandles.Clear();
            SpikeShieldedVehicles.Clear();
            TaskedCruisersThisTick.Clear();
            // The ApexCommon budget is per plugin instance; discard on pursuit end.
            _sharedBudget = null;
            _checkedSharedBudget = false;
        }
    }
}
