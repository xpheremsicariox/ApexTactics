using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    internal static class AirSupportController
    {
        private static bool _manualSpotlightOverride;
        private static bool _spotlightEnabled = true;
        private static uint _lastOrbitPulse;
        private static uint _lastHeliScanTime;
        private static uint _cachedHeliHandle;
        private static uint _lastCalloutTime;
        private static bool _reportedFootBailout;

        internal static void Update(LHandle pursuit, Ped suspect)
        {
            if (!Main.EnableAirSupport) return;

            if (InputHelper.IsKeyComboJustPressed("ToggleAirSpotlight", Main.ToggleAirSpotlightModifier, Main.ToggleAirSpotlightKey))
            {
                _manualSpotlightOverride = true;
                _spotlightEnabled = !_spotlightEnabled;
                NotificationHelper.DisplayStatus("Air-1", _spotlightEnabled ? "~g~SEARCHLIGHT LOCKED" : "~y~SEARCHLIGHT OFF");
            }

            Vehicle heli = FindActiveAirUnit(pursuit, suspect);
            if (!SafeExecution.IsValidEntity(heli) || !SafeExecution.IsValidEntity(heli.Driver)) return;

            int hour = NativeFunction.Natives.GET_CLOCK_HOURS<int>();
            bool isNight = hour >= 19 || hour <= 6;
            bool shouldIlluminate = _manualSpotlightOverride
                ? _spotlightEnabled
                : (Main.AlwaysOnSpotlight || (Main.ForceNightSpotlight && isNight));

            Vector3 targetPos = suspect.Position + (suspect.Velocity * 0.15f);

            if (shouldIlluminate)
            {
                NativeFunction.Natives.SET_VEHICLE_SEARCHLIGHT(heli, true, true);
                Vector3 dir = targetPos - heli.Position;
                if (dir.Length() > 1f)
                {
                    dir.Normalize();
                    // Uses RPH-verified 14-arg DRAW_SPOT_LIGHT (never throws MissingMethod/InvalidOperation at night)
                    NativeFunction.Natives.DRAW_SPOT_LIGHT(
                        heli.Position.X,
                        heli.Position.Y,
                        heli.Position.Z - 1.5f,
                        dir.X,
                        dir.Y,
                        dir.Z,
                        255,
                        250,
                        235,
                        185.0f,
                        5.2f,
                        1.2f,
                        14.5f,
                        1.0f
                    );
                }
            }
            else
            {
                NativeFunction.Natives.SET_VEHICLE_SEARCHLIGHT(heli, false, false);
            }

            uint orbitInterval = (uint)(1200 * StabilityGuard.PressureScaleMultiplier);
            if (Game.GameTime - _lastOrbitPulse > orbitInterval)
            {
                _lastOrbitPulse = Game.GameTime;
                NativeFunction.Natives.TASK_HELI_MISSION(
                    heli.Driver,
                    heli,
                    0,
                    suspect,
                    0f,
                    0f,
                    0f,
                    9,
                    45.0f,
                    45.0f,
                    -1.0f,
                    (int)Main.OrbitAltitudeMeters,
                    40,
                    -1.0f,
                    0
                );
            }

            if (!suspect.IsInAnyVehicle(false) && !_reportedFootBailout && Game.GameTime - _lastCalloutTime > 8000)
            {
                _reportedFootBailout = true;
                _lastCalloutTime = Game.GameTime;
                string street = World.GetStreetName(suspect.Position);
                NotificationHelper.DisplayStatus("Air-1", $"~b~Suspect on foot near {street} — spotlight locked");
            }
            else if (suspect.IsInAnyVehicle(false))
            {
                _reportedFootBailout = false;
            }
        }

        private static Vehicle FindActiveAirUnit(LHandle pursuit, Ped suspect)
        {
            Ped[] cops = Functions.GetPursuitCops(pursuit);
            if (cops != null)
            {
                foreach (Ped cop in cops)
                {
                    if (!SafeExecution.IsValidEntity(cop) || cop.IsPlayer) continue;
                    Vehicle v = Main.SafeGetVehicle(cop);
                    if (SafeExecution.IsValidEntity(v) && v.Model.IsHelicopter)
                    {
                        _cachedHeliHandle = v.Handle.Value;
                        return v;
                    }
                }
            }

            if (_cachedHeliHandle != 0)
            {
                try
                {
                    Vehicle cached = World.GetEntityByHandle<Vehicle>(new PoolHandle(_cachedHeliHandle));
                    if (SafeExecution.IsValidEntity(cached) && cached.Model.IsHelicopter && cached.DistanceTo(suspect) <= 320f)
                    {
                        return cached;
                    }
                }
                catch { }
                _cachedHeliHandle = 0;
            }

            uint now = Game.GameTime;
            if (StabilityGuard.IsUnderFramePressure || (now - _lastHeliScanTime) < 2000) return null;
            _lastHeliScanTime = now;

            Vehicle[] nearby = World.GetEntities(suspect.Position, 260f, GetEntitiesFlags.ConsiderAllVehicles) as Vehicle[];
            if (nearby != null)
            {
                foreach (Vehicle v in nearby)
                {
                    if (SafeExecution.IsValidEntity(v) && v.Model.IsHelicopter && (v.HasSiren || v.Model.Name.ToLowerInvariant().Contains("polmav")))
                    {
                        _cachedHeliHandle = v.Handle.Value;
                        return v;
                    }
                }
            }

            return null;
        }

        internal static void Reset()
        {
            _manualSpotlightOverride = false;
            _spotlightEnabled = true;
            _cachedHeliHandle = 0;
            _lastHeliScanTime = 0;
            _reportedFootBailout = false;
        }
    }
}
