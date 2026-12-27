using System;
using System.Collections.Generic;
using ApexCommon;
using Rage;

namespace ApexTactics
{
    /// <summary>
    /// Pursuit decision tuning for explicitly allowlisted law enforcement vehicle models.
    /// Values are broad categories inspired by handling.meta, not GTA physics overrides.
    /// Civilian, suspect and unlisted vehicles retain their original physics.
    /// </summary>
    internal static class LawVehicleRealism
    {
        private enum Profile { Patrol, Interceptor, Heavy, Motorcycle, Tactical }
        private static readonly Dictionary<uint, Profile> Models = new Dictionary<uint, Profile>();
        private static string _lastCustomModels;

        // These source values come from the supplied vehicleaihandlinginfo.meta.
        // They are used only as relative AI decision weights, never as GTA physics setters.
        private struct AiHandlingProfile
        {
            internal readonly float MinBrakeDistance;
            internal readonly float MaxBrakeDistance;
            internal readonly float[] CurveSpeeds;
            internal AiHandlingProfile(float minBrake, float maxBrake, params float[] curveSpeeds)
            {
                MinBrakeDistance = minBrake;
                MaxBrakeDistance = maxBrake;
                CurveSpeeds = curveSpeeds;
            }
        }

        // Source turn angles: 0, 3, 10, 20, 30, 50, 90, 180 (sports);
        // 0, 6, 15, 25, 35, 60, 90, 180 (average);
        // 0, 5, 20, 35, 50, 90, 180 (truck).
        private static readonly AiHandlingProfile SportsAi = new AiHandlingProfile(
            6f, 60f, 70f, 60f, 45f, 35f, 28f, 22f, 15f, 6f);
        private static readonly AiHandlingProfile AverageAi = new AiHandlingProfile(
            8f, 70f, 50f, 40f, 30f, 25f, 18f, 12.5f, 10f, 5f);
        private static readonly AiHandlingProfile TruckAi = new AiHandlingProfile(
            12f, 90f, 50f, 30f, 20f, 15f, 12f, 8f, 4f);

        private static AiHandlingProfile GetAiProfile(Profile vehicleType)
        {
            switch (vehicleType)
            {
                case Profile.Interceptor: return SportsAi;
                case Profile.Heavy:
                case Profile.Tactical: return TruckAi;
                default: return AverageAi;
            }
        }


        private static void EnsureModels()
        {
            if (Models.Count != 0 && _lastCustomModels == Main.AddonPoliceVehicleModels) return;
            Models.Clear();
            Add("POLICE", Profile.Patrol);
            Add("POLICE2", Profile.Patrol);
            Add("POLICE3", Profile.Interceptor);
            Add("POLICE4", Profile.Interceptor);
            Add("POLICEOLD1", Profile.Patrol);
            Add("POLICEOLD2", Profile.Patrol);
            Add("SHERIFF", Profile.Patrol);
            Add("SHERIFF2", Profile.Heavy);
            Add("FBI", Profile.Interceptor);
            Add("FBI2", Profile.Heavy);
            Add("PRANGER", Profile.Heavy);
            Add("POLICET", Profile.Heavy);
            Add("POLICEB", Profile.Motorcycle);
            Add("RIOT", Profile.Tactical);
            Add("RIOT2", Profile.Tactical);
            if (Main.IncludeAddonPoliceVehicles && !string.IsNullOrWhiteSpace(Main.AddonPoliceVehicleModels))
            {
                foreach (string raw in Main.AddonPoliceVehicleModels.Split(','))
                {
                    // Explicit opt-in: don't use generic emergency-vehicle detection.
                    string name = raw.Trim();
                    if (name.Length > 0 && name.Length <= 48) Add(name, Profile.Patrol);
                }
            }
            _lastCustomModels = Main.AddonPoliceVehicleModels;
        }

        private static void Add(string name, Profile profile)
        {
            uint hash = Game.GetHashKey(name);
            Models[hash] = profile;
        }

