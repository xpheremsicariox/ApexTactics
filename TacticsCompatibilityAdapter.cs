using System;
using System.Reflection;
using Rage;

namespace ApexTactics
{
    // Conservative session policy, not a claim of provider entity ownership.
    // No third-party method calls, disk scans, or direct siren changes.
    internal static class ProviderCompatibilityPolicy
    {
        private static bool _probed, _blr, _pr;
        private static uint _lastProbe;
        internal static bool DeferBackupStaging => Main.RespectProviderBackupStaging && (_blr || _pr);
        internal static bool DeferTrafficYield => Main.RespectProviderTrafficControl && (_blr || _pr);
        internal static bool DeferAirSupport => Main.RespectBlrAirSupport && _blr;

        internal static void Refresh()
        {
            uint now = Game.GameTime;
            if (_probed && unchecked(now - _lastProbe) < 4000) return;
            _lastProbe = now;
            try
            {
                bool blr = false, pr = false;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = assembly.GetName().Name;
                    if (string.Equals(name, "BlueLineRealism", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "BlueLine_Realism", StringComparison.OrdinalIgnoreCase)) blr = true;
                    if (string.Equals(name, "PolicingRedefined", StringComparison.OrdinalIgnoreCase)) pr = true;
                }
                bool changed = !_probed || blr != _blr || pr != _pr;
                _blr = blr;
                _pr = pr;
                _probed = true;
                if (changed)
                    Game.LogTrivial("[ApexTactics] Provider compatibility: BLR=" + _blr + ", PR=" + _pr +
                        "; defer staging=" + DeferBackupStaging + ", traffic=" + DeferTrafficYield +
                        ", air=" + DeferAirSupport);
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception ex)
            {
                // Preserve the last known state on transient inspection failures.
                _probed = true;
                Game.LogTrivial("[ApexTactics] Provider probe warning: " + ex.GetType().Name);
            }
        }

        internal static void Reset()
        {
            _probed = _blr = _pr = false;
            _lastProbe = 0;
        }
    }
}
