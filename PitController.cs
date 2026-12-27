using System;
using System.Collections.Generic;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    // Provider adapter entry points; call only for explicit PIT requests, not generic backup.
    public static class PitRequestApi
    {
        public static bool RequestPit() { if (!ApexSuiteBus.IsPursuitActive || !Main.EnableSmartPits) return false; PitController.QueueRequest(false); return true; }
        public static bool IsPlayerCleared => PitController.PlayerCleared;
        public static bool RequestAiAssist() { if (!PitController.PlayerCleared) return false; PitController.QueueAssist(); return true; }
        public static void CancelPit() { PitController.QueueRequest(true); }
    }

    internal static class PitController
    {
        private static bool _manualPitCalled;
        private static bool _aiAssist;
        private static int _pendingAssist;
        private static uint _assignedUnit;
        internal static bool PlayerCleared { get; private set; }
        internal static void QueueAssist() { System.Threading.Interlocked.Exchange(ref _pendingAssist, 1); }
        internal static bool IsAssignedUnit(Vehicle vehicle) => ApexSuiteBus.PitAuthorized && SafeExecution.IsValidEntity(vehicle) && vehicle.Handle.Value == _assignedUnit;
        private static uint _requestVehicle;
        private static int _pendingRequest;
        internal static void QueueRequest(bool cancel) { System.Threading.Interlocked.Exchange(ref _pendingRequest, cancel ? -1 : 1); }
        private static float _eligiblePitSeconds;
        private static bool _executedShown;
        private static uint _pitCooldownUntil;
        private static uint _lastTickTime;

        private static bool _notifiedActive;
        private static bool _clearanceNotified;

        private static void NotifyActive(bool active)
        {
            if (_notifiedActive == active) return;
            _notifiedActive = active;
            _clearanceNotified = false;
            SafeExecution.TryInvoke("PitNotification", () => Game.DisplayNotification(active ? "~b~ApexTactics~s~: Smart PIT Active" : "~b~ApexTactics~s~: Smart PIT Deactivated"));
        }

        private const float MpsToMph = 2.23694f;

        internal static bool IsBoxedIn { get; private set; }
        internal static bool ManualPitActive => _manualPitCalled && ApexSuiteBus.PitAuthorized;

        internal static void OnPursuitStarted()
        {
            NotifyActive(false);
            _manualPitCalled = false;
            _aiAssist = false; PlayerCleared = false; _assignedUnit = 0;
            System.Threading.Interlocked.Exchange(ref _pendingAssist, 0);
            _requestVehicle = 0;
            _eligiblePitSeconds = 0f;
            _executedShown = false;
            _pitCooldownUntil = 0;
            _lastTickTime = Game.GameTime;
        }

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            uint now = Game.GameTime;
            float dt = _lastTickTime == 0 ? 0f : Math.Min(0.5f, (now - _lastTickTime) / 1000f);
            _lastTickTime = now;

            Vehicle suspectVeh = Main.SafeGetVehicle(suspect);
            if (!SafeExecution.IsValidEntity(suspectVeh))
            {
                Reset();
                return;
            }

            bool previouslyCleared = PlayerCleared;
            PlayerCleared = false; _assignedUnit = 0;
            ApexSuiteBus.PitAuthorized = false;
            if (_requestVehicle != 0 && _requestVehicle != suspectVeh.Handle.Value) { _manualPitCalled = false; _aiAssist = false; previouslyCleared = false; _eligiblePitSeconds = 0f; _executedShown = false; }
            int request = System.Threading.Interlocked.Exchange(ref _pendingRequest, 0);
            if (Main.EnablePitRequestHotkey && InputHelper.IsKeyComboJustPressed("PitClearance", Main.PitClearanceModifier, Main.PitClearanceKey)) request = _manualPitCalled ? -1 : 1;
            bool assistRequested = System.Threading.Interlocked.Exchange(ref _pendingAssist, 0) != 0;
            bool assistKey = Main.EnablePitRequestHotkey && InputHelper.IsKeyComboJustPressed("CallPitAssist", Main.CallPitAssistModifier, Main.CallPitAssistKey);
            if (assistKey && _aiAssist) _aiAssist = false;
            else if ((assistKey || assistRequested) && previouslyCleared && request == 0) _aiAssist = true;
            if (request != 0 && !TireAndEngineDynamics.IsPitDisabled(suspectVeh)) { _aiAssist = false; _manualPitCalled = request > 0 && Main.EnableSmartPits; _requestVehicle = _manualPitCalled ? suspectVeh.Handle.Value : 0; _eligiblePitSeconds = 0f; _executedShown = false; }
            bool disabled = TireAndEngineDynamics.IsPitDisabled(suspectVeh);
            if (disabled)
            {
                _manualPitCalled = false; _aiAssist = false;
            }
            NotifyActive(_manualPitCalled && Main.EnableSmartPits && !disabled);
            float speedMph = suspectVeh.Speed * MpsToMph;

            if (speedMph <= Main.StoppedSpeedThresholdMph + 2f)
            {
                IsBoxedIn = true;
                if (Main.EnableSmartPits && (_aiAssist || (disabled && _executedShown))) ExecuteBoxPin(pursuit, suspect, suspectVeh);
                else { IsBoxedIn = false; }
                return;
            }

            IsBoxedIn = false;

            if (!Main.EnableSmartPits)
            {
                ApexSuiteBus.PitAuthorized = false;
                return;
            }

            if (disabled)
            {
                _manualPitCalled = false;
                ApexSuiteBus.PitAuthorized = false;
                return;
            }

            if (!_manualPitCalled) return;
            List<Vehicle> cruisers = ConvoyFormationManager.GetSortedPursuitCruisers(pursuit, suspect);
            bool speedSafe = speedMph >= Main.MinPitSpeedMph && speedMph <= Main.MaxPitSpeedMph;
            bool conditionsSafe = speedSafe && !StabilityGuard.IsUnderFramePressure && !IntersectionIntelligence.IsNearKnownJunction(suspectVeh.Position, 35f);
            Vehicle playerVehicle = Main.SafeGetVehicle(Game.LocalPlayer.Character);
            if (conditionsSafe)
            {
                foreach (Ped p in WorldScanCache.GetNearbyPeds(suspectVeh.Position, 18f, true))
                    if (SafeExecution.IsValidEntity(p) && !p.IsInAnyVehicle(false) && !p.IsDead) { conditionsSafe = false; break; }
                foreach (Vehicle v in WorldScanCache.GetNearbyVehicles(suspectVeh.Position, 18f, true))
                    if (SafeExecution.IsValidEntity(v) && v.Handle.Value != suspectVeh.Handle.Value && (v != playerVehicle || _aiAssist) && !cruisers.Exists(c => SafeExecution.IsValidEntity(c) && c.Handle.Value == v.Handle.Value)) { conditionsSafe = false; break; }
            }
            speedSafe = conditionsSafe && now >= _pitCooldownUntil;
            if (speedSafe)
            {
                _eligiblePitSeconds += dt;
            }

            bool timerCleared = _eligiblePitSeconds >= Main.PitClearanceDelaySeconds;

            PlayerCleared = speedSafe && timerCleared && _manualPitCalled;
            Vehicle pitUnit = _aiAssist && PlayerCleared ? cruisers.Find(v => SafeExecution.IsValidEntity(v) && SafeExecution.IsValidEntity(v.Driver) && !v.Driver.IsDead && v.DistanceTo(suspectVeh) < 45f) : null;
            bool pitAllowed = PlayerCleared && SafeExecution.IsValidEntity(pitUnit);
            if (pitAllowed) _assignedUnit = pitUnit.Handle.Value;
            ApexSuiteBus.PitAuthorized = pitAllowed;

            if (PlayerCleared && !_clearanceNotified)
            {
                _clearanceNotified = true;
                SafeExecution.TryInvoke("PitNotification", () => Game.DisplayNotification("~b~ApexTactics~s~: Smart PIT Cleared"));
            }

            if (!pitAllowed || now < _pitCooldownUntil) return;

            if (!SafeExecution.IsValidEntity(pitUnit) || !SafeExecution.IsValidEntity(pitUnit.Driver)) return;

            float distToSuspect = pitUnit.DistanceTo(suspectVeh);
            if (_manualPitCalled && distToSuspect >= 7.2f && distToSuspect < 45f && StabilityGuard.TryClaimCruiserTaskSlot(pitUnit))
            {
                Vector3 quarterPanelPos = suspectVeh.GetOffsetPosition(new Vector3(1.65f, -2.1f, 0f));
                NativeFunction.Natives.TASK_VEHICLE_DRIVE_TO_COORD(
                    pitUnit.Driver,
                    pitUnit,
                    quarterPanelPos.X,
                    quarterPanelPos.Y,
                    quarterPanelPos.Z,
                    Math.Max(22f, suspectVeh.Speed + 9f),
                    0,
                    pitUnit.Model.Hash,
                    786468,
                    1.8f,
                    1.0f
                );
            }

            if (distToSuspect < 7.2f)
            {
                Vector3 relOffset = suspectVeh.GetPositionOffset(pitUnit.Position);
                if (relOffset.Y < -1.2f && Math.Abs(relOffset.X) > 1.0f)
                {
                    float spinDir = relOffset.X > 0 ? 1f : -1f;
                    float pitForceScale = LawVehicleRealism.PitForceMultiplier(pitUnit);
                    NativeFunction.Natives.APPLY_FORCE_TO_ENTITY(
                        suspectVeh,
                        1,
                        spinDir * 5.8f * pitForceScale,
                        -1.5f * pitForceScale,
                        0f,
                        0f,
                        -2.2f,
                        0f,
                        0,
                        true,
                        true,
                        true,
                        false,
                        true
                    );

                    TireAndEngineDynamics.RegisterPitImpact(suspectVeh);
                    _pitCooldownUntil = now + (uint)(Main.PitAttemptCooldownSeconds * 1000f);
                    ApexSuiteBus.PitAuthorized = false;
                    PlayerCleared = false; _aiAssist = false; _assignedUnit = 0;
                    _eligiblePitSeconds = 0f;
                    _executedShown = true;
                }
            }
        }

        private static void ExecuteBoxPin(LHandle pursuit, Ped suspect, Vehicle suspectVeh)
        {
            List<Vehicle> cruisers = ConvoyFormationManager.GetSortedPursuitCruisers(pursuit, suspect);
            if (cruisers.Count == 0) return;

            if (SafeExecution.IsValidEntity(cruisers[0]) && SafeExecution.IsValidEntity(cruisers[0].Driver) &&
                StabilityGuard.TryClaimCruiserTaskSlot(cruisers[0]))
            {
                Vector3 frontPinPos = suspectVeh.GetOffsetPosition(new Vector3(0f, 5.2f, 0f));
                NativeFunction.Natives.TASK_VEHICLE_DRIVE_TO_COORD(
                    cruisers[0].Driver,
                    cruisers[0],
                    frontPinPos.X,
                    frontPinPos.Y,
                    frontPinPos.Z,
                    12f,
                    0,
                    cruisers[0].Model.Hash,
                    786468,
                    1.5f,
                    1.0f
                );
            }

            if (cruisers.Count > 1 && SafeExecution.IsValidEntity(cruisers[1]) && SafeExecution.IsValidEntity(cruisers[1].Driver) &&
                StabilityGuard.TryClaimCruiserTaskSlot(cruisers[1]))
            {
                Vector3 rearPinPos = suspectVeh.GetOffsetPosition(new Vector3(-2.4f, -3.5f, 0f));
                NativeFunction.Natives.TASK_VEHICLE_DRIVE_TO_COORD(
                    cruisers[1].Driver,
                    cruisers[1],
                    rearPinPos.X,
                    rearPinPos.Y,
                    rearPinPos.Z,
                    10f,
                    0,
                    cruisers[1].Model.Hash,
                    786468,
                    1.5f,
                    1.0f
                );
            }
        }

        internal static void Reset()
        {
            NotifyActive(false);
            _manualPitCalled = false;
            _aiAssist = false; PlayerCleared = false; _assignedUnit = 0;
            System.Threading.Interlocked.Exchange(ref _pendingAssist, 0);
            _requestVehicle = 0;
            _eligiblePitSeconds = 0f;
            _executedShown = false;
            _pitCooldownUntil = 0;
            _lastTickTime = 0;
            System.Threading.Interlocked.Exchange(ref _pendingRequest, 0);
            ApexSuiteBus.PitAuthorized = false;
            IsBoxedIn = false;
        }
    }
}
