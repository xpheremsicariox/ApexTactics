using System;
using System.Collections.Generic;
using System.Linq;
using ApexCommon;
using Rage;
using System.Reflection;
using LSPD_First_Response.Mod.API;

namespace ApexTactics
{
    public enum TacticalBackupProvider { Lspdfr, PolicingRedefined }
    public enum TacticalEquipment { Smoke, Flashbang }
    [Flags]
    public enum TacticalEquipmentSupport { None = 0, Smoke = 1, Flashbang = 2, All = Smoke | Flashbang }

    // Provider integrations must call on the game fiber, with explicit authority
    // over the specialist. This foundation never changes AI tasks or spawns units.
    public static class TacticalResponseApi
    {
        // Preference is informational, not an ownership claim.
        public static TacticalBackupProvider PreferredProvider => TacticalResponseController.PreferredProvider;

        // Read-only diagnostic; not proof of provider ownership.
        public static int ObservedSpecialistCount => TacticalResponseController.ObservedSpecialistCount;

        public static bool RegisterSpecialist(Ped officer, TacticalBackupProvider provider)
        {
            return TacticalResponseController.Register(officer, provider, TacticalEquipmentSupport.None);
        }

        // The integrating provider explicitly declares supported simulated equipment.
        public static bool RegisterSpecialist(Ped officer, TacticalBackupProvider provider, TacticalEquipmentSupport support)
        {
            return TacticalResponseController.Register(officer, provider, support);
        }

        public static bool TryGetEquipmentInventory(Ped officer, out int smoke, out int flashbang)
        {
            return TacticalResponseController.TryGetInventory(officer, out smoke, out flashbang);
        }

        public static bool TryReserveEquipment(Ped officer, TacticalEquipment equipment)
        {
            return TacticalResponseController.Reserve(officer, equipment);
        }

        // Cosmetic playback only, from an explicitly registered specialist.
        public static bool TryPlayEquipmentEffect(Ped officer, TacticalEquipment equipment)
        {
            return TacticalResponseController.PlayEffect(officer, equipment);
        }

        // Provider event callback for cosmetic playback; never issues AI tasks.
        public static bool TryPlayNextCosmeticEffect(Ped officer)
        {
            return TacticalResponseController.PlayNextCosmeticEffect(officer);
        }

        public static void ReleaseSpecialist(Ped officer)
        {
            TacticalResponseController.Release(officer);
        }
    }

    internal static class TacticalResponseController
    {
        private sealed class Unit
        {
            internal Ped Officer;
            internal TacticalBackupProvider Provider;
            internal int Smoke, Flashbang;
            internal bool Released;
            internal TacticalEquipmentSupport Support;
        }

        private static readonly Dictionary<uint, Unit> Units = new Dictionary<uint, Unit>();
        private static uint _lastReservation;
        private static bool _hasReservation;
        private static uint _lastCleanup;
        private static bool _providerProbeValid, _prLoaded, _blrLoaded;
        private static uint _lastProbe;
        private static LHandle _registeredPursuit;
        private static readonly HashSet<uint> ObservedSpecialists = new HashSet<uint>();
        private static uint _lastDiscovery;
        private static bool _hasDiscovery;

        // Observation is intentionally separate from authorization and inventory.
        internal static int ObservedSpecialistCount => ObservedSpecialists.Count;

        private static void Discover(LHandle pursuit)
        {
            ObservedSpecialists.Clear();
            Ped[] officers = Functions.GetPursuitCops(pursuit);
            if (officers == null) return;
            int inspected = 0;
            foreach (Ped officer in officers)
            {
                if (++inspected > 64 || ObservedSpecialists.Count >= 16) break;
                if (!Eligible(officer) || !IsKnownSpecialist(officer)) continue;
                ObservedSpecialists.Add(officer.Handle.Value);
            }
        }

        internal static TacticalBackupProvider PreferredProvider =>
            _prLoaded ? TacticalBackupProvider.PolicingRedefined : TacticalBackupProvider.Lspdfr;

        private static bool RefreshProviders()
        {
            uint now = Game.GameTime;
            if (_providerProbeValid && unchecked(now - _lastProbe) < 4000u) return true;
            try
            {
                bool pr = false, blr = false;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    string name = assembly.GetName().Name;
                    pr |= string.Equals(name, "PolicingRedefined", StringComparison.OrdinalIgnoreCase);
                    blr |= string.Equals(name, "BlueLineRealism", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(name, "BlueLine_Realism", StringComparison.OrdinalIgnoreCase);
                }
                bool changed = !_providerProbeValid || pr != _prLoaded || blr != _blrLoaded;
                _prLoaded = pr; _blrLoaded = blr;
                _lastProbe = now; _providerProbeValid = true;
                if (changed) Game.LogTrivial("[ApexTactics] Tactical provider preference: " + PreferredProvider + "; BLR=" + blr);
                return true;
            }
            catch (System.Threading.ThreadAbortException) { throw; }
            catch (Exception) { _providerProbeValid = false; return false; }
        }

