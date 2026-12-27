using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using ApexCommon;
using LSPD_First_Response.Mod.API;
using Rage;

namespace ApexTactics
{
    public class Main : Plugin
    {
        private static bool _onDuty;
        private static int _dutySessionId;
        private static bool _voiceBridgeAvailable;
        private static InitializationFile _ini;
        private static bool _wasPursuitRunning;
        private static bool _customizationEnabled;
        private static Keys _customizationKey, _customizationModifier;

        internal static bool EnablePursuitOverhaul = true;
        internal static bool EnableCivilianYieldCone = true;
        internal static float YieldConeDistanceMeters = 110f;
        internal static bool EnableRedLightCalm = true;
        internal static float RedLightCalmMaxSpeedMph = 16f;
        internal static float RedLightCalmDistanceMeters = 28f;

        internal static bool EnableStabilityGuard = true;
        internal static float LowFpsThreshold = 26f;
        internal static int MaxControlledUnitsPerTick = 8;

        internal static bool AutoLockPlayerPrimary = true;
        internal static float PlayerPrimaryRangeMeters = 30f;
        internal static float EscortTrailDistanceMeters = 18f;
        internal static Keys TogglePrimaryLockKey = Keys.L;
        internal static Keys TogglePrimaryLockModifier = Keys.LControlKey;

        internal static int MaxTrailUnits = 5;
        internal static float CornerSlowdownFactor = 0.72f;
        internal static float BaseTrailSpacingMeters = 15f;
        internal static bool ProtectConvoyFromSpikes = true;

        internal static bool EnableSmartPits = true;
        internal static bool EnablePitRequestHotkey = true;
        internal static float PitClearanceDelaySeconds = 45f;
        internal static float PitAttemptCooldownSeconds = 12f;
        internal static float MinPitSpeedMph = 28f;
        internal static float MaxPitSpeedMph = 58f;
        internal static Keys PitClearanceKey = Keys.O;
        internal static Keys PitClearanceModifier = Keys.LControlKey;
        internal static Keys CallPitAssistKey = Keys.P;
        internal static Keys CallPitAssistModifier = Keys.LControlKey;

        internal static bool EnableFelonyTakedown = true;
        internal static float StoppedSpeedThresholdMph = 3f;
        internal static float StoppedHoldSeconds = 1.5f;

        internal static bool EnableAirSupport = true;
        internal static bool ForceNightSpotlight = true;
        internal static bool AlwaysOnSpotlight = false;
        internal static float OrbitAltitudeMeters = 65f;
        internal static Keys ToggleAirSpotlightKey = Keys.H;
        internal static Keys ToggleAirSpotlightModifier = Keys.LControlKey;

        internal static bool RespectProviderBackupStaging = true;
        internal static bool RespectProviderTrafficControl = true;
        internal static bool RespectBlrAirSupport = true;
        internal static bool EnableBackupStaging = true;
        internal static float FlankInterceptDistanceMeters = 38f;
        internal static float LateArrivalStageDistanceMeters = 15f;
        internal static float LateArrivalAngleDegrees = 30f;

        internal static bool EnableRealisticDegradation = true;
        internal static bool EnablePitVehicleDisable = true;
        internal static int PitDisableMinimumImpacts = 3;
        internal static float PitDisableEngineHealthThreshold = 180f;
        internal static bool EnablePitProgressiveEngineDamage = true;
        internal static bool AdoptExternalSpikes = true;
        internal static float SpikeDegradeDurationSeconds = 7.5f;
        internal static float EmpStallDurationSeconds = 9.0f;

        internal static bool EnableEscalationBehavior = true;
        internal static int SurrenderChancePercent = 45;

