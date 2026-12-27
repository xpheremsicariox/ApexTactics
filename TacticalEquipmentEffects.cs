using System;
using ApexCommon;
using Rage;
using Rage.Native;

namespace ApexTactics
{
    // Local GTA V particle effects only. No projectile, damage, AI task,
    // visibility modifier, camera flash or global screen effect.
    internal static class TacticalEquipmentEffects
    {
        private const string Asset = "core";
        private static bool _requested;
        private static uint _requestedAt;
        private static bool _failed;

        internal static bool Prepare()
        {
            if (_failed) return false;
            try
            {
                if (NativeFunction.Natives.HAS_NAMED_PTFX_ASSET_LOADED<bool>(Asset)) return true;
                uint now = Game.GameTime;
                if (!_requested)
                {
                    NativeFunction.Natives.REQUEST_NAMED_PTFX_ASSET(Asset);
                    _requested = true;
                    _requestedAt = now;
                }
                else if (unchecked(now - _requestedAt) >= 5000u)
                {
                    _failed = true;
                    Game.LogTrivial("[ApexTactics] Tactical particle asset unavailable.");
                }
                return false;
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception ex)
            {
                _failed = true;
                Game.LogTrivial("[ApexTactics] Tactical effect preparation: " + ex.GetType().Name);
                return false;
            }
        }

        internal static bool Play(Vector3 position, TacticalEquipment equipment)
        {
            if (_failed || StabilityGuard.IsUnderFramePressure) return false;
            try
            {
                // A subdued local cue instead of a bright full-screen flash.
                string effect = equipment == TacticalEquipment.Smoke ? "exp_grd_smoke" : "ent_sht_steam";
                NativeFunction.Natives.USE_PARTICLE_FX_ASSET(Asset);
                return NativeFunction.Natives.START_PARTICLE_FX_NON_LOOPED_AT_COORD<bool>(
                    effect, position.X, position.Y, position.Z, 0f, 0f, 0f,
                    0.7f, false, false, false);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception ex)
            {
                _failed = true;
                Game.LogTrivial("[ApexTactics] Tactical effect playback: " + ex.GetType().Name);
                return false;
            }
        }

        internal static void Reset()
        {
            // One-shot particles expire in the game engine. Do not unload the
            // shared core dictionary or remove other plugins' particles.
            _requested = _failed = false;
            _requestedAt = 0;
        }
    }
}