        private static bool ProviderAllowed(TacticalBackupProvider provider)
        {
            if (!RefreshProviders()) return false;
            // Never silently fall back from an installed provider to native ownership.
            return provider == PreferredProvider;
        }

        private static bool IsCurrentPursuitOfficer(Ped officer)
        {
            if (!Eligible(officer)) return false;
            LHandle pursuit = Functions.GetActivePursuit();
            if (pursuit == null || !Functions.IsPursuitStillRunning(pursuit)) return false;
            if (_registeredPursuit != null && !Equals(_registeredPursuit, pursuit)) return false;
            Ped[] cops = Functions.GetPursuitCops(pursuit);
            if (cops == null) return false;
            foreach (Ped cop in cops)
                if (SafeExecution.IsValidEntity(cop) && cop.Handle.Value == officer.Handle.Value) return true;
            return false;
        }

        private static bool IsKnownSpecialist(Ped officer)
        {
            // Model names are conservative; custom EUP models require an explicit allowlist.
            foreach (string item in Main.TacticalSpecialistModels.Split(','))
            {
                string model = item.Trim();
                if (model.Length != 0 && officer.Model.Hash == Game.GetHashKey(model)) return true;
            }
            return false;
        }

        private static bool Eligible(Ped officer)
        {
            return SafeExecution.IsValidEntity(officer) && !officer.IsPlayer && !officer.IsDead;
        }

        internal static bool Register(Ped officer, TacticalBackupProvider provider, TacticalEquipmentSupport support)
        {
            if (!Main.EnableTacticalResponse || !ApexSuiteBus.IsPursuitActive ||
                !Eligible(officer) || !Enum.IsDefined(typeof(TacticalBackupProvider), provider) ||
                !ProviderAllowed(provider) || !IsCurrentPursuitOfficer(officer) || !IsKnownSpecialist(officer) ||
                (support & ~TacticalEquipmentSupport.All) != TacticalEquipmentSupport.None) return false;
            uint handle = officer.Handle.Value;
            Unit existing;
            if (Units.TryGetValue(handle, out existing))
                return !existing.Released && existing.Officer == officer && existing.Provider == provider && existing.Support == support;
            // Retain released registrations for the pursuit without counting them against the active cap.
            if (Units.Values.Count(registeredUnit => !registeredUnit.Released && Eligible(registeredUnit.Officer)) >= 16) return false;
            _registeredPursuit = Functions.GetActivePursuit();
            var unit = new Unit { Officer = officer, Provider = provider,
                Support = support,
                Smoke = (support & TacticalEquipmentSupport.Smoke) != 0 ? Main.TacticalSmokeBudget : 0,
                Flashbang = (support & TacticalEquipmentSupport.Flashbang) != 0 ? Main.TacticalFlashbangBudget : 0 };
            Units.Add(handle, unit);
            if (Main.EnableTacticalVisualEffects && !StabilityGuard.IsUnderFramePressure &&
                ((Main.EnableTacticalSmoke && unit.Smoke > 0) ||
                 (Main.EnableTacticalFlashbang && unit.Flashbang > 0)))
                TacticalEquipmentEffects.Prepare();
            return true;
        }

        internal static bool TryGetInventory(Ped officer, out int smoke, out int flashbang)
        {
            smoke = flashbang = 0;
            Unit unit;
            if (!Main.EnableTacticalResponse || !ApexSuiteBus.IsPursuitActive ||
                !Eligible(officer) || !Units.TryGetValue(officer.Handle.Value, out unit) ||
                unit.Released || unit.Officer != officer || !ProviderAllowed(unit.Provider) ||
                !IsCurrentPursuitOfficer(officer)) return false;
            smoke = Main.EnableTacticalSmoke ? unit.Smoke : 0;
            flashbang = Main.EnableTacticalFlashbang ? unit.Flashbang : 0;
            return true;
        }