        // Combat realism adjusts pursuit ped parameters only, never LSPDFR tasks.
        internal static bool EnableTacticalResponse = false;
        internal static bool EnableTacticalAutoCosmetics = false;
        internal static bool EnableTacticalDiscovery = true;
        internal static bool EnableTacticalVisualEffects = false;
        internal static bool EnableTacticalSmoke = true, EnableTacticalFlashbang = true;
        internal static string TacticalSpecialistModels = "s_m_y_swat_01";
        internal static int TacticalSmokeBudget = 2, TacticalFlashbangBudget = 2;
        internal static uint TacticalEquipmentCooldownMs = 30000u;
        internal static bool EnableCombatRealism = true;
        internal static bool EnableOfficerCoverBehavior = true;
        internal static bool EnableSuspectCombatBehavior = true;
        internal static bool EnableTacticalUnitBehavior = true;
        internal static bool EnableRealisticAccuracy = true;
        internal static bool EnableCombatAggressionVariation = true;
        internal static int CombatMaxPedsPerScan = 6;

        // Law enforcement pursuit-driving decisions; no handling.meta replacement.
        internal static bool EnableIntersectionIntelligence = true;
        internal static float IntersectionApproachDistanceMeters = 50f;
        internal static float IntersectionMinSpeedMultiplier = 0.82f;

        internal static bool EnableLawEnforcementVehicleRealism = true;
        internal static bool ApplyToPlayerVehicles = true;
        internal static bool ApplyToAIVehicles = true;
        internal static bool EnableRealisticBraking = true;
        internal static bool EnableWeightBasedPIT = true;
        internal static bool EnableRealisticCornering = true;
        internal static bool EnableAIHandlingProfiles = true;
        internal static bool EnableProgressiveVehicleDamage = false;
        internal static bool IncludeAddonPoliceVehicles = false;
        internal static string AddonPoliceVehicleModels = "";


        internal static bool EnableVehicleEmp = true;
        internal static bool EnableEmpEffects = true;
        internal static float EmpRangeMeters = 28f;
        internal static float EmpCooldownSeconds = 15f;
        internal static Keys TriggerEmpKey = Keys.J;
        internal static Keys TriggerEmpModifier = Keys.LControlKey;

        internal static bool EnableExitSirenCutoff = true;
        internal static bool EnableLegacyElsExitCutoff = true;
        internal static bool RestoreSirenOnReentry = false;
        internal static bool ProtectOccupiedPartnerCruiser = true;

        public override void Initialize()
        {
            LoadConfig();
            Functions.OnOnDutyStateChanged += OnOnDutyStateChangedHandler;
            Game.LogTrivial("[ApexTactics] v2.8.1 initialized by Pherem Sicario.");
        }

        public override void Finally()
        {
            _onDuty = false;
            Interlocked.Increment(ref _dutySessionId);
            Functions.OnOnDutyStateChanged -= OnOnDutyStateChangedHandler;
            SirenCutoffController.Reset();
            CleanupAll();
            Game.LogTrivial("[ApexTactics] Cleaned up and unloaded.");
        }

        /// <summary>
        /// Safely resolves any ped's seated vehicle without throwing during enter/exit animations.
        /// </summary>
        internal static Vehicle SafeGetVehicle(Ped ped)
        {
            if (!SafeExecution.IsValidEntity(ped)) return null;
            try
            {
                if (!ped.IsInAnyVehicle(false)) return null;
                Vehicle v = ped.CurrentVehicle;
                return SafeExecution.IsValidEntity(v) ? v : null;
            }
            catch
            {
                return null;
            }
        }

