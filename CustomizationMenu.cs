using System;
using System.Collections.Generic;
using System.Globalization;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using LSPD_First_Response.Mod.API;
using Rage;
using Rage.Native;
using RAGENativeUI;
using RAGENativeUI.Elements;
using RAGENativeUI.PauseMenu;

namespace ApexTactics
{
    // Runs only on the duty-session game fiber; never edits live controller state.
    internal sealed class CustomizationMenu
    {
        private const string ConfigPath = "Plugins/LSPDFR/ApexTactics.ini";
        private const string BannerPath = "Plugins/LSPDFR/ApexTactics/Assets/MenuBanner.png";
        private static Rage.Texture _banner;
        private static bool _bannerAttempted;
        private bool _renderSubscribed;
        private readonly MenuPool _pool = new MenuPool();
        private readonly UIMenu _root = new UIMenu("Apex Tactics", "CUSTOMIZE | NEXT DUTY");
        private readonly List<UIMenu> _menus = new List<UIMenu>();
        private readonly Dictionary<string, string> _changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly IniSnapshot _ini;

        private CustomizationMenu()
        {
            _ini = new IniSnapshot(ConfigPath);
            _menus.Add(_root);
            _pool.Add(_root);
            var save = new UIMenuItem("Save settings", "Write changes to ApexTactics.ini. Go off duty and back on duty to apply.");
            save.Activated += (m, i) => Save();
            _root.AddItem(save);
            var discard = new UIMenuItem("Discard and close", "Leave the INI unchanged.");
            discard.Activated += (m, i) => Close();
            _root.AddItem(discard);

            KeyValuePair<string, UIMenu> group;
            group = AddGroup("PursuitOverhaul", "Pursuit and traffic");
            AddToggle(group, "EnablePursuitOverhaul", "Enable Pursuit Overhaul", true, "Master switch for ApexTactics pursuit processing. Off leaves normal pursuit handling to LSPDFR and other plugins.");
            AddToggle(group, "EnableCivilianYieldCone", "Enable Civilian Yield Cone", true, "Helps civilian traffic yield ahead of pursuit vehicles. May defer to BLR or Policing Redefined.");
            AddNumber(group, "YieldConeDistanceMeters", "Yield Cone Distance Meters", 110m, 40m, 200m, 10m, "Maximum forward distance for traffic yielding. Higher reaches farther; actual distance also depends on suspect speed.");
            AddToggle(group, "EnableRedLightCalm", "Enable Red Light Calm", true, "Enables calmer traffic behavior near red lights through ApexCommon.");
            AddNumber(group, "RedLightCalmMaxSpeedMph", "Red Light Calm Max Speed MPH", 16m, 5m, 30m, 1m, "Low-speed threshold for the red-light calming helper. Higher allows calming at higher officer speeds.");
            AddNumber(group, "RedLightCalmDistanceMeters", "Red Light Calm Distance Meters", 28m, 10m, 60m, 2m, "Forward distance for red-light calming. Higher extends the affected area.");

            group = AddGroup("StabilityGuard", "Performance");
            AddToggle(group, "EnableStabilityGuard", "Enable Stability Guard", true, "Limits AI processing when performance is under pressure. Recommended on.");
            AddNumber(group, "LowFpsThreshold", "Low FPS Threshold", 26m, 15m, 60m, 1m, "FPS below which performance protection activates. Higher starts protection sooner.");
            AddNumber(group, "MaxControlledUnitsPerTick", "Max Controlled Units Per Tick", 8m, 1m, 12m, 1m, "Maximum cruiser task slots per processing tick. Lower reduces workload; higher allows more coordinated units.");

            group = AddGroup("PrimaryUnit", "Primary unit");
            AddToggle(group, "AutoLockPlayerPrimary", "Auto Lock Player Primary", true, "Automatically makes you primary when eligible and close enough to the suspect. Off retains manual locking.");
            AddNumber(group, "PlayerPrimaryRangeMeters", "Player Primary Range Meters", 30m, 10m, 80m, 5m, "Distance for automatic primary-unit locking. Higher allows locking from farther away.");
            AddNumber(group, "EscortTrailDistanceMeters", "Escort Trail Distance Meters", 18m, 8m, 40m, 2m, "Preferred following distance behind the primary player unit. Higher leaves more space.");

            group = AddGroup("Convoy", "Convoy formation");
            AddNumber(group, "MaxTrailUnits", "Max Trail Units", 5m, 1m, 8m, 1m, "Formation unit limit. Lower creates a shorter convoy and reduces workload.");
            AddNumber(group, "CornerSlowdownFactor", "Corner Slowdown Factor", 0.72m, 0.5m, 1m, 0.02m, "Fraction of target speed used when cornering, subject to other limits. Lower means slower turns.");
            AddNumber(group, "BaseTrailSpacingMeters", "Base Trail Spacing Meters", 15m, 5m, 40m, 1m, "Base following gap for pursuit units. Higher spreads the convoy out.");
            AddToggle(group, "ProtectConvoyFromSpikes", "Protect Convoy From Spikes", true, "Enables spike-strip protection for eligible pursuit cruisers.");

            group = AddGroup("SmartPIT", "Smart PIT");
            AddToggle(group, "EnableSmartPits", "Enable Smart Pits", true, "Enables ApexTactics simulated PIT clearance and AI assistance features.");
            AddToggle(group, "EnablePitRequestHotkey", "Enable PIT Request Hotkey", true, "Enables the configured keyboard shortcuts for PIT clearance and AI assistance.");
            AddNumber(group, "PitClearanceDelaySeconds", "PIT Clearance Delay Seconds", 45m, 15m, 120m, 5m, "Eligible in-game time required before PIT clearance. Higher delays authorization; unsafe conditions can interrupt eligibility.");
            AddNumber(group, "PitAttemptCooldownSeconds", "PIT Attempt Cooldown Seconds", 12m, 5m, 60m, 1m, "Wait between registered AI PIT attempts. Higher reduces attempt frequency.");
            AddNumber(group, "MinPitSpeedMph", "Min PIT Speed MPH", 28m, 15m, 50m, 1m, "Minimum suspect speed for PIT eligibility. Higher excludes more low-speed situations; must be below maximum.");
            AddNumber(group, "MaxPitSpeedMph", "Max PIT Speed MPH", 58m, 30m, 80m, 1m, "Maximum suspect speed for PIT eligibility. Lower restricts high-speed situations; must exceed minimum.");
            AddToggle(group, "EnablePitVehicleDisable", "Enable PIT Vehicle Disable", true, "Allows simulated vehicle disable after both impact-count and engine-health conditions are met. Requires vehicle degradation.");
            AddNumber(group, "PitDisableMinimumImpacts", "PIT Disable Minimum Impacts", 3m, 2m, 10m, 1m, "Minimum registered impacts needed for disable eligibility. Higher requires more impacts; engine condition must also qualify.");
            AddNumber(group, "PitDisableEngineHealthThreshold", "PIT Disable Engine Health Threshold", 180m, 0m, 400m, 20m, "Engine-health units, not percent. Higher permits disable at less engine damage; minimum impacts still required.");
            AddToggle(group, "EnablePitProgressiveEngineDamage", "Enable PIT Progressive Engine Damage", true, "Applies bounded simulated engine wear on registered PIT impacts. Requires vehicle degradation.");

            group = AddGroup("FelonyTakedown", "Felony takedown");
            AddToggle(group, "EnableFelonyTakedown", "Enable Felony Takedown", true, "Enables coordinated takedown behavior when the suspect vehicle remains stopped.");
            AddNumber(group, "StoppedSpeedThresholdMph", "Stopped Speed Threshold MPH", 3m, 1m, 8m, 0.5m, "Speed treated as stopped. Higher makes the stopped condition easier to meet.");
            AddNumber(group, "StoppedHoldSeconds", "Stopped Hold Seconds", 1.5m, 0.5m, 5m, 0.5m, "Time below the stopped-speed threshold before a felony takedown is eligible. Higher waits longer.");

            group = AddGroup("AirSupport", "Air support");
            AddToggle(group, "EnableAirSupport", "Enable Air Support", true, "Enables helicopter pursuit coordination. May defer to BLR when compatibility is enabled.");
            AddToggle(group, "ForceNightSpotlight", "Force Night Spotlight", true, "Automatically uses the helicopter spotlight at night, unless manually overridden.");
            AddToggle(group, "AlwaysOnSpotlight", "Always On Spotlight", false, "Keeps the helicopter spotlight on regardless of time, unless manually overridden.");
            AddNumber(group, "OrbitAltitudeMeters", "Orbit Altitude Meters", 65m, 30m, 120m, 5m, "Preferred helicopter orbit height. Higher keeps the aircraft farther above the ground.");

            group = AddGroup("ProviderCompatibility", "Provider compatibility");
            AddToggle(group, "RespectProviderBackupStaging", "Respect Provider Backup Staging", true, "Defers ApexTactics backup staging when BLR or Policing Redefined is detected. Recommended on.");
            AddToggle(group, "RespectProviderTrafficControl", "Respect Provider Traffic Control", true, "Defers ApexTactics traffic yielding when BLR or Policing Redefined is detected. Recommended on.");
            AddToggle(group, "RespectBlrAirSupport", "Respect BLR Air Support", true, "Defers ApexTactics air-support control when BLR is detected. Recommended on.");

            group = AddGroup("BackupStaging", "Backup staging");
            AddToggle(group, "EnableBackupStaging", "Enable Backup Staging", true, "Enables coordinated positioning of arriving backup units, subject to provider compatibility.");
            AddNumber(group, "FlankInterceptDistanceMeters", "Flank Intercept Distance Meters", 38m, 10m, 80m, 2m, "Preferred forward offset for eligible intercepting backup units. Higher places the target farther ahead.");
            AddNumber(group, "LateArrivalStageDistanceMeters", "Late Arrival Stage Distance Meters", 15m, 5m, 40m, 1m, "Preferred staging gap for late-arriving units. Higher places them farther from the suspect.");
            AddNumber(group, "LateArrivalAngleDegrees", "Late Arrival Angle Degrees", 30m, 10m, 75m, 5m, "Angle for late-arriving unit positioning. Higher moves the staging point farther to the side.");

            group = AddGroup("VehicleDegradation", "Vehicle degradation");
            AddToggle(group, "EnableRealisticDegradation", "Enable Realistic Degradation", true, "Enables progressive simulated vehicle wear and related disable behavior.");
            AddToggle(group, "AdoptExternalSpikes", "Adopt External Spikes", true, "Recognizes externally caused tire damage for the spike-degradation system.");
            AddNumber(group, "SpikeDegradeDurationSeconds", "Spike Degrade Duration Seconds", 7.5m, 2m, 20m, 0.5m, "Controls the timing of progressive spike-related damage. Higher slows progression.");
            AddNumber(group, "EmpStallDurationSeconds", "EMP Stall Duration Seconds", 9.0m, 2m, 20m, 0.5m, "Controls the progression of the simulated EMP stall. Higher makes the effect develop more slowly.");

            group = AddGroup("Escalation", "Suspect escalation");
            AddToggle(group, "EnableEscalationBehavior", "Enable Escalation Behavior", true, "Enables eligible suspect escalation and surrender checks during pursuits.");
            AddNumber(group, "SurrenderChancePercent", "Surrender Chance Percent", 45m, 0m, 100m, 5m, "Chance threshold for eligible surrender checks. Higher makes surrender more likely; not an overall guarantee.");

            group = AddGroup("TacticalResponse", "Tactical response");
            AddToggle(group, "EnableTacticalResponse", "Enable Tactical Response", false, "Enables optional tactical specialist tracking and provider-supported features. Does not spawn or command a new squad.");
            AddToggle(group, "EnableAutomaticCosmetics", "Enable Automatic Cosmetics", false, "Allows automatic cosmetic playback for eligible registered specialists when supported. Requires visual effects.");
            AddToggle(group, "EnableSpecialistDiscovery", "Enable Specialist Discovery", true, "Allows discovery of eligible specialist models. Provider authorization is still required for cosmetic effects.");
            AddToggle(group, "EnableVisualEffects", "Enable Visual Effects", false, "Enables supported cosmetic effects for registered tactical specialists. Off prevents playback.");
            AddToggle(group, "EnableSmoke", "Enable Smoke", true, "Allows supported cosmetic smoke playback when tactical response and visual effects are enabled.");
            AddToggle(group, "EnableFlashbang", "Enable Flashbang", true, "Allows supported cosmetic flashbang playback when tactical response and visual effects are enabled.");
            AddNumber(group, "SmokeBudget", "Smoke Budget", 2m, 0m, 4m, 1m, "Maximum smoke effects per registered supported specialist. Zero prevents smoke use; higher allows more effects.");
            AddNumber(group, "FlashbangBudget", "Flashbang Budget", 2m, 0m, 4m, 1m, "Maximum flashbang effects per registered supported specialist. Zero prevents use; higher allows more effects.");
            AddNumber(group, "EquipmentCooldownSeconds", "Equipment Cooldown Seconds", 30m, 10m, 120m, 5m, "Minimum wait between eligible cosmetic equipment effects. Higher reduces effect frequency.");

            group = AddGroup("CombatRealism", "Combat realism");
            AddToggle(group, "EnableCombatRealism", "Enable Combat Realism", true, "Enables pursuit combat parameter adjustments. Performance protection can pause this system.");
            AddToggle(group, "EnableOfficerCoverBehavior", "Enable Officer Cover Behavior", true, "Allows combat parameter adjustments for regular pursuit officers; does not issue cover tasks.");
            AddToggle(group, "EnableSuspectCombatBehavior", "Enable Suspect Combat Behavior", true, "Allows combat parameter adjustments for eligible pursuit suspects.");
            AddToggle(group, "EnableTacticalUnitBehavior", "Enable Tactical Unit Behavior", true, "Allows specialized combat parameters for eligible tactical officers.");
            AddToggle(group, "EnableRealisticAccuracy", "Enable Realistic Accuracy", true, "Enables the configured combat accuracy adjustment logic for eligible peds.");
            AddToggle(group, "EnableCombatAggressionVariation", "Enable Combat Aggression Variation", true, "Varies eligible suspect combat behavior rather than using identical aggression settings.");
            AddNumber(group, "CombatMaxPedsPerScan", "Combat Max Peds Per Scan", 6m, 1m, 12m, 1m, "Maximum peds per combat scan pass. Lower reduces processing; higher covers more peds.");

            group = AddGroup("IntersectionIntelligence", "Intersection intelligence");
            AddToggle(group, "EnableIntersectionIntelligence", "Enable Intersection Intelligence", true, "Enables AI pursuit intersection speed adjustments. Requires police vehicle realism and AI application.");
            AddNumber(group, "IntersectionApproachDistanceMeters", "Intersection Approach Distance Meters", 50m, 15m, 100m, 5m, "Distance used to assess approaching intersections. Higher starts assessment farther away.");
            AddNumber(group, "IntersectionMinSpeedMultiplier", "Intersection Min Speed Multiplier", 0.82m, 0.65m, 1m, 0.01m, "Minimum intersection speed fraction. Lower allows more slowing; 1.0 means no reduction from this factor.");

            group = AddGroup("LawEnforcementVehicleRealism", "Police vehicle realism");
            AddToggle(group, "EnableLawEnforcementVehicleRealism", "Enable Law Enforcement Vehicle Realism", true, "Enables police vehicle profile-based pursuit behavior without replacing handling META files.");
            AddToggle(group, "ApplyToPlayerVehicles", "Apply To Player Vehicles", true, "Controls player-related formation spacing behavior; does not replace player vehicle handling.");
            AddToggle(group, "ApplyToAIVehicles", "Apply To AI Vehicles", true, "Allows AI police vehicles to use profile-based braking, cornering and PIT adjustments.");
            AddToggle(group, "EnableRealisticBraking", "Enable Realistic Braking", true, "Allows profile-based AI braking adjustments when vehicle realism is enabled.");
            AddToggle(group, "EnableWeightBasedPIT", "Enable Weight Based PIT", true, "Allows police vehicle profile weight to influence simulated PIT calculations.");
            AddToggle(group, "EnableRealisticCornering", "Enable Realistic Cornering", true, "Allows profile-based AI cornering adjustments when vehicle realism is enabled.");
            AddToggle(group, "EnableAIHandlingProfiles", "Enable AI Handling Profiles", true, "Enables model-specific AI driving profile adjustments instead of generic behavior.");
            AddToggle(group, "IncludeAddonPoliceVehicles", "Include Addon Police Vehicles", false, "Includes custom police models listed in AddonPoliceVehicleModels in the INI. An empty list adds none.");

            group = AddGroup("VehicleEMP", "Vehicle EMP");
            AddToggle(group, "EnableVehicleEmp", "Enable Vehicle EMP", true, "Enables the configured player vehicle EMP shortcut for eligible pursuit targets.");
            AddToggle(group, "EnableEmpEffects", "Enable EMP Effects", true, "Enables associated simulated EMP effects. Depends on the relevant EMP and degradation processing.");
            AddNumber(group, "EmpRangeMeters", "EMP Range Meters", 28m, 10m, 60m, 2m, "Maximum target distance for the simulated vehicle EMP. Higher increases eligible range.");
            AddNumber(group, "EmpCooldownSeconds", "EMP Cooldown Seconds", 15m, 5m, 60m, 1m, "Minimum wait before another successful EMP activation. Higher reduces frequency.");

            group = AddGroup("SirenControl", "Siren cutoff");
            AddToggle(group, "EnableExitSirenCutoff", "Enable Exit Siren Cutoff", true, "Silences audible player sirens when exiting your cruiser while keeping Code 3 lights active and leaving silent Code 2 cruisers untouched.");
            AddToggle(group, "EnableLegacyElsExitCutoff", "Enable Legacy ELS Exit Cutoff", true, "Sends a single Toggle_SIRN pulse when exiting an audible ELS.asi VCF-configured cruiser.");
            AddToggle(group, "RestoreSirenOnReentry", "Restore Siren On Re-entry", false, "Automatically unmutes non-ELS siren audio when re-entering a Code 3 cruiser silenced on exit.");
            AddToggle(group, "ProtectOccupiedPartnerCruiser", "Protect Occupied Partner Cruiser", true, "Leaves sirens untouched if a Policing Redefined partner remains inside the cruiser.");
            ApplyTheme();
        }