        // Reservation only: no weapon grants, projectile, explosion or effects.
        // A future provider-authorized simulation backend must consume this permit.
        internal static bool Reserve(Ped officer, TacticalEquipment equipment)
        {
            if (!Main.EnableTacticalResponse || !ApexSuiteBus.IsPursuitActive ||
                StabilityGuard.IsUnderFramePressure || !Eligible(officer) ||
                officer.IsInAnyVehicle(false)) return false;
            Unit unit;
            if (!Units.TryGetValue(officer.Handle.Value, out unit) || unit.Officer != officer || unit.Released ||
                !ProviderAllowed(unit.Provider) || !IsCurrentPursuitOfficer(officer)) return false;
            uint now = Game.GameTime;
            if (_hasReservation && unchecked(now - _lastReservation) < Main.TacticalEquipmentCooldownMs) return false;
            switch (equipment)
            {
                case TacticalEquipment.Smoke:
                    if (!Main.EnableTacticalSmoke || unit.Smoke <= 0) return false;
                    unit.Smoke--;
                    break;
                case TacticalEquipment.Flashbang:
                    if (!Main.EnableTacticalFlashbang || unit.Flashbang <= 0) return false;
                    unit.Flashbang--;
                    break;
                default: return false;
            }
            _lastReservation = now;
            _hasReservation = true;
            return true;
        }

        internal static bool PlayEffect(Ped officer, TacticalEquipment equipment)
        {
            if (!Main.EnableTacticalVisualEffects || !Main.EnableTacticalResponse ||
                !Eligible(officer) || StabilityGuard.IsUnderFramePressure) return false;
            if (equipment != TacticalEquipment.Smoke && equipment != TacticalEquipment.Flashbang) return false;
            int smoke, flashbang;
            if (!TryGetInventory(officer, out smoke, out flashbang) || officer.IsInAnyVehicle(false)) return false;
            if (equipment == TacticalEquipment.Smoke ? smoke <= 0 : flashbang <= 0) return false;
            if (_hasReservation && unchecked(Game.GameTime - _lastReservation) < Main.TacticalEquipmentCooldownMs) return false;
            if (!TacticalEquipmentEffects.Prepare()) return false;
            if (!Reserve(officer, equipment)) return false;
            // Failed playback still consumes the reservation to avoid retry spam.
            return TacticalEquipmentEffects.Play(officer.Position, equipment);
        }

        internal static bool PlayNextCosmeticEffect(Ped officer)
        {
            if (!Main.EnableTacticalAutoCosmetics || !Main.EnableTacticalVisualEffects) return false;
            int smoke, flashbang;
            if (!TryGetInventory(officer, out smoke, out flashbang)) return false;
            if (smoke <= 0 && flashbang <= 0) return false;
            // Cosmetic variety only: alternate by remaining inventory, not combat conditions.
            TacticalEquipment next = smoke > 0 && smoke >= flashbang ? TacticalEquipment.Smoke : TacticalEquipment.Flashbang;
            return PlayEffect(officer, next);
        }

        internal static void Release(Ped officer)
        {
            // Keep the consumed budget until pursuit cleanup. Re-registration
            // must not replenish supplies or permit a second provider to claim it.
            if (ReferenceEquals(officer, null)) return;
            foreach (Unit unit in Units.Values)
                if (unit.Officer == officer) { unit.Released = true; unit.Smoke = 0; unit.Flashbang = 0; }
        }

        internal static void Update()
        {
            if (!Main.EnableTacticalResponse || !ApexSuiteBus.IsPursuitActive) { Reset(); return; }
            LHandle pursuit = Functions.GetActivePursuit();
            if (pursuit == null || !Functions.IsPursuitStillRunning(pursuit) ||
                (_registeredPursuit != null && !Equals(_registeredPursuit, pursuit))) { Reset(); return; }
            RefreshProviders();
            uint now = Game.GameTime;
            if (Main.EnableTacticalDiscovery && !StabilityGuard.IsUnderFramePressure &&
                (!_hasDiscovery || unchecked(now - _lastDiscovery) >= 2000u))
            {
                _lastDiscovery = now;
                _hasDiscovery = true;
                Discover(pursuit);
            }
            else if (!Main.EnableTacticalDiscovery || StabilityGuard.IsUnderFramePressure)
            {
                ObservedSpecialists.Clear();
                _hasDiscovery = false;
            }
            if (unchecked(now - _lastCleanup) < 1000u) return;
            _lastCleanup = now;
            foreach (Unit unit in Units.Values)
                if (!Eligible(unit.Officer) || !ProviderAllowed(unit.Provider) || !IsCurrentPursuitOfficer(unit.Officer)) { unit.Released = true; unit.Smoke = 0; unit.Flashbang = 0; }
        }

        internal static void Reset()
        {
            TacticalEquipmentEffects.Reset();
            Units.Clear();
            ObservedSpecialists.Clear();
            _lastDiscovery = 0;
            _hasDiscovery = false;
            _registeredPursuit = null;
            _hasReservation = false;
            _lastReservation = _lastCleanup = _lastProbe = 0;
            _providerProbeValid = _prLoaded = _blrLoaded = false;
        }
    }
}
