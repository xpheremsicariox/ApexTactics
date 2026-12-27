using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ApexCommon;
using Rage;

namespace ApexTactics
{
    /// <summary>
    /// Duty-wide player siren cutoff on vehicle exit.
    /// Preserves Code 3 emergency lighting, protects already-silent Code 2 cruisers,
    /// respects Policing Redefined partners, and delegates to ApexCommon.ElsCompatibilityBridge when present.
    /// </summary>
    internal static class SirenCutoffController
    {
        private static Vehicle _trackedCruiser;
        private static bool _wasNativeAudibleCode3;
        private static bool _wasElsToneAudible;
        private static bool _exitCutoffProcessed;
        private static bool _silencedByCurrentExit;

        private static bool _prevToggleDown, _prevT2Down, _prevT3Down, _prevT4Down;

        // Cached optional bindings into ApexCommon (works seamlessly with both v1.6.0 and updated ApexCommon builds)
        private static bool _bridgesBound;
        private static Action _bridgeInit;
        private static Func<Vehicle, bool> _bridgeIsElsVehicle;
        private static Func<Vehicle, bool, bool, bool> _bridgeTrySilenceExit;
        private static PropertyInfo _bridgeToggleKeyProp;
        private static Func<Ped, bool> _bridgeIsPrPartner;

        // Self-contained fallback VCF cache if running against an older ApexCommon.dll build
        private static bool _localElsProbed;
        private static bool _localElsAsiPresent;
        private static Keys _localElsToggleKey = Keys.D1;
        private static readonly HashSet<uint> LocalElsModelHashes = new HashSet<uint>();

        internal static void Initialize()
        {
            Reset();
            BindSharedBridges();
            if (_bridgeInit != null)
            {
                SafeExecution.TryInvoke("ElsCompatibilityBridge.Init", _bridgeInit);
            }
            else
            {
                ProbeLocalElsFallback();
            }
        }

        internal static void Update()
        {
            if (!Main.EnableExitSirenCutoff) return;

            Ped player = Game.LocalPlayer.Character;
            if (!SafeExecution.IsValidEntity(player) || player.IsDead) return;

            Vehicle seated = NativeSafe.GetSeatedCruiserSafe(player, allowFrontPassenger: false);
            if (SafeExecution.IsValidEntity(seated) && seated.HasSiren)
            {
                bool isElsCar = IsElsControlled(seated);

                // Optional restore when re-entering a non-ELS cruiser silenced during the last exit
                if (_trackedCruiser == seated && _silencedByCurrentExit && Main.RestoreSirenOnReentry && seated.IsSirenOn)
                {
                    if (!isElsCar)
                    {
                        NativeSafe.SetVanillaSirenMuted(seated, false);
                    }
                }

                if (_trackedCruiser != seated)
                {
                    _trackedCruiser = seated;
                    _wasElsToneAudible = false;
                }

                _exitCutoffProcessed = false;
                _silencedByCurrentExit = false;

                if (isElsCar)
                {
                    TrackElsDriverToneKeys(seated);
                    _wasNativeAudibleCode3 = false;
                }
                else
                {
                    // Code 3 = lights ON + not muted; Code 2 = lights ON + already muted (protected)
                    _wasNativeAudibleCode3 = seated.IsSirenOn && !seated.IsSirenSilent;
                    _wasElsToneAudible = false;
                }
                return;
            }

            // Player has stepped out or started exiting the driver seat
            if (!_exitCutoffProcessed && SafeExecution.IsValidEntity(_trackedCruiser))
            {
                _exitCutoffProcessed = true;

                // Never cut sirens if an AI officer or Policing Redefined partner is driving or holding the cruiser
                if (HasActiveDriverOrProtectedPartner(_trackedCruiser, player))
                    return;

                if (_trackedCruiser.IsSirenOn)
                {
                    bool allowElsPulse = Main.EnableLegacyElsExitCutoff && _wasElsToneAudible;
                    _silencedByCurrentExit = TrySilenceOnExit(_trackedCruiser, _wasNativeAudibleCode3, allowElsPulse);

                    if (_silencedByCurrentExit)
                    {
                        _wasNativeAudibleCode3 = false;
                        _wasElsToneAudible = false;
                    }
                }
            }
        }

        private static bool HasActiveDriverOrProtectedPartner(Vehicle cruiser, Ped player)
        {
            try
            {
                Ped driver = cruiser.Driver;
                if (SafeExecution.IsValidEntity(driver) && driver != player)
                    return true;

                if (Main.ProtectOccupiedPartnerCruiser)
                {
                    foreach (Ped occupant in cruiser.Occupants)
                    {
                        if (!SafeExecution.IsValidEntity(occupant) || occupant == player) continue;
                        if (IsPolicingRedefinedPartner(occupant)) return true;
                    }
                }
            }
            catch (ThreadAbortException) { throw; }
            catch { }
            return false;
        }