        internal static void Run(Func<bool> active, Keys key, Keys modifier)
        {
            CustomizationMenu current = null;
            // Require a fresh press when entering duty.
            bool held = true;
            try
            {
                while (active())
                {
                    GameFiber.Yield();
                    if (!active()) break;
                    bool down = key != Keys.None && Game.IsKeyDown(key) &&
                        (modifier == Keys.None || Game.IsKeyDown(modifier));
                    bool pressed = down && !held;
                    held = down;
                    if (current != null && !current.Visible) { current.Close(); current = null; }
                    if (current != null || pressed)
                    {
                        var pursuit = Functions.GetActivePursuit();
                        bool blocked = (pursuit != null && Functions.IsPursuitStillRunning(pursuit)) ||
                            NativeFunction.Natives.IS_PAUSE_MENU_ACTIVE<bool>();
                        if (blocked)
                        {
                            if (current != null) { current.Close(); current = null; }
                            if (pressed) Game.DisplayNotification("~y~Apex Tactics:~s~ Customize between pursuits.");
                            continue;
                        }
                    }
                    if (pressed)
                    {
                        if (current != null) { current.Close(); current = null; continue; }
                        if (!UIMenu.IsAnyMenuVisible && !TabView.IsAnyPauseMenuVisible)
                        {
                            try { current = new CustomizationMenu(); current.Open(); }
                            catch (Exception ex)
                            {
                                if (current != null) current.Close();
                                Game.LogTrivial("[ApexTactics] Cannot open customization: " + ex);
                                Game.DisplayNotification("~r~Apex Tactics:~s~ Unable to open settings. See RPH log.");
                                current = null;
                            }
                        }
                    }
                    if (current != null) current._pool.ProcessMenus();
                }
            }
            finally { if (current != null) current.Close(); }
        }