        private static void LoadConfig()
        {
            _ini = IniHelper.OpenOrCreate("Plugins/LSPDFR/ApexTactics.ini");
            _customizationEnabled = _ini.ReadBoolean("CustomizationMenu", "Enabled", true);
            _customizationKey = IniHelper.ReadKey(_ini, "CustomizationMenu", "OpenKey", Keys.F10);
            _customizationModifier = IniHelper.ReadKey(_ini, "CustomizationMenu", "OpenModifier", Keys.LControlKey);

            EnablePursuitOverhaul = _ini.ReadBoolean("PursuitOverhaul", "EnablePursuitOverhaul", true);
            EnableCivilianYieldCone = _ini.ReadBoolean("PursuitOverhaul", "EnableCivilianYieldCone", true);
            YieldConeDistanceMeters = _ini.ReadSingle("PursuitOverhaul", "YieldConeDistanceMeters", 110f);
            EnableRedLightCalm = _ini.ReadBoolean("PursuitOverhaul", "EnableRedLightCalm", true);
            RedLightCalmMaxSpeedMph = _ini.ReadSingle("PursuitOverhaul", "RedLightCalmMaxSpeedMph", 16f);
            RedLightCalmDistanceMeters = _ini.ReadSingle("PursuitOverhaul", "RedLightCalmDistanceMeters", 28f);

            EnableStabilityGuard = _ini.ReadBoolean("StabilityGuard", "EnableStabilityGuard", true);
            LowFpsThreshold = _ini.ReadSingle("StabilityGuard", "LowFpsThreshold", 26f);
            MaxControlledUnitsPerTick = _ini.ReadInt32("StabilityGuard", "MaxControlledUnitsPerTick", 8);

            AutoLockPlayerPrimary = _ini.ReadBoolean("PrimaryUnit", "AutoLockPlayerPrimary", true);
            PlayerPrimaryRangeMeters = _ini.ReadSingle("PrimaryUnit", "PlayerPrimaryRangeMeters", 30f);
            EscortTrailDistanceMeters = _ini.ReadSingle("PrimaryUnit", "EscortTrailDistanceMeters", 18f);
            TogglePrimaryLockKey = IniHelper.ReadKey(_ini, "PrimaryUnit", "TogglePrimaryLockKey", Keys.L);
            TogglePrimaryLockModifier = IniHelper.ReadKey(_ini, "PrimaryUnit", "TogglePrimaryLockModifier", Keys.LControlKey);

            MaxTrailUnits = _ini.ReadInt32("Convoy", "MaxTrailUnits", 5);
            CornerSlowdownFactor = _ini.ReadSingle("Convoy", "CornerSlowdownFactor", 0.72f);
            BaseTrailSpacingMeters = _ini.ReadSingle("Convoy", "BaseTrailSpacingMeters", 15f);
            ProtectConvoyFromSpikes = _ini.ReadBoolean("Convoy", "ProtectConvoyFromSpikes", true);

            EnableSmartPits = _ini.ReadBoolean("SmartPIT", "EnableSmartPits", true);
            EnablePitRequestHotkey = _ini.ReadBoolean("SmartPIT", "EnablePitRequestHotkey", true);
            PitClearanceDelaySeconds = _ini.ReadSingle("SmartPIT", "PitClearanceDelaySeconds", 45f);
            PitAttemptCooldownSeconds = _ini.ReadSingle("SmartPIT", "PitAttemptCooldownSeconds", 12f);
            MinPitSpeedMph = _ini.ReadSingle("SmartPIT", "MinPitSpeedMph", 28f);
            MaxPitSpeedMph = _ini.ReadSingle("SmartPIT", "MaxPitSpeedMph", 58f);
            PitClearanceKey = IniHelper.ReadKey(_ini, "SmartPIT", "PitClearanceKey", Keys.O);
            PitClearanceModifier = IniHelper.ReadKey(_ini, "SmartPIT", "PitClearanceModifier", Keys.LControlKey);
            CallPitAssistKey = IniHelper.ReadKey(_ini, "SmartPIT", "CallPitAssistKey", Keys.P);
            CallPitAssistModifier = IniHelper.ReadKey(_ini, "SmartPIT", "CallPitAssistModifier", Keys.LControlKey);

            EnableFelonyTakedown = _ini.ReadBoolean("FelonyTakedown", "EnableFelonyTakedown", true);
            StoppedSpeedThresholdMph = _ini.ReadSingle("FelonyTakedown", "StoppedSpeedThresholdMph", 3f);
            StoppedHoldSeconds = _ini.ReadSingle("FelonyTakedown", "StoppedHoldSeconds", 1.5f);

            EnableAirSupport = _ini.ReadBoolean("AirSupport", "EnableAirSupport", true);
            ForceNightSpotlight = _ini.ReadBoolean("AirSupport", "ForceNightSpotlight", true);
            AlwaysOnSpotlight = _ini.ReadBoolean("AirSupport", "AlwaysOnSpotlight", false);
            OrbitAltitudeMeters = _ini.ReadSingle("AirSupport", "OrbitAltitudeMeters", 65f);
            ToggleAirSpotlightKey = IniHelper.ReadKey(_ini, "AirSupport", "ToggleAirSpotlightKey", Keys.H);
            ToggleAirSpotlightModifier = IniHelper.ReadKey(_ini, "AirSupport", "ToggleAirSpotlightModifier", Keys.LControlKey);

            RespectProviderBackupStaging = _ini.ReadBoolean("ProviderCompatibility", "RespectProviderBackupStaging", true);
            RespectProviderTrafficControl = _ini.ReadBoolean("ProviderCompatibility", "RespectProviderTrafficControl", true);
            RespectBlrAirSupport = _ini.ReadBoolean("ProviderCompatibility", "RespectBlrAirSupport", true);
            EnableBackupStaging = _ini.ReadBoolean("BackupStaging", "EnableBackupStaging", true);
            FlankInterceptDistanceMeters = _ini.ReadSingle("BackupStaging", "FlankInterceptDistanceMeters", 38f);
            LateArrivalStageDistanceMeters = _ini.ReadSingle("BackupStaging", "LateArrivalStageDistanceMeters", 15f);
            LateArrivalAngleDegrees = _ini.ReadSingle("BackupStaging", "LateArrivalAngleDegrees", 30f);

            EnableRealisticDegradation = _ini.ReadBoolean("VehicleDegradation", "EnableRealisticDegradation", true);
            EnablePitVehicleDisable = _ini.ReadBoolean("SmartPIT", "EnablePitVehicleDisable", true);
            PitDisableMinimumImpacts = Math.Max(2, Math.Min(10, _ini.ReadInt32("SmartPIT", "PitDisableMinimumImpacts", 3)));
            float pitHealth = _ini.ReadSingle("SmartPIT", "PitDisableEngineHealthThreshold", 180f);
            PitDisableEngineHealthThreshold = float.IsNaN(pitHealth) || float.IsInfinity(pitHealth) ? 180f : Math.Max(0f, Math.Min(400f, pitHealth));
            EnablePitProgressiveEngineDamage = _ini.ReadBoolean("SmartPIT", "EnablePitProgressiveEngineDamage", true);
            AdoptExternalSpikes = _ini.ReadBoolean("VehicleDegradation", "AdoptExternalSpikes", true);
            SpikeDegradeDurationSeconds = _ini.ReadSingle("VehicleDegradation", "SpikeDegradeDurationSeconds", 7.5f);
            EmpStallDurationSeconds = _ini.ReadSingle("VehicleDegradation", "EmpStallDurationSeconds", 9.0f);

            EnableEscalationBehavior = _ini.ReadBoolean("Escalation", "EnableEscalationBehavior", true);
            SurrenderChancePercent = _ini.ReadInt32("Escalation", "SurrenderChancePercent", 45);

            EnableTacticalResponse = _ini.ReadBoolean("TacticalResponse", "EnableTacticalResponse", false);
            EnableTacticalAutoCosmetics = _ini.ReadBoolean("TacticalResponse", "EnableAutomaticCosmetics", false);
            EnableTacticalDiscovery = _ini.ReadBoolean("TacticalResponse", "EnableSpecialistDiscovery", true);
            EnableTacticalVisualEffects = _ini.ReadBoolean("TacticalResponse", "EnableVisualEffects", false);
            EnableTacticalSmoke = _ini.ReadBoolean("TacticalResponse", "EnableSmoke", true);
            EnableTacticalFlashbang = _ini.ReadBoolean("TacticalResponse", "EnableFlashbang", true);
            TacticalSpecialistModels = _ini.ReadString("TacticalResponse", "SpecialistModels", "s_m_y_swat_01") ?? string.Empty;
            TacticalSmokeBudget = Math.Max(0, Math.Min(4, _ini.ReadInt32("TacticalResponse", "SmokeBudget", 2)));
            TacticalFlashbangBudget = Math.Max(0, Math.Min(4, _ini.ReadInt32("TacticalResponse", "FlashbangBudget", 2)));
            TacticalEquipmentCooldownMs = (uint)Math.Max(10, Math.Min(120, _ini.ReadInt32("TacticalResponse", "EquipmentCooldownSeconds", 30))) * 1000u;
            EnableCombatRealism = _ini.ReadBoolean("CombatRealism", "EnableCombatRealism", true);
            EnableOfficerCoverBehavior = _ini.ReadBoolean("CombatRealism", "EnableOfficerCoverBehavior", true);
            EnableSuspectCombatBehavior = _ini.ReadBoolean("CombatRealism", "EnableSuspectCombatBehavior", true);
            EnableTacticalUnitBehavior = _ini.ReadBoolean("CombatRealism", "EnableTacticalUnitBehavior", true);
            EnableRealisticAccuracy = _ini.ReadBoolean("CombatRealism", "EnableRealisticAccuracy", true);
            EnableCombatAggressionVariation = _ini.ReadBoolean("CombatRealism", "EnableCombatAggressionVariation", true);
            CombatMaxPedsPerScan = Math.Max(1, Math.Min(12,
                _ini.ReadInt32("CombatRealism", "CombatMaxPedsPerScan", 6)));

            EnableIntersectionIntelligence = _ini.ReadBoolean("IntersectionIntelligence", "EnableIntersectionIntelligence", true);
            IntersectionApproachDistanceMeters = Math.Max(15f, Math.Min(100f,
                _ini.ReadSingle("IntersectionIntelligence", "IntersectionApproachDistanceMeters", 50f)));
            IntersectionMinSpeedMultiplier = Math.Max(0.65f, Math.Min(1f,
                _ini.ReadSingle("IntersectionIntelligence", "IntersectionMinSpeedMultiplier", 0.82f)));

            EnableLawEnforcementVehicleRealism = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableLawEnforcementVehicleRealism", true);
            ApplyToPlayerVehicles = _ini.ReadBoolean("LawEnforcementVehicleRealism", "ApplyToPlayerVehicles", true);
            ApplyToAIVehicles = _ini.ReadBoolean("LawEnforcementVehicleRealism", "ApplyToAIVehicles", true);
            EnableRealisticBraking = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableRealisticBraking", true);
            EnableWeightBasedPIT = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableWeightBasedPIT", true);
            EnableRealisticCornering = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableRealisticCornering", true);
            EnableAIHandlingProfiles = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableAIHandlingProfiles", true);
            // Reserved: existing TireAndEngineDynamics remains the only damage owner.
            EnableProgressiveVehicleDamage = _ini.ReadBoolean("LawEnforcementVehicleRealism", "EnableProgressiveVehicleDamage", false);
            IncludeAddonPoliceVehicles = _ini.ReadBoolean("LawEnforcementVehicleRealism", "IncludeAddonPoliceVehicles", false);
            AddonPoliceVehicleModels = _ini.ReadString("LawEnforcementVehicleRealism", "AddonPoliceVehicleModels", "");


            EnableVehicleEmp = _ini.ReadBoolean("VehicleEMP", "EnableVehicleEmp", true);
            EnableEmpEffects = _ini.ReadBoolean("VehicleEMP", "EnableEmpEffects", true);
            EmpRangeMeters = _ini.ReadSingle("VehicleEMP", "EmpRangeMeters", 28f);
            EmpCooldownSeconds = _ini.ReadSingle("VehicleEMP", "EmpCooldownSeconds", 15f);
            TriggerEmpKey = IniHelper.ReadKey(_ini, "VehicleEMP", "TriggerEmpKey", Keys.J);
            TriggerEmpModifier = IniHelper.ReadKey(_ini, "VehicleEMP", "TriggerEmpModifier", Keys.LControlKey);

            EnableExitSirenCutoff = _ini.ReadBoolean("SirenControl", "EnableExitSirenCutoff", true);
            EnableLegacyElsExitCutoff = _ini.ReadBoolean("SirenControl", "EnableLegacyElsExitCutoff", true);
            RestoreSirenOnReentry = _ini.ReadBoolean("SirenControl", "RestoreSirenOnReentry", false);
            ProtectOccupiedPartnerCruiser = _ini.ReadBoolean("SirenControl", "ProtectOccupiedPartnerCruiser", true);
        }

