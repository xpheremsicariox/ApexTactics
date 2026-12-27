using System;
using ApexCommon;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class TireAndEngineDynamics
    {
        private static uint _stingerHash1;
        private static uint _stingerHash2;

        private static uint _trackedVehicleHandle;
        private static uint _spikeHitStartTime;
        private static int _burstWheelIndex;
        private static bool _rimsShredded;
        private static uint _empHitStartTime;
        private static uint _lastSputterSparkTime;
        private static bool _empStallFinalized;
        private static int _pitImpactCount;
        private static bool _pitDisabled;
        private static uint _lastTickTime;

        private static readonly int[] WheelIndices = new[] { 0, 1, 4, 5, 2, 3 };

        internal static void RegisterSpikeHit(Vehicle veh, int initialWheel = 0)
        {
            if (!SafeExecution.IsValidEntity(veh)) return;
            EnsureTracked(veh);
            if (_spikeHitStartTime == 0)
            {
                _spikeHitStartTime = Game.GameTime;
                _burstWheelIndex = 0;
                _rimsShredded = false;

                for (int i = 0; i < WheelIndices.Length; i++)
                {
                    int w = WheelIndices[i];
                    if (w != initialWheel && NativeFunction.Natives.IS_VEHICLE_TYRE_BURST<bool>(veh, w, false))
                    {
                        NativeFunction.Natives.SET_VEHICLE_TYRE_FIXED(veh, w);
                    }
                }

                NativeFunction.Natives.SET_VEHICLE_TYRE_BURST(veh, initialWheel, false, 450f);
                NotificationHelper.DisplayStatus("Apex Tactics", "~r~SUSPECT HIT SPIKES — TIRES DEFLATING");
            }
        }

        internal static void RegisterEmpHit(Vehicle veh)
        {
            if (!SafeExecution.IsValidEntity(veh)) return;
            EnsureTracked(veh);
            _empHitStartTime = Game.GameTime;
            _lastSputterSparkTime = 0;
            _empStallFinalized = false;

            if (Main.EnableEmpEffects)
            {
                NativeFunction.Natives.REQUEST_NAMED_PTFX_ASSET("core");
            }
        }

        internal static void RegisterPitImpact(Vehicle veh)
        {
            if (!SafeExecution.IsValidEntity(veh)) return;
            EnsureTracked(veh);
            if (!Main.EnableRealisticDegradation || _pitDisabled) return;
            _pitImpactCount = Math.Min(100, _pitImpactCount + 1);
            if (Main.EnablePitProgressiveEngineDamage && veh.EngineHealth > 0f)
            {
                // One bounded reduction per registered maneuver, never repair or force a fire.
                float wear = Math.Min(180f, 100f + (_pitImpactCount - 1) * 20f);
                veh.EngineHealth = Math.Max(0f, veh.EngineHealth - wear);
            }
        }

        internal static bool IsPitDisabled(Vehicle veh)
        {
            return Main.EnableRealisticDegradation && Main.EnablePitVehicleDisable &&
                SafeExecution.IsValidEntity(veh) && _trackedVehicleHandle == veh.Handle.Value && _pitDisabled;
        }

        internal static void Update(Ped suspect)
        {
            if (!Main.EnableRealisticDegradation) return;

            Vehicle veh = Main.SafeGetVehicle(suspect);
            if (!SafeExecution.IsValidEntity(veh)) return;

            EnsureTracked(veh);
            uint now = Game.GameTime;

            // Render smooth per-frame blue electrical hood flash before 140ms physics throttle
            if (_empHitStartTime > 0 && Main.EnableEmpEffects)
            {
                RenderPerFrameEmpFlash(veh, now);
            }

            if (now - _lastTickTime < 140) return;
            _lastTickTime = now;

            if (_spikeHitStartTime == 0 && Main.AdoptExternalSpikes)
            {
                CheckForExternalSpikeContact(veh);
            }

            if (_spikeHitStartTime > 0)
            {
                float elapsed = (now - _spikeHitStartTime) / 1000f;
                float stepInterval = Math.Max(0.5f, Main.SpikeDegradeDurationSeconds / 4f);
                int targetStage = Math.Min(WheelIndices.Length - 1, (int)(elapsed / stepInterval));

                while (_burstWheelIndex <= targetStage)
                {
                    int wheelId = WheelIndices[_burstWheelIndex];
                    NativeFunction.Natives.SET_VEHICLE_TYRE_BURST(veh, wheelId, false, 550f);
                    _burstWheelIndex++;
                }

                for (int i = _burstWheelIndex; i < WheelIndices.Length; i++)
                {
                    int w = WheelIndices[i];
                    if (NativeFunction.Natives.IS_VEHICLE_TYRE_BURST<bool>(veh, w, false))
                    {
                        NativeFunction.Natives.SET_VEHICLE_TYRE_FIXED(veh, w);
                    }
                }

                float pullBias = Math.Min(0.42f, elapsed * 0.055f);
                NativeFunction.Natives.SET_VEHICLE_STEER_BIAS(veh, pullBias);
                NativeFunction.Natives.SET_VEHICLE_REDUCE_GRIP(veh, elapsed > 2.0f);

                float dragPenalty = Math.Min(45f, elapsed * 5.0f);
                NativeFunction.Natives.MODIFY_VEHICLE_TOP_SPEED(veh, -dragPenalty);

                if (!_rimsShredded && elapsed >= Main.SpikeDegradeDurationSeconds * 1.45f && veh.Speed > 8f)
                {
                    _rimsShredded = true;
                    foreach (int wheelId in WheelIndices)
                    {
                        NativeFunction.Natives.SET_VEHICLE_TYRE_BURST(veh, wheelId, true, 900f);
                    }
                }
            }

            if (_pitImpactCount > 0)
            {
                float powerPenalty = Math.Min(65f, _pitImpactCount * 18f);
                NativeFunction.Natives.MODIFY_VEHICLE_TOP_SPEED(veh, -powerPenalty);
                if (Main.EnablePitVehicleDisable && _empHitStartTime == 0 &&
                    _pitImpactCount >= Main.PitDisableMinimumImpacts &&
                    veh.EngineHealth <= Main.PitDisableEngineHealthThreshold)
                {
                    NativeFunction.Natives.SET_VEHICLE_ENGINE_ON(veh, false, true, true);
                    NativeFunction.Natives.SET_VEHICLE_UNDRIVEABLE(veh, true);
                    if (!_pitDisabled)
                    {
                        _pitDisabled = true;
                        Game.LogTrivial("[ApexTactics] PIT vehicle disabled — engine failure.");
                    }
                }
            }

            if (_empHitStartTime > 0)
            {
                float empElapsed = (now - _empHitStartTime) / 1000f;
                float ratio = Math.Min(1f, empElapsed / Math.Max(1f, Main.EmpStallDurationSeconds));

                NativeFunction.Natives.MODIFY_VEHICLE_TOP_SPEED(veh, -85f * ratio);

                // Forced headlight & indicator flickering as vehicle electronics short out
                if (Main.EnableEmpEffects && ratio >= 0.25f && ratio < 1f)
                {
                    bool lightsOn = ((now / 140) % 2) == 0;
                    bool highBeam = ((now / 280) % 3) == 0;
                    NativeFunction.Natives.SET_VEHICLE_LIGHTS(veh, lightsOn ? 2 : 1);
                    NativeFunction.Natives.SET_VEHICLE_FULLBEAM(veh, lightsOn && highBeam);
                    NativeFunction.Natives.SET_VEHICLE_INDICATOR_LIGHTS(veh, 0, lightsOn);
                    NativeFunction.Natives.SET_VEHICLE_INDICATOR_LIGHTS(veh, 1, !lightsOn);

                    // Secondary hood spark pop mid-sputter
                    if (now - _lastSputterSparkTime > 1600 && NativeFunction.Natives.HAS_NAMED_PTFX_ASSET_LOADED<bool>("core"))
                    {
                        _lastSputterSparkTime = now;
                        Vector3 hoodPos = veh.GetOffsetPosition(new Vector3(0f, 1.55f, 0.32f));
                        NativeFunction.Natives.USE_PARTICLE_FX_ASSET("core");
                        NativeFunction.Natives.START_PARTICLE_FX_NON_LOOPED_AT_COORD(
                            "ent_sht_electrical_box",
                            hoodPos.X,
                            hoodPos.Y,
                            hoodPos.Z,
                            0f,
                            0f,
                            veh.Heading,
                            0.95f,
                            false,
                            false,
                            false
                        );
                    }
                }

                if (ratio >= 0.45f && ratio < 1f)
                {
                    bool sputterOn = ((now / 250) % 2) == 0;
                    NativeFunction.Natives.SET_VEHICLE_ENGINE_ON(veh, sputterOn, true, true);
                }
                else if (ratio >= 1f)
                {
                    veh.EngineHealth = 120f;
                    NativeFunction.Natives.SET_VEHICLE_ENGINE_ON(veh, false, true, true);
                    NativeFunction.Natives.SET_VEHICLE_UNDRIVEABLE(veh, true);

                    if (Main.EnableEmpEffects && !_empStallFinalized)
                    {
                        _empStallFinalized = true;
                        // Kill headlights completely once electronics die, leave hazard blinkers on
                        NativeFunction.Natives.SET_VEHICLE_FULLBEAM(veh, false);
                        NativeFunction.Natives.SET_VEHICLE_LIGHTS(veh, 1);
                        NativeFunction.Natives.SET_VEHICLE_INDICATOR_LIGHTS(veh, 0, true);
                        NativeFunction.Natives.SET_VEHICLE_INDICATOR_LIGHTS(veh, 1, true);
                    }
                }
            }
        }

        private static void RenderPerFrameEmpFlash(Vehicle veh, uint now)
        {
            uint elapsedMs = now - _empHitStartTime;

            // Initial 800ms high-voltage blue electrical arc flash on the suspect's hood
            if (elapsedMs <= 800)
            {
                // Rapid electric arc strobe modulation
                bool brightArc = ((now / 45) % 2) == 0;
                float fade = 1f - (elapsedMs / 800f);
                float intensity = (brightArc ? 14.0f : 5.5f) * fade;
                float range = 9.5f * fade + 3.0f;

                Vector3 hoodPos = veh.GetOffsetPosition(new Vector3(0f, 1.55f, 0.48f));
                NativeFunction.Natives.DRAW_LIGHT_WITH_RANGE(
                    hoodPos.X,
                    hoodPos.Y,
                    hoodPos.Z,
                    45,
                    170,
                    255,
                    range,
                    intensity
                );

                // Fire initial spark burst on the exact frame "core" finishes streaming if it wasn't loaded on frame 0
                if (_lastSputterSparkTime == 0 && NativeFunction.Natives.HAS_NAMED_PTFX_ASSET_LOADED<bool>("core"))
                {
                    _lastSputterSparkTime = now;
                    NativeFunction.Natives.USE_PARTICLE_FX_ASSET("core");
                    NativeFunction.Natives.START_PARTICLE_FX_NON_LOOPED_AT_COORD(
                        "ent_sht_electrical_box",
                        hoodPos.X,
                        hoodPos.Y,
                        hoodPos.Z - 0.12f,
                        0f,
                        0f,
                        veh.Heading,
                        1.45f,
                        false,
                        false,
                        false
                    );
                }
            }
            else if (!_empStallFinalized && (now - _lastSputterSparkTime) <= 180)
            {
                // Brief smaller blue arc flash synced with secondary sputter sparks
                Vector3 hoodPos = veh.GetOffsetPosition(new Vector3(0f, 1.55f, 0.42f));
                NativeFunction.Natives.DRAW_LIGHT_WITH_RANGE(
                    hoodPos.X,
                    hoodPos.Y,
                    hoodPos.Z,
                    55,
                    180,
                    255,
                    5.5f,
                    6.5f
                );
            }
        }

        private static void CheckForExternalSpikeContact(Vehicle veh)
        {
            for (int i = 0; i < WheelIndices.Length; i++)
            {
                int w = WheelIndices[i];
                if (NativeFunction.Natives.IS_VEHICLE_TYRE_BURST<bool>(veh, w, false))
                {
                    RegisterSpikeHit(veh, w);
                    return;
                }
            }

            if (StabilityGuard.IsUnderFramePressure) return;

            Rage.Object[] nearbyProps = WorldScanCache.GetNearbyObjects(veh.Position, 8.5f);
            if (nearbyProps == null) return;

            foreach (Rage.Object prop in nearbyProps)
            {
                if (!SafeExecution.IsValidEntity(prop)) continue;
                uint modelHash = prop.Model.Hash;
                if (_stingerHash1 == 0)
                {
                    _stingerHash1 = Game.GetHashKey("p_ld_stinger_s");
                    _stingerHash2 = Game.GetHashKey("prop_mp_spike_01");
                }
                if (modelHash == _stingerHash1 || modelHash == _stingerHash2)
                {
                    if (veh.DistanceTo(prop) <= 3.6f)
                    {
                        RegisterSpikeHit(veh, 0);
                        return;
                    }
                }
            }
        }

        private static void EnsureTracked(Vehicle veh)
        {
            if (_trackedVehicleHandle != veh.Handle.Value)
            {
                _trackedVehicleHandle = veh.Handle.Value;
                _spikeHitStartTime = 0;
                _burstWheelIndex = 0;
                _rimsShredded = false;
                _empHitStartTime = 0;
                _lastSputterSparkTime = 0;
                _empStallFinalized = false;
                _pitImpactCount = 0;
                _pitDisabled = false;
            }
        }

        internal static void Reset()
        {
            _trackedVehicleHandle = 0;
            _spikeHitStartTime = 0;
            _burstWheelIndex = 0;
            _rimsShredded = false;
            _empHitStartTime = 0;
            _lastSputterSparkTime = 0;
            _empStallFinalized = false;
            _pitImpactCount = 0;
            _pitDisabled = false;
        }
    }
}