        private bool Visible { get { return _menus.Any(m => m.Visible); } }
        private void ApplyTheme()
        {
            // Keep a single texture for this plugin lifetime; every submenu shares it.
            if (!_bannerAttempted)
            {
                _bannerAttempted = true;
                try
                {
                    string path = Path.GetFullPath(BannerPath);
                    if (File.Exists(path)) _banner = Game.CreateTextureFromFile(path);
                    else Game.LogTrivial("[ApexTactics] Menu banner missing; using red fallback.");
                }
                catch (Exception ex) { Game.LogTrivial("[ApexTactics] Menu banner unavailable: " + ex.Message); }
            }
            foreach (var menu in _menus)
            {
                if (_banner != null) menu.SetBannerType(_banner);
                else menu.SetBannerType(Color.FromArgb(255, 115, 0, 12));
                menu.SubtitleBackgroundColor = Color.FromArgb(240, 30, 4, 8);
                menu.DescriptionSeparatorColor = Color.FromArgb(255, 180, 20, 30);
                foreach (var item in menu.MenuItems)
                {
                    item.BackColor = Color.FromArgb(225, 12, 12, 14);
                    item.ForeColor = Color.White;
                    item.HighlightedBackColor = Color.FromArgb(255, 155, 8, 20);
                    item.HighlightedForeColor = Color.White;
                }
            }
        }