        private static void TrackElsDriverToneKeys(Vehicle cruiser)
        {
            if (!cruiser.IsSirenOn)
            {
                _wasElsToneAudible = false;
            }

            Keys toggleKey = GetActiveElsToggleKey();
            bool toggle = Game.IsKeyDownRightNow(toggleKey);
            bool t2 = Game.IsKeyDownRightNow(Keys.D2);
            bool t3 = Game.IsKeyDownRightNow(Keys.D3);
            bool t4 = Game.IsKeyDownRightNow(Keys.D4);

            if (cruiser.IsSirenOn)
            {
                if (toggle && !_prevToggleDown)
                    _wasElsToneAudible = !_wasElsToneAudible;
                else if ((t2 && !_prevT2Down) || (t3 && !_prevT3Down) || (t4 && !_prevT4Down))
                    _wasElsToneAudible = true;
            }

            _prevToggleDown = toggle;
            _prevT2Down = t2;
            _prevT3Down = t3;
            _prevT4Down = t4;
        }

        private static void BindSharedBridges()
        {
            if (_bridgesBound) return;
            _bridgesBound = true;

            try
            {
                Assembly commonAsm = typeof(ApexSuiteBus).Assembly;
                Type elsBridge = commonAsm.GetType("ApexCommon.ElsCompatibilityBridge", false);
                if (elsBridge != null)
                {
                    MethodInfo init = elsBridge.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static,
                        null, Type.EmptyTypes, null);
                    MethodInfo isEls = elsBridge.GetMethod("IsElsControlledVehicle", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Vehicle) }, null);
                    MethodInfo silence = elsBridge.GetMethod("TrySilencePlayerVehicleOnExit", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Vehicle), typeof(bool), typeof(bool) }, null);
                    _bridgeToggleKeyProp = elsBridge.GetProperty("LegacySirenToggleKey", BindingFlags.Public | BindingFlags.Static);

                    if (init != null) _bridgeInit = (Action)init.CreateDelegate(typeof(Action));
                    if (isEls?.ReturnType == typeof(bool))
                        _bridgeIsElsVehicle = (Func<Vehicle, bool>)isEls.CreateDelegate(typeof(Func<Vehicle, bool>));
                    if (silence?.ReturnType == typeof(bool))
                        _bridgeTrySilenceExit = (Func<Vehicle, bool, bool, bool>)silence.CreateDelegate(typeof(Func<Vehicle, bool, bool, bool>));
                }

                MethodInfo prPartner = typeof(PolicingRedefinedBridge).GetMethod("IsPedPartner",
                    BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Ped) }, null);
                if (prPartner?.ReturnType == typeof(bool))
                {
                    _bridgeIsPrPartner = (Func<Ped, bool>)prPartner.CreateDelegate(typeof(Func<Ped, bool>));
                }
            }
            catch (ThreadAbortException) { throw; }
            catch (Exception ex)
            {
                Game.LogTrivial("[ApexTactics] Shared ELS/PR bridge bind fallback: " + ex.GetType().Name);
            }
        }

        private static bool IsPolicingRedefinedPartner(Ped ped)
        {
            BindSharedBridges();
            if (_bridgeIsPrPartner != null)
            {
                try { return _bridgeIsPrPartner(ped); }
                catch (ThreadAbortException) { throw; }
                catch { return false; }
            }

            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (!string.Equals(asm.GetName().Name, "PolicingRedefined", StringComparison.OrdinalIgnoreCase))
                        continue;
                    Type api = asm.GetType("PolicingRedefined.API.BackupAPI", false);
                    MethodInfo m = api?.GetMethod("IsPedPartner", BindingFlags.Public | BindingFlags.Static,
                        null, new[] { typeof(Ped) }, null);
                    if (m?.ReturnType == typeof(bool))
                    {
                        _bridgeIsPrPartner = (Func<Ped, bool>)m.CreateDelegate(typeof(Func<Ped, bool>));
                        return _bridgeIsPrPartner(ped);
                    }
                }
            }
            catch (ThreadAbortException) { throw; }
            catch { }
            return false;
        }

        private static bool IsElsControlled(Vehicle vehicle)
        {
            BindSharedBridges();
            if (_bridgeIsElsVehicle != null)
            {
                try { return _bridgeIsElsVehicle(vehicle); }
                catch (ThreadAbortException) { throw; }
                catch { return false; }
            }

            ProbeLocalElsFallback();
            if (!_localElsAsiPresent || !SafeExecution.IsValidEntity(vehicle)) return false;
            try { return LocalElsModelHashes.Count > 0 && LocalElsModelHashes.Contains(vehicle.Model.Hash); }
            catch { return false; }
        }

        private static Keys GetActiveElsToggleKey()
        {
            if (_bridgeToggleKeyProp != null)
            {
                try
                {
                    object val = _bridgeToggleKeyProp.GetValue(null, null);
                    if (val is Keys k && k != Keys.None) return k;
                }
                catch { }
            }
            return _localElsToggleKey;
        }

        private static bool TrySilenceOnExit(Vehicle vehicle, bool wasNativeCode3Audible, bool wasElsToneAudible)
        {
            BindSharedBridges();
            if (_bridgeTrySilenceExit != null)
            {
                try { return _bridgeTrySilenceExit(vehicle, wasNativeCode3Audible, wasElsToneAudible); }
                catch (ThreadAbortException) { throw; }
                catch { return false; }
            }

            // Local fallback matching ApexCommon.ElsCompatibilityBridge semantics
            if (!SafeExecution.IsValidEntity(vehicle) || !vehicle.IsSirenOn) return false;

            if (IsElsControlled(vehicle))
            {
                NativeSafe.SetVanillaSirenMuted(vehicle, true);
                if (wasElsToneAudible && IsGameForeground())
                {
                    PulseKeyOnFiber(_localElsToggleKey);
                    return true;
                }
                return false;
            }

            if (!wasNativeCode3Audible || vehicle.IsSirenSilent) return false;
            NativeSafe.SetVanillaSirenMuted(vehicle, true);
            return true;
        }

        private static void ProbeLocalElsFallback()
        {
            if (_localElsProbed) return;
            _localElsProbed = true;
            LocalElsModelHashes.Clear();

            try
            {
                string root = AppDomain.CurrentDomain.BaseDirectory;
                _localElsAsiPresent = File.Exists(Path.Combine(root, "ELS.asi"));
                if (!_localElsAsiPresent) return;

                string elsDir = Path.Combine(root, "ELS");
                if (Directory.Exists(elsDir))
                {
                    foreach (string xml in Directory.EnumerateFiles(elsDir, "*.xml", SearchOption.AllDirectories))
                    {
                        string model = Path.GetFileNameWithoutExtension(xml);
                        if (!string.IsNullOrWhiteSpace(model))
                            LocalElsModelHashes.Add(Game.GetHashKey(model.Trim()));
                    }
                }

                string ini = Path.Combine(root, "ELS.ini");
                if (File.Exists(ini) && new FileInfo(ini).Length <= 512 * 1024)
                {
                    foreach (string raw in File.ReadAllLines(ini))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line.StartsWith("//") || line.StartsWith(";") || line.StartsWith("["))
                            continue;
                        int slash = line.IndexOf("//", StringComparison.Ordinal);
                        if (slash >= 0) line = line.Substring(0, slash).Trim();
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        if (line.Substring(0, eq).Trim().Equals("Toggle_SIRN", StringComparison.OrdinalIgnoreCase) &&
                            int.TryParse(line.Substring(eq + 1).Trim(), out int vk) && vk > 0 && vk < 256)
                        {
                            _localElsToggleKey = (Keys)vk;
                            break;
                        }
                    }
                }
            }
            catch (ThreadAbortException) { throw; }
            catch { }
        }

        private static bool IsGameForeground()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;
                GetWindowThreadProcessId(hwnd, out uint pid);
                using (Process current = Process.GetCurrentProcess())
                    return pid == (uint)current.Id;
            }
            catch { return false; }
        }

        private static void PulseKeyOnFiber(Keys key)
        {
            byte vk = (byte)((int)key & 0xFF);
            byte scan = (byte)MapVirtualKey(vk, 0);

            GameFiber.StartNew(() =>
            {
                try
                {
                    keybd_event(vk, scan, 0, UIntPtr.Zero);
                    GameFiber.Sleep(35);
                    keybd_event(vk, scan, 0x0002u, UIntPtr.Zero);
                }
                catch (ThreadAbortException) { throw; }
                catch { }
            }, "ApexTactics.ElsSirenCutoff");
        }

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        internal static void Reset()
        {
            _trackedCruiser = null;
            _wasNativeAudibleCode3 = false;
            _wasElsToneAudible = false;
            _exitCutoffProcessed = false;
            _silencedByCurrentExit = false;
            _prevToggleDown = _prevT2Down = _prevT3Down = _prevT4Down = false;
        }
    }
}