        private static bool TryProfile(Vehicle vehicle, out Profile profile)
        {
            profile = Profile.Patrol;
            if (!Main.EnableLawEnforcementVehicleRealism || !SafeExecution.IsValidEntity(vehicle)) return false;
            EnsureModels();
            return Models.TryGetValue(vehicle.Model.Hash, out profile);
        }

        /// <summary>
        /// Increase escort spacing for heavier, longer-braking police vehicles.
        /// Does not alter their underlying handling, traction, brake force or suspension.
        /// </summary>
        internal static float EscortSpacing(Vehicle cruiser, float existing)
        {
            if (!Main.EnableRealisticBraking) return existing;
            Profile profile;
            if (!TryProfile(cruiser, out profile) || !Main.ApplyToAIVehicles) return existing;
            if (!Main.EnableAIHandlingProfiles)
            {
                float legacyBonus = profile == Profile.Tactical ? 12f :
                                    profile == Profile.Heavy ? 7f :
                                    profile == Profile.Patrol ? 3f :
                                    profile == Profile.Motorcycle ? 1f : 2f;
                return existing + legacyBonus;
            }
            AiHandlingProfile ai = GetAiProfile(profile);
            // Relative calibration from the META braking range. Extra distance
            // remains modest and the existing LSPDFR task owns actual braking.
            float bonus = ai.MinBrakeDistance * 0.4f +
                          (ai.MaxBrakeDistance - ai.MinBrakeDistance) * 0.08f;
            return existing + Math.Min(14f, Math.Max(2f, bonus));
        }

        /// <summary>
        /// Lower pursuit corner speeds for bulky enforcement units.
        /// This is a driver speed request only; it never writes to vehicle physics.
        /// </summary>
        internal static float CornerSpeedMultiplier(Vehicle cruiser, float existing)
        {
            if (!Main.EnableRealisticCornering) return existing;
            Profile profile;
            if (!TryProfile(cruiser, out profile) || !Main.ApplyToAIVehicles) return existing;
            if (!Main.EnableAIHandlingProfiles)
            {
                float legacy = profile == Profile.Tactical ? 0.70f :
                               profile == Profile.Heavy ? 0.83f :
                               profile == Profile.Motorcycle ? 0.92f : 0.96f;
                return Math.Max(0.45f, Math.Min(1.0f, existing * legacy));
            }
            AiHandlingProfile ai = GetAiProfile(profile);
            // The source's 20-35 degree curve targets are not directly compatible
            // with yaw velocity or native vehicle speeds. Use their relative
            // ratios only to choose a conservative capped corner-speed modifier.
            float baseline = ai.CurveSpeeds[0];
            float middle = ai.CurveSpeeds[3];
            float retention = baseline > 1f ? middle / baseline : 0.5f;
            float multiplier = Math.Max(0.76f, Math.Min(0.97f, 0.64f + retention * 0.65f));
            if (profile == Profile.Tactical) multiplier = Math.Min(multiplier, 0.80f);
            return Math.Max(0.45f, Math.Min(1.0f, existing * multiplier));
        }

        /// <summary>
        /// Scale scripted PIT impulse by responding police unit profile.
        /// Don't allow unlisted vehicles to receive the additional behavior.
        /// </summary>
        internal static float PitForceMultiplier(Vehicle policeUnit)
        {
            if (!Main.EnableWeightBasedPIT) return 1f;
            Profile profile;
            if (!TryProfile(policeUnit, out profile) || !Main.ApplyToAIVehicles) return 1f;
            switch (profile)
            {
                case Profile.Tactical: return 1.12f;
                case Profile.Heavy: return 1.08f;
                case Profile.Motorcycle: return 0.6f;
                case Profile.Interceptor: return 0.95f;
                default: return 1f;
            }
        }

        internal static bool IsEligible(Vehicle vehicle)
        {
            Profile profile;
            return TryProfile(vehicle, out profile);
        }

        internal static void Reset()
        {
            Models.Clear();
            _lastCustomModels = null;
        }
    }
}