        private void Open()
        {
            if (_banner != null && !_renderSubscribed)
            {
                Game.RawFrameRender += DrawBanners;
                _renderSubscribed = true;
            }
            _root.Visible = true;
        }

        private void DrawBanners(object sender, Rage.GraphicsEventArgs e)
        {
            _pool.DrawBanners(e.Graphics);
        }

        private void Close()
        {
            if (_renderSubscribed)
            {
                Game.RawFrameRender -= DrawBanners;
                _renderSubscribed = false;
            }
            foreach (var m in _menus) m.Visible = false;
        }

        private KeyValuePair<string, UIMenu> AddGroup(string section, string title)
        {
            var menu = new UIMenu("Apex Tactics", title.ToUpperInvariant());
            var link = new UIMenuItem(title, "Adjust settings, then return to the main menu to save.");
            _root.AddItem(link);
            _root.BindMenuToItem(menu, link);
            _menus.Add(menu);
            _pool.Add(menu);
            return new KeyValuePair<string, UIMenu>(section, menu);
        }

        private void AddToggle(KeyValuePair<string, UIMenu> group, string key, string label, bool fallback, string help)
        {
            string id = group.Key + "/" + key;
            bool initial;
            if (!bool.TryParse(_ini.Get(id, fallback.ToString()), out initial)) initial = fallback;
            var item = new UIMenuCheckboxItem(label, initial, help + "\nDefault: " + (fallback ? "On" : "Off") + ". Saved changes apply next duty.");
            item.CheckboxEvent += (sender, value) =>
            {
                if (value == initial) _changes.Remove(id);
                else _changes[id] = value ? "true" : "false";
            };
            group.Value.AddItem(item);
        }