        private static void OnOnDutyStateChangedHandler(bool onDuty)
        {
            _onDuty = onDuty;
            int mySession = Interlocked.Increment(ref _dutySessionId);

            if (onDuty)
            {
                try
                {
                    if (!DependencyChecker.VerifyMinimumApexCommonVersion("Apex Tactics v2", new Version(1, 3, 0, 0)))
                        return;
                }
                catch (Exception ex)
                {
                    Game.DisplayNotification("~r~Apex Tactics Error:~s~ Missing or outdated ~y~ApexCommon.dll~s~ in GTA V root.");
                    Game.LogTrivial("[ApexTactics] ApexCommon check failed: " + ex.Message);
                    return;
                }

                LoadConfig(); // Apply saved menu settings only at a duty boundary.
                ProviderCompatibilityPolicy.Reset();
                PolicingRedefinedBridge.Initialize();
                SirenCutoffController.Initialize();
                string vdTag = TryInitVoiceBridgeSafe();

                IntersectionCalmHelper.Enabled = EnableRedLightCalm;
                IntersectionCalmHelper.OfficerLowSpeedThresholdMph = RedLightCalmMaxSpeedMph;
                IntersectionCalmHelper.ForwardCalmDistanceMeters = RedLightCalmDistanceMeters;
                if (EnableRedLightCalm) IntersectionCalmHelper.EnsureActive();

                NotificationHelper.DisplayPluginLoaded("Apex Tactics", "2.8.1", $"Pursuit Overhaul Loaded{vdTag}.");

                SafeExecution.RunSafeFiberLoop("ApexTactics", () => _onDuty && mySession == _dutySessionId, TickAll);
                if (_customizationEnabled)
                {
                    GameFiber.StartNew(() =>
                    {
                        try { RunCustomization(() => _onDuty && mySession == _dutySessionId); }
                        catch (Exception ex) { Game.LogTrivial("[ApexTactics] Optional NativeUI menu unavailable: " + ex); }
                    });
                }
            }
            else
            {
                SirenCutoffController.Reset();
                CleanupAll();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunCustomization(Func<bool> active)
        {
            CustomizationMenu.Run(active, _customizationKey, _customizationModifier);
        }

        private static string TryInitVoiceBridgeSafe()
        {
            try
            {
                Type vdType = typeof(ApexSuiteBus).Assembly.GetType("ApexCommon.VoiceDispatchBridge", false);
                if (vdType != null)
                {
                    string name = InitVoiceBridgeInternal();
                    _voiceBridgeAvailable = true;
                    return (!string.IsNullOrEmpty(name) && name != "None") ? $" ({name} Ready)" : "";
                }
            }
            catch (Exception ex)
            {
                Game.LogTrivial("[ApexTactics] VoiceDispatchBridge optional init skipped: " + ex.Message);
            }
            _voiceBridgeAvailable = false;
            return "";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string InitVoiceBridgeInternal()
        {
            VoiceDispatchBridge.Initialize();
            return ApexSuiteBus.ActiveVoiceDispatchName;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UpdateVoicePttInternal()
        {
            VoiceDispatchBridge.UpdatePttState();
        }

        private static void TickAll()
        {
            if (_voiceBridgeAvailable)
            {
                SafeExecution.TryInvoke("VoicePtt", UpdateVoicePttInternal);
            }

            SafeExecution.TryInvoke("SirenCutoff", SirenCutoffController.Update);

            if (!EnablePursuitOverhaul) { TacticalResponseController.Reset(); return; }

            LHandle pursuit = Functions.GetActivePursuit();
            if (pursuit == null || !Functions.IsPursuitStillRunning(pursuit))
            {
                if (_wasPursuitRunning)
                {
                    _wasPursuitRunning = false;
                    CleanupAll();
                }
                return;
            }

            if (!_wasPursuitRunning)
            {
                _wasPursuitRunning = true;
                ApexSuiteBus.SetPursuitActive(true);
                PitController.OnPursuitStarted();
            }

            SafeExecution.TryInvoke("TacticalResponse", TacticalResponseController.Update);
            Ped primarySuspect = GetPrimarySuspect(pursuit);
            if (!SafeExecution.IsValidEntity(primarySuspect)) { PitController.Reset(); return; }

            SafeExecution.TryInvoke("CombatRealism", () => CombatRealismController.Update(pursuit));
            StabilityGuard.BeginTick();
            SafeExecution.TryInvoke("SpikeShield", () => StabilityGuard.UpdateConvoySpikeShield(pursuit));

            // Evaluate PIT authorization before convoy coordination.
            SafeExecution.TryInvoke("SmartPIT", () => PitController.Update(pursuit, primarySuspect));
            SafeExecution.TryInvoke("PrimaryUnit", () => PrimaryLockController.Update(pursuit, primarySuspect));
            SafeExecution.TryInvoke("Convoy", () => ConvoyFormationManager.Update(pursuit, primarySuspect));
            SafeExecution.TryInvoke("FelonyTakedown", () => FelonyTakedownController.Update(pursuit, primarySuspect));
            ProviderCompatibilityPolicy.Refresh();
            if (!ProviderCompatibilityPolicy.DeferAirSupport)
                SafeExecution.TryInvoke("AirSupport", () => AirSupportController.Update(pursuit, primarySuspect));
            if (!ProviderCompatibilityPolicy.DeferBackupStaging)
                SafeExecution.TryInvoke("BackupStaging", () => BackupStagingController.Update(pursuit, primarySuspect));
            SafeExecution.TryInvoke("VehicleDegradation", () => TireAndEngineDynamics.Update(primarySuspect));
            SafeExecution.TryInvoke("Escalation", () => SuspectEscalationController.Update(pursuit, primarySuspect));
            SafeExecution.TryInvoke("VehicleEMP", () => TacticalTools.Update(primarySuspect));

            if (EnableCivilianYieldCone && !ProviderCompatibilityPolicy.DeferTrafficYield)
            {
                SafeExecution.TryInvoke("TrafficYield", () => PursuitTrafficYield.Update(pursuit, primarySuspect));
            }
        }

        private static Ped GetPrimarySuspect(LHandle pursuit)
        {
            Ped[] suspects = Functions.GetPursuitPeds(pursuit);
            if (suspects == null || suspects.Length == 0) return null;

            Ped player = Game.LocalPlayer.Character;
            Ped closest = null;
            float bestDist = float.MaxValue;

            foreach (Ped s in suspects)
            {
                if (!SafeExecution.IsValidEntity(s) || s.IsDead || Functions.IsPedArrested(s)) continue;
                float dist = SafeExecution.IsValidEntity(player) ? player.DistanceTo(s) : 0f;
                if (dist < bestDist)
                {
                    bestDist = dist;
                    closest = s;
                }
            }

            return closest;
        }

        private static void CleanupAll()
        {
            ApexSuiteBus.SetPursuitActive(false);
            ApexSuiteBus.PlayerHoldsPrimary = false;
            ApexSuiteBus.PitAuthorized = false;

            IntersectionCalmHelper.ReleaseAllCalmedVehicles();
            StabilityGuard.ReleaseAllManagedCruisers();
            PrimaryLockController.Reset();
            ConvoyFormationManager.Reset();
            PitController.Reset();
            FelonyTakedownController.Reset();
            AirSupportController.Reset();
            BackupStagingController.Reset();
            TireAndEngineDynamics.Reset();
            SuspectEscalationController.Reset();
            TacticalResponseController.Reset();
            CombatRealismController.Reset();
            PursuitTrafficYield.Reset();
            TacticalTools.Reset();
            LawVehicleRealism.Reset();
            ProviderCompatibilityPolicy.Reset();
        }
    }
}