        private void AddNumber(KeyValuePair<string, UIMenu> group, string key, string label,
            decimal fallback, decimal min, decimal max, decimal step, string help)
        {
            string id = group.Key + "/" + key;
            decimal initial;
            if (!decimal.TryParse(_ini.Get(id, Format(fallback)), NumberStyles.Float, CultureInfo.InvariantCulture, out initial))
                initial = fallback;
            // Preserve an existing custom value even if it is not one of our presets.
            var values = new SortedSet<decimal> { initial };
            for (decimal n = min; n <= max; n += step) values.Add(n);
            var rawValues = values.ToArray();
            var options = rawValues.Select(n => DisplayValue(key, n)).ToArray();
            string description = help + "\nDefault: " + DisplayValue(key, fallback) + ". Menu range: " + DisplayValue(key, min) + " - " + DisplayValue(key, max) + ". Step: " + DisplayValue(key, step) + ".";
            if (initial < min || initial > max) description += " Existing custom value retained.";
            var item = new UIMenuListScrollerItem<string>(label, description, options);
            item.SelectedItem = DisplayValue(key, initial);
            item.IndexChanged += (sender, oldIndex, newIndex) =>
            {
                string value = Format(rawValues[newIndex]);
                if (value == Format(initial)) _changes.Remove(id);
                else _changes[id] = value;
            };
            group.Value.AddItem(item);
        }

        private static string DisplayValue(string key, decimal value)
        {
            if (key.EndsWith("Meters", StringComparison.Ordinal)) return Format(value) + " m";
            if (key.EndsWith("Mph", StringComparison.Ordinal)) return Format(value) + " MPH";
            if (key.EndsWith("Seconds", StringComparison.Ordinal)) return Format(value) + " sec";
            if (key.EndsWith("Degrees", StringComparison.Ordinal)) return Format(value) + " deg";
            if (key.EndsWith("Percent", StringComparison.Ordinal)) return Format(value) + "%";
            if (key == "CornerSlowdownFactor" || key == "IntersectionMinSpeedMultiplier") return Format(value * 100m) + "%";
            if (key == "LowFpsThreshold") return Format(value) + " FPS";
            if (key == "PitDisableEngineHealthThreshold") return Format(value) + " HP units";
            return Format(value);
        }

        private static string Format(decimal value) { return value.ToString("0.############################", CultureInfo.InvariantCulture); }

        private decimal EffectiveNumber(string id, decimal fallback)
        {
            string text;
            decimal value;
            if (!_changes.TryGetValue(id, out text)) text = _ini.Get(id, Format(fallback));
            return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        private void Save()
        {
            try
            {
                if (_changes.Count == 0) { Game.DisplayNotification("Apex Tactics: No settings changed."); Close(); return; }
                if ((_changes.ContainsKey("SmartPIT/MinPitSpeedMph") || _changes.ContainsKey("SmartPIT/MaxPitSpeedMph")) &&
                    EffectiveNumber("SmartPIT/MinPitSpeedMph", 28m) >= EffectiveNumber("SmartPIT/MaxPitSpeedMph", 58m))
                {
                    Game.DisplayNotification("~r~Apex Tactics:~s~ Maximum PIT speed must exceed minimum.");
                    return;
                }
                _ini.Save(_changes);
                Game.DisplayNotification("~g~Apex Tactics settings saved.~s~ Go off duty and back on duty to apply.");
                Close();
            }
            catch (Exception ex)
            {
                Game.LogTrivial("[ApexTactics] Settings save failed: " + ex);
                Game.DisplayNotification("~r~Apex Tactics:~s~ Save failed. INI unchanged; reopen menu if edited externally.");
            }
        }

        // Edit only explicitly changed keys; retain comments, sections and other settings.
        private sealed class IniSnapshot
        {
            private readonly string _path, _original;
            private readonly Encoding _encoding;
            private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private static readonly Regex Section = new Regex(@"^\s*\[([^\]]+)\]\s*(?:[;#].*)?$");
            private static readonly Regex Entry = new Regex(@"^(\s*([^;#=\s]+)\s*=\s*)([^;#]*?)(\s*(?:[;#].*)?)$");

            internal IniSnapshot(string path)
            {
                _path = Path.GetFullPath(path);
                using (var reader = new StreamReader(_path, Encoding.UTF8, true))
                {
                    _original = reader.ReadToEnd();
                    _encoding = reader.CurrentEncoding;
                }
                string section = "";
                foreach (string line in Split(_original))
                {
                    var s = Section.Match(line);
                    if (s.Success) { section = s.Groups[1].Value; continue; }
                    var e = Entry.Match(line);
                    if (e.Success && section.Length > 0)
                    {
                        string id = section + "/" + e.Groups[2].Value;
                        if (_values.ContainsKey(id)) throw new InvalidDataException("Duplicate INI key: " + id);
                        _values[id] = e.Groups[3].Value.Trim();
                    }
                }
            }

            internal string Get(string id, string fallback)
            {
                string value;
                return _values.TryGetValue(id, out value) ? value : fallback;
            }

            private static string[] Split(string text) { return Regex.Split(text, "\r\n|\n|\r"); }

            internal void Save(Dictionary<string, string> changes)
            {
                if (!string.Equals(File.ReadAllText(_path), _original, StringComparison.Ordinal))
                    throw new IOException("INI changed since menu opened.");
                string newline = _original.Contains("\r\n") ? "\r\n" : "\n";
                var lines = new List<string>();
                var remaining = new Dictionary<string, string>(changes, StringComparer.OrdinalIgnoreCase);
                string section = "";
                Action flush = () =>
                {
                    foreach (var pair in remaining.Where(p => p.Key.StartsWith(section + "/", StringComparison.OrdinalIgnoreCase)).ToArray())
                    {
                        lines.Add(pair.Key.Substring(pair.Key.IndexOf('/') + 1) + "=" + pair.Value);
                        remaining.Remove(pair.Key);
                    }
                };
                foreach (string line in Split(_original))
                {
                    var s = Section.Match(line);
                    if (s.Success)
                    {
                        if (section.Length > 0) flush();
                        section = s.Groups[1].Value;
                        lines.Add(line);
                        continue;
                    }
                    var e = Entry.Match(line);
                    string id = section + "/" + e.Groups[2].Value, value;
                    if (e.Success && remaining.TryGetValue(id, out value))
                    {
                        lines.Add(e.Groups[1].Value + value + e.Groups[4].Value);
                        remaining.Remove(id);
                    }
                    else lines.Add(line);
                }
                if (section.Length > 0) flush();
                foreach (var group in remaining.GroupBy(p => p.Key.Substring(0, p.Key.IndexOf('/')), StringComparer.OrdinalIgnoreCase))
                {
                    lines.Add("");
                    lines.Add("[" + group.Key + "]");
                    foreach (var pair in group) lines.Add(pair.Key.Substring(pair.Key.IndexOf('/') + 1) + "=" + pair.Value);
                }
                string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, string.Join(newline, lines), _encoding);
                    if (!string.Equals(File.ReadAllText(_path), _original, StringComparison.Ordinal))
                        throw new IOException("INI changed during save.");
                    File.Replace(temp, _path, null);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }
}
