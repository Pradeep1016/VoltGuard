using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VoltGuard
{
    public class PowerEngine
    {
        // Standard Windows Power Plan GUIDs (DC = battery only, never alters AC plugged-in!)
        private const string SUB_PROCESSOR = "54533251-82be-4824-96c1-47b60b740d00";
        private const string SETTING_PERFBOOSTMODE = "be337238-0d82-4146-a960-4f3749d470c7"; // 0=Disabled, 1=Enabled, 2=Aggressive, 3=Efficient
        private const string SETTING_PROCTHROTTLEMAX = "bc5038f7-23e0-4960-96da-33abaf5935ec"; // 0..100 %
        private const string SETTING_PROCTHROTTLEMIN = "893dee8e-2bef-41e0-89c6-b55d0929964c"; // 0..100 %
        private const string SETTING_PERFEPP = "36687f9e-e3a5-4dbf-b1dc-15eb381c6863"; // 0=Perf, 100=Max Energy Saving

        private const string SUB_PCIEXPRESS = "501a4d13-42af-4429-9fd1-a8218c268e20";
        private const string SETTING_PCIE_ASPM = "ee12f906-d277-404b-b6da-e5fa1a576df5"; // 2=Maximum Power Savings

        private const string SUB_WIRELESS = "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1";
        private const string SETTING_WIFI_PWR = "12bbebe6-58d6-4636-95bb-3217ef867c1a"; // 3=Maximum Power Saving

        private const string SUB_USB = "2a737441-1930-4402-8d77-b2bebba308a3";
        private const string SETTING_USB_SUSPEND = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226"; // 1=Enabled

        private const string SUB_VIDEO = "7516b95f-f776-4464-8c53-06167f40cc99";
        private const string SETTING_VIDEO_IDLE = "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e"; // seconds

        private const string SUB_ENERGYSAVER = "de830923-a562-41af-a086-e3a2c6bad2da";
        private const string SETTING_ES_THRESHOLD = "e69653ca-cf7f-4f05-aa73-cb833fa90ad4"; // 0..100 % battery

        private const string SETTING_PROCFREQMAX = "75b0ae3f-bce0-45a7-8c89-c9611c25e100"; // MHz (0 = uncapped)
        private const string SETTING_CPMINCORES = "0cc5b647-c1df-4637-891a-dec35c318583";  // % min unparked cores
        private const string SETTING_CPMAXCORES = "ea062031-0e34-4ff1-9b6d-eb1059334028";  // % max unparked cores
        private const string SETTING_IDLE_DEMOTE = "4b92d758-5a24-4851-a470-815d78aee119"; // % C-state demote
        private const string SETTING_IDLE_PROMOTE = "7b224883-b3cc-4d79-819f-8374152cbe7c";// % C-state promote
        private const string SETTING_DEC_POL = "40fbefc7-2e9d-4d25-a185-0cfd8574bac6";     // 1 = Rocket drop
        private const string SETTING_TIME_CHECK = "4d2b0152-7d5c-498b-88e2-34345392a2c5";  // ms interval
        private const string SETTING_ALLOW_THROT = "3b04d4fd-1cc7-4f23-ab1c-d1337819c4bb"; // 1 = Allow throttle states

        private const string SUB_DISK = "0012ee47-9041-4b5d-9b77-535fba8b1442";
        private const string SETTING_NVME_LPM = "0b2d69d7-a2a1-449c-9680-f91c70521c60";    // 2 = HIPM+DIPM
        private const string SETTING_DISK_IDLE = "6738e2c4-e8a5-4a42-b16a-e040e769756e";   // seconds

        private const string SUB_MULTIMEDIA = "9596fb26-9850-41fd-ac3e-f7c3c00afd4b";
        private const string SETTING_VIDEO_QUAL = "34c7b99f-9a6d-4b3c-8dc7-b6693b78cef4";  // 0 = power saving

        private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        private OriginalState _snapshot;
        private bool _isDimmed = false;
        private int _preDimBrightness = -1;
        private int _lastAppliedRefresh = -1;
        private int _cachedRefreshRate = -1;
        private bool _focusPaused = false;
        private string _focusReason = "";
        private PowerProfile _currentProfile = PowerProfile.Normal;

        public OriginalState Snapshot { get { return _snapshot; } }
        public bool IsDimmed { get { return _isDimmed; } }
        public bool IsFocusPaused { get { return _focusPaused; } }
        public string FocusReason { get { return _focusReason; } }
        public PowerProfile CurrentProfile { get { return _currentProfile; } }

        public PowerEngine()
        {
            _snapshot = SettingsStore.LoadSnapshot();
        }

        public bool HasPendingRestore()
        {
            return _snapshot != null && _snapshot.HasSnapshot;
        }

        public void EnsureSnapshot()
        {
            if (_snapshot != null && _snapshot.HasSnapshot) return;

            OriginalState s = new OriginalState();
            s.ActiveSchemeGuid = GetActiveSchemeGuid();
            s.OrigBoostModeDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_PERFBOOSTMODE);
            s.OrigMaxCpuDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMAX);
            s.OrigMinCpuDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMIN);
            s.OrigEppDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_PERFEPP);
            s.OrigPcieAspmDc = QueryPowerSettingDc(SUB_PCIEXPRESS, SETTING_PCIE_ASPM);
            s.OrigWifiPowerDc = QueryPowerSettingDc(SUB_WIRELESS, SETTING_WIFI_PWR);
            s.OrigUsbSuspendDc = QueryPowerSettingDc(SUB_USB, SETTING_USB_SUSPEND);
            s.OrigScreenOffTimeoutDc = QueryPowerSettingDc(SUB_VIDEO, SETTING_VIDEO_IDLE);
            s.OrigEnergySaverThresholdDc = QueryPowerSettingDc(SUB_ENERGYSAVER, SETTING_ES_THRESHOLD);
            s.OrigOverlayGuid = NativeMethods.GetActiveOverlayGuidString();
            s.OrigFreqMaxDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_PROCFREQMAX);
            s.OrigCpMinCoresDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_CPMINCORES);
            s.OrigCpMaxCoresDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_CPMAXCORES);
            s.OrigNvmeLpmDc = QueryPowerSettingDc(SUB_DISK, SETTING_NVME_LPM);
            s.OrigVideoQualDc = QueryPowerSettingDc(SUB_MULTIMEDIA, SETTING_VIDEO_QUAL);
            s.OrigDiskIdleDc = QueryPowerSettingDc(SUB_DISK, SETTING_DISK_IDLE);
            s.OrigIdleDemoteDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_DEMOTE);
            s.OrigIdlePromoteDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_PROMOTE);
            s.OrigDecPolDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_DEC_POL);
            s.OrigTimeCheckDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_TIME_CHECK);
            s.OrigAllowThrotDc = QueryPowerSettingDc(SUB_PROCESSOR, SETTING_ALLOW_THROT);
            s.OrigAnimations = NativeMethods.GetClientAreaAnimations();

            int w, h, hz;
            if (GetCurrentDisplayMode(out w, out h, out hz))
            {
                s.OrigDisplayWidth = w;
                s.OrigDisplayHeight = h;
                s.OrigRefreshRate = hz;
                _cachedRefreshRate = hz;
            }

            s.OrigBrightness = GetBrightness();
            s.OrigTransparency = GetTransparency();
            s.HasSnapshot = true;

            _snapshot = s;
            SettingsStore.SaveSnapshot(_snapshot);
            SettingsStore.Log(string.Format("Snapshot saved: boost={0}, maxCpu={1}, freqMax={2}, cpMax={3}, epp={4}, esThr={5}, anim={6}, hz={7}, bright={8}, trans={9}",
                s.OrigBoostModeDc, s.OrigMaxCpuDc, s.OrigFreqMaxDc, s.OrigCpMaxCoresDc, s.OrigEppDc, s.OrigEnergySaverThresholdDc, s.OrigAnimations, s.OrigRefreshRate, s.OrigBrightness, s.OrigTransparency));
        }

        public PowerActionResult ApplyProfile(PowerProfile profile, AppSettings settings, bool onAcPower)
        {
            PowerActionResult res = new PowerActionResult();
            _currentProfile = profile;

            if (profile == PowerProfile.Normal)
            {
                RestoreOriginalSettings();
                res.ActiveRefreshRate = GetCurrentRefreshRate();
                res.Summary = "Original Windows settings restored";
                return res;
            }

            EnsureSnapshot();
            RestoreDimIfNeeded();

            int boostMode = 0;       // 0=Disabled (stops voltage spikes)
            int maxCpu = 78;
            int minCpu = 5;
            int epp = 75;
            int freqMaxMhz = 0;      // 0=uncapped
            int cpMinCores = 0;      // allow unused cores to park
            int cpMaxCores = 100;
            int diskIdleSec = 180;
            int videoQual = 1;
            int targetBright = settings.BrightnessEco;
            int screenTimeoutSec = 180;
            bool dropRefresh = settings.EnableRefreshRateSwitch;
            bool cutVisuals = false;

            // Scale MHz ceiling dynamically from this laptop's actual base clock (works universally on Intel/AMD/ARM)
            int baseMhz = GetCpuBaseMhz();
            int deepMhz = baseMhz > 0 ? Math.Max(1000, Math.Min(2200, (int)Math.Round(baseMhz * 0.74))) : 1550;
            int ultraMhz = baseMhz > 0 ? Math.Max(800, Math.Min(1600, (int)Math.Round(baseMhz * 0.55))) : 1150;

            if (profile == PowerProfile.Eco)
            {
                boostMode = 0;
                maxCpu = 78;
                minCpu = 5;
                epp = 75;
                freqMaxMhz = 0;
                cpMinCores = 0;
                cpMaxCores = 100;
                diskIdleSec = 120;
                videoQual = 0;
                targetBright = settings.BrightnessEco;
                screenTimeoutSec = 180;
                cutVisuals = false;
            }
            else if (profile == PowerProfile.Deep)
            {
                boostMode = 0;
                maxCpu = 55;
                minCpu = 5;
                epp = 95;
                freqMaxMhz = deepMhz;
                cpMinCores = 0;
                cpMaxCores = 75;     // Park 25% of cores
                diskIdleSec = 60;
                videoQual = 0;
                targetBright = settings.BrightnessDeep;
                screenTimeoutSec = 120;
                cutVisuals = settings.EnableVisualEffectsCut;
            }
            else if (profile == PowerProfile.Ultra)
            {
                boostMode = 0;
                maxCpu = 35;
                minCpu = 5;
                epp = 100;
                freqMaxMhz = ultraMhz;
                cpMinCores = 0;
                cpMaxCores = 50;     // Park 50% of cores
                diskIdleSec = 20;
                videoQual = 0;
                targetBright = settings.BrightnessUltra;
                screenTimeoutSec = 60;
                cutVisuals = settings.EnableVisualEffectsCut;
            }

            // Apply DC power settings (battery only - leaves AC untouched!)
            res.BoostControlled = SetPowerSettingDc(SUB_PROCESSOR, SETTING_PERFBOOSTMODE, boostMode);
            res.MaxCpuControlled = SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMAX, maxCpu);
            SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMIN, minCpu);
            res.EppControlled = SetPowerSettingDc(SUB_PROCESSOR, SETTING_PERFEPP, epp);
            SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCFREQMAX, freqMaxMhz);
            SetPowerSettingDc(SUB_PROCESSOR, SETTING_CPMINCORES, cpMinCores);
            SetPowerSettingDc(SUB_PROCESSOR, SETTING_CPMAXCORES, cpMaxCores);

            // C-state residency, rocket frequency drop, and timer-check tuning (research-backed)
            if (profile == PowerProfile.Ultra)
            {
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_DEMOTE, 5);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_PROMOTE, 90);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_DEC_POL, 1);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_TIME_CHECK, 100);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_ALLOW_THROT, 1);
            }
            else if (profile == PowerProfile.Deep)
            {
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_DEMOTE, 10);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_PROMOTE, 75);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_DEC_POL, 1);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_TIME_CHECK, 60);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_ALLOW_THROT, 1);
            }
            else
            {
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_DEMOTE, 15);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_PROMOTE, 60);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_DEC_POL, 1);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_TIME_CHECK, 45);
                SetPowerSettingDc(SUB_PROCESSOR, SETTING_ALLOW_THROT, 2);
            }

            // Peripheral, NVMe & media power savings on battery
            SetPowerSettingDc(SUB_PCIEXPRESS, SETTING_PCIE_ASPM, 2);
            SetPowerSettingDc(SUB_WIRELESS, SETTING_WIFI_PWR, 3);
            SetPowerSettingDc(SUB_USB, SETTING_USB_SUSPEND, 1);
            SetPowerSettingDc(SUB_DISK, SETTING_NVME_LPM, 2);
            SetPowerSettingDc(SUB_DISK, SETTING_DISK_IDLE, diskIdleSec);
            SetPowerSettingDc(SUB_MULTIMEDIA, SETTING_VIDEO_QUAL, videoQual);
            SetPowerSettingDc(SUB_VIDEO, SETTING_VIDEO_IDLE, screenTimeoutSec);

            // Engage Windows 11 native Energy Saver immediately in Deep/Ultra
            if (!onAcPower && (profile == PowerProfile.Deep || profile == PowerProfile.Ultra))
            {
                SetPowerSettingDc(SUB_ENERGYSAVER, SETTING_ES_THRESHOLD, 100);
            }
            else if (_snapshot.OrigEnergySaverThresholdDc >= 0)
            {
                SetPowerSettingDc(SUB_ENERGYSAVER, SETTING_ES_THRESHOLD, _snapshot.OrigEnergySaverThresholdDc);
            }

            RunPowerCfg("/setactive SCHEME_CURRENT");

            // Also engage Windows 10/11 "Best Power Efficiency" overlay
            if (!onAcPower)
            {
                NativeMethods.SetActiveOverlayGuid(NativeMethods.OVERLAY_POWER_EFFICIENCY);
            }

            // Check fullscreen / presentation / active media before altering display or visuals
            string focusReasonCode = "";
            bool pauseVisual = settings.PauseOnFullscreenOrMedia && IsUserInFocusActivity(out focusReasonCode, out _focusReason);
            bool pauseRefresh = pauseVisual && focusReasonCode != "audio";
            _focusPaused = pauseVisual;

            if (!pauseRefresh)
            {
                // Refresh rate drop (only if > 60Hz and 60Hz is actually supported)
                if (dropRefresh && !onAcPower)
                {
                    int curHz = GetCurrentRefreshRate();
                    if (curHz > 60)
                    {
                        if (TrySetRefreshRate(60))
                        {
                            res.RefreshRateChanged = true;
                            _lastAppliedRefresh = 60;
                        }
                    }
                }
                else if (_lastAppliedRefresh > 0 && _snapshot.OrigRefreshRate > 60)
                {
                    TrySetRefreshRate(_snapshot.OrigRefreshRate);
                    _lastAppliedRefresh = -1;
                }
            }

            if (!pauseVisual && !onAcPower)
            {
                // Brightness cap (only lower, never blind or raise a dimmer user screen!)
                int curBright = GetBrightness();
                if (curBright > targetBright && curBright >= 0)
                {
                    res.BrightnessChanged = SetBrightness(targetBright);
                }

                // Transparency & Windows animations toggle (stops GPU wake-ups)
                if (cutVisuals)
                {
                    if (GetTransparency() != 0)
                    {
                        res.VisualEffectsChanged = SetTransparency(0);
                    }
                    if (NativeMethods.GetClientAreaAnimations() != 0)
                    {
                        NativeMethods.SetClientAreaAnimations(false);
                    }
                }
                else
                {
                    if (_snapshot.OrigTransparency >= 0 && GetTransparency() != _snapshot.OrigTransparency)
                    {
                        SetTransparency(_snapshot.OrigTransparency);
                    }
                    if (_snapshot.OrigAnimations >= 0 && NativeMethods.GetClientAreaAnimations() != _snapshot.OrigAnimations)
                    {
                        NativeMethods.SetClientAreaAnimations(_snapshot.OrigAnimations == 1);
                    }
                }
            }
            else if (pauseVisual)
            {
                res.IsPausedForFocus = true;
                res.FocusReason = _focusReason;
            }

            _cachedRefreshRate = GetCurrentRefreshRate();
            res.ActiveRefreshRate = _cachedRefreshRate;
            res.Summary = string.Format("{0} active (Max CPU {1}%, Boost Off)",
                ProfileHelper.ToDisplayName(profile), maxCpu);
            return res;
        }

        public void UpdateSmartIdleAndFocus(PowerProfile profile, AppSettings settings, bool onAcPower)
        {
            if (profile == PowerProfile.Normal || onAcPower)
            {
                RestoreDimIfNeeded();
                _focusPaused = false;
                _focusReason = "";
                return;
            }

            string reason = "";
            bool inFocus = settings.PauseOnFullscreenOrMedia && IsUserInFocusActivity(out reason, out _focusReason);
            bool inFullscreenOrPres = inFocus && reason != "audio";
            _focusPaused = inFocus;

            // If user entered fullscreen movie/presentation/game, restore refresh rate if we dropped it
            if (inFullscreenOrPres)
            {
                RestoreDimIfNeeded();
                if (_lastAppliedRefresh > 0 && _snapshot != null && _snapshot.OrigRefreshRate > 60)
                {
                    TrySetRefreshRate(_snapshot.OrigRefreshRate);
                    _lastAppliedRefresh = -1;
                }
                return;
            }

            if (inFocus)
            {
                // Active audio/video playback: keep screen awake without flickering refresh rate
                RestoreDimIfNeeded();
                return;
            }

            // Re-apply 60Hz if user left fullscreen and option is on
            if (settings.EnableRefreshRateSwitch && _lastAppliedRefresh < 0)
            {
                int curHz = GetCurrentRefreshRate();
                if (curHz > 60 && TrySetRefreshRate(60))
                {
                    _lastAppliedRefresh = 60;
                }
            }

            // Smart idle dimming (never interrupts active typing/mouse/video/presentation!)
            if (settings.EnableIdleDim)
            {
                int idleSec = NativeMethods.GetIdleSeconds();
                int threshold = profile == PowerProfile.Ultra
                    ? Math.Min(settings.IdleDimSeconds, 30)
                    : settings.IdleDimSeconds;

                if (idleSec >= threshold && !_isDimmed)
                {
                    int cur = GetBrightness();
                    if (cur > 15)
                    {
                        _preDimBrightness = cur;
                        int dimTarget = profile == PowerProfile.Ultra ? 8 : 12;
                        if (SetBrightness(dimTarget))
                        {
                            _isDimmed = true;
                        }
                    }
                }
                else if (idleSec < 5 && _isDimmed)
                {
                    RestoreDimIfNeeded();
                }
            }
            else
            {
                RestoreDimIfNeeded();
            }
        }

        private void RestoreDimIfNeeded()
        {
            if (_isDimmed)
            {
                if (_preDimBrightness >= 0)
                {
                    SetBrightness(_preDimBrightness);
                }
                _isDimmed = false;
                _preDimBrightness = -1;
            }
        }

        public void RestoreOriginalSettings()
        {
            RestoreDimIfNeeded();
            if (_snapshot == null || !_snapshot.HasSnapshot)
            {
                return;
            }

            if (_snapshot.OrigBoostModeDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_PERFBOOSTMODE, _snapshot.OrigBoostModeDc);
            if (_snapshot.OrigMaxCpuDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMAX, _snapshot.OrigMaxCpuDc);
            if (_snapshot.OrigMinCpuDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCTHROTTLEMIN, _snapshot.OrigMinCpuDc);
            if (_snapshot.OrigEppDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_PERFEPP, _snapshot.OrigEppDc);
            if (_snapshot.OrigPcieAspmDc >= 0) SetPowerSettingDc(SUB_PCIEXPRESS, SETTING_PCIE_ASPM, _snapshot.OrigPcieAspmDc);
            if (_snapshot.OrigWifiPowerDc >= 0) SetPowerSettingDc(SUB_WIRELESS, SETTING_WIFI_PWR, _snapshot.OrigWifiPowerDc);
            if (_snapshot.OrigUsbSuspendDc >= 0) SetPowerSettingDc(SUB_USB, SETTING_USB_SUSPEND, _snapshot.OrigUsbSuspendDc);
            if (_snapshot.OrigScreenOffTimeoutDc >= 0) SetPowerSettingDc(SUB_VIDEO, SETTING_VIDEO_IDLE, _snapshot.OrigScreenOffTimeoutDc);
            if (_snapshot.OrigEnergySaverThresholdDc >= 0) SetPowerSettingDc(SUB_ENERGYSAVER, SETTING_ES_THRESHOLD, _snapshot.OrigEnergySaverThresholdDc);
            if (_snapshot.OrigFreqMaxDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_PROCFREQMAX, _snapshot.OrigFreqMaxDc);
            if (_snapshot.OrigCpMinCoresDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_CPMINCORES, _snapshot.OrigCpMinCoresDc);
            if (_snapshot.OrigCpMaxCoresDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_CPMAXCORES, _snapshot.OrigCpMaxCoresDc);
            if (_snapshot.OrigNvmeLpmDc >= 0) SetPowerSettingDc(SUB_DISK, SETTING_NVME_LPM, _snapshot.OrigNvmeLpmDc);
            if (_snapshot.OrigVideoQualDc >= 0) SetPowerSettingDc(SUB_MULTIMEDIA, SETTING_VIDEO_QUAL, _snapshot.OrigVideoQualDc);
            if (_snapshot.OrigDiskIdleDc >= 0) SetPowerSettingDc(SUB_DISK, SETTING_DISK_IDLE, _snapshot.OrigDiskIdleDc);
            if (_snapshot.OrigIdleDemoteDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_DEMOTE, _snapshot.OrigIdleDemoteDc);
            if (_snapshot.OrigIdlePromoteDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_IDLE_PROMOTE, _snapshot.OrigIdlePromoteDc);
            if (_snapshot.OrigDecPolDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_DEC_POL, _snapshot.OrigDecPolDc);
            if (_snapshot.OrigTimeCheckDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_TIME_CHECK, _snapshot.OrigTimeCheckDc);
            if (_snapshot.OrigAllowThrotDc >= 0) SetPowerSettingDc(SUB_PROCESSOR, SETTING_ALLOW_THROT, _snapshot.OrigAllowThrotDc);

            RunPowerCfg("/setactive SCHEME_CURRENT");

            if (!string.IsNullOrEmpty(_snapshot.OrigOverlayGuid))
            {
                try
                {
                    NativeMethods.SetActiveOverlayGuid(new Guid(_snapshot.OrigOverlayGuid));
                }
                catch
                {
                }
            }
            else
            {
                NativeMethods.SetActiveOverlayGuid(NativeMethods.OVERLAY_BALANCED);
            }

            if (_snapshot.OrigRefreshRate > 0)
            {
                int curHz = GetCurrentRefreshRate();
                if (curHz > 0 && curHz != _snapshot.OrigRefreshRate)
                {
                    TrySetRefreshRate(_snapshot.OrigRefreshRate);
                }
            }
            _lastAppliedRefresh = -1;

            if (_snapshot.OrigTransparency >= 0)
            {
                SetTransparency(_snapshot.OrigTransparency);
            }
            if (_snapshot.OrigAnimations >= 0)
            {
                NativeMethods.SetClientAreaAnimations(_snapshot.OrigAnimations == 1);
            }

            if (_snapshot.OrigBrightness >= 0)
            {
                int curB = GetBrightness();
                if (curB >= 0 && curB < _snapshot.OrigBrightness)
                {
                    SetBrightness(_snapshot.OrigBrightness);
                }
            }

            _snapshot = new OriginalState();
            SettingsStore.ClearSnapshot();
            _currentProfile = PowerProfile.Normal;
            _focusPaused = false;
            _focusReason = "";
            SettingsStore.Log("Restored original Windows settings.");
        }

        public bool IsUserInFocusActivity(out string reasonCode, out string displayReason)
        {
            reasonCode = "";
            displayReason = "";
            try
            {
                NativeMethods.QUERY_USER_NOTIFICATION_STATE state;
                if (NativeMethods.SHQueryUserNotificationState(out state) == 0)
                {
                    if (state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE)
                    {
                        reasonCode = "presentation";
                        displayReason = "Presentation Mode";
                        return true;
                    }
                    if (state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN)
                    {
                        reasonCode = "fullscreen";
                        displayReason = "Fullscreen Game/App";
                        return true;
                    }
                    if (state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_BUSY)
                    {
                        reasonCode = "busy";
                        displayReason = "Fullscreen Video/App";
                        return true;
                    }
                }

                float peak = NativeMethods.GetSystemAudioPeak();
                if (peak > 0.008f)
                {
                    reasonCode = "audio";
                    displayReason = "Active Audio/Media";
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        private int GetCpuBaseMhz()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("~MHz");
                        if (val != null)
                        {
                            int mhz = Convert.ToInt32(val);
                            if (mhz >= 600 && mhz <= 7000) return mhz;
                        }
                    }
                }
            }
            catch
            {
            }
            return 0;
        }

        // ----- Refresh Rate Helpers -----
        public int CachedRefreshRate
        {
            get
            {
                if (_cachedRefreshRate <= 0) _cachedRefreshRate = GetCurrentRefreshRate();
                return _cachedRefreshRate;
            }
        }

        public int GetCurrentRefreshRate()
        {
            int w, h, hz;
            if (GetCurrentDisplayMode(out w, out h, out hz))
            {
                _cachedRefreshRate = hz;
                return hz;
            }
            return -1;
        }

        public bool GetCurrentDisplayMode(out int width, out int height, out int hz)
        {
            width = -1;
            height = -1;
            hz = -1;
            try
            {
                NativeMethods.DEVMODE dm = new NativeMethods.DEVMODE();
                dm.dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                if (NativeMethods.EnumDisplaySettings(null, NativeMethods.ENUM_CURRENT_SETTINGS, ref dm))
                {
                    width = dm.dmPelsWidth;
                    height = dm.dmPelsHeight;
                    hz = dm.dmDisplayFrequency;
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }

        public int GetMaxSupportedRefreshRate()
        {
            int curW, curH, curHz;
            if (!GetCurrentDisplayMode(out curW, out curH, out curHz)) return -1;
            int maxHz = curHz;
            try
            {
                NativeMethods.DEVMODE dm = new NativeMethods.DEVMODE();
                dm.dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                int idx = 0;
                while (NativeMethods.EnumDisplaySettings(null, idx, ref dm))
                {
                    if (dm.dmPelsWidth == curW && dm.dmPelsHeight == curH && dm.dmDisplayFrequency > maxHz)
                    {
                        maxHz = dm.dmDisplayFrequency;
                    }
                    idx++;
                }
            }
            catch
            {
            }
            return maxHz;
        }

        public bool TrySetRefreshRate(int targetHz)
        {
            try
            {
                NativeMethods.DEVMODE cur = new NativeMethods.DEVMODE();
                cur.dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                if (!NativeMethods.EnumDisplaySettings(null, NativeMethods.ENUM_CURRENT_SETTINGS, ref cur))
                {
                    return false;
                }

                // Only switch if an exact matching resolution + targetHz mode exists
                bool supported = false;
                NativeMethods.DEVMODE mode = new NativeMethods.DEVMODE();
                mode.dmSize = (short)System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.DEVMODE));
                int idx = 0;
                while (NativeMethods.EnumDisplaySettings(null, idx, ref mode))
                {
                    if (mode.dmPelsWidth == cur.dmPelsWidth &&
                        mode.dmPelsHeight == cur.dmPelsHeight &&
                        mode.dmBitsPerPel == cur.dmBitsPerPel &&
                        mode.dmDisplayFrequency == targetHz)
                    {
                        supported = true;
                        break;
                    }
                    idx++;
                }

                if (!supported) return false;

                cur.dmDisplayFrequency = targetHz;
                cur.dmFields = NativeMethods.DM_DISPLAYFREQUENCY | NativeMethods.DM_PELSWIDTH |
                               NativeMethods.DM_PELSHEIGHT | NativeMethods.DM_BITSPERPEL;

                // Test first
                int testRes = NativeMethods.ChangeDisplaySettingsEx(null, ref cur, IntPtr.Zero, NativeMethods.CDS_TEST, IntPtr.Zero);
                if (testRes != NativeMethods.DISP_CHANGE_SUCCESSFUL) return false;

                // Apply for current session (flags=0 is crash-safe: reboot always restores native!)
                int applyRes = NativeMethods.ChangeDisplaySettingsEx(null, ref cur, IntPtr.Zero, 0, IntPtr.Zero);
                return applyRes == NativeMethods.DISP_CHANGE_SUCCESSFUL;
            }
            catch (Exception ex)
            {
                SettingsStore.Log("TrySetRefreshRate error: " + ex.Message);
                return false;
            }
        }

        // ----- Brightness via WMI (Works on Built-in Laptop Panels Without Admin) -----
        public int GetBrightness()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        return Convert.ToInt32(obj["CurrentBrightness"]);
                    }
                }
            }
            catch
            {
            }
            return -1;
        }

        public bool SetBrightness(int level)
        {
            if (level < 5) level = 5;
            if (level > 100) level = 100;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        obj.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)level });
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        // ----- Visual Effects (Transparency) -----
        public int GetTransparency()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, false))
                {
                    if (key == null) return -1;
                    object val = key.GetValue("EnableTransparency");
                    if (val != null) return Convert.ToInt32(val);
                }
            }
            catch
            {
            }
            return -1;
        }

        public bool SetTransparency(int enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, true))
                {
                    if (key == null) return false;
                    key.SetValue("EnableTransparency", enabled == 0 ? 0 : 1, RegistryValueKind.DWord);
                    NativeMethods.SendMessage(new IntPtr(NativeMethods.HWND_BROADCAST), NativeMethods.WM_SETTINGCHANGE, IntPtr.Zero, "ImmersiveColorSet");
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        // ----- PowerCfg Helpers -----
        private bool SetPowerSettingDc(string subGroupGuid, string settingGuid, int value)
        {
            string args = string.Format("/setdcvalueindex SCHEME_CURRENT {0} {1} {2}", subGroupGuid, settingGuid, value);
            string output;
            int code = RunPowerCfg(args, out output);
            return code == 0;
        }

        private int QueryPowerSettingDc(string subGroupGuid, string settingGuid)
        {
            // Use /qh to also read hidden Windows 11 settings like PERFBOOSTMODE, PERFEPP, and ESBATTTHRESHOLD
            string args = string.Format("/qh SCHEME_CURRENT {0} {1}", subGroupGuid, settingGuid);
            string output;
            int code = RunPowerCfg(args, out output);
            if (code != 0 || string.IsNullOrEmpty(output)) return -1;

            MatchCollection matches = Regex.Matches(output, @"0x([0-9a-fA-F]+)");
            // In powercfg /query output, AC index is typically the second-to-last hex, DC index is the last hex
            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].IndexOf("DC Power Setting Index", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Match m = Regex.Match(lines[i], @"0x([0-9a-fA-F]+)");
                    if (m.Success)
                    {
                        return Convert.ToInt32(m.Groups[1].Value, 16);
                    }
                }
            }
            if (matches.Count >= 1)
            {
                return Convert.ToInt32(matches[matches.Count - 1].Groups[1].Value, 16);
            }
            return -1;
        }

        private string GetActiveSchemeGuid()
        {
            string output;
            if (RunPowerCfg("/getactivescheme", out output) == 0 && !string.IsNullOrEmpty(output))
            {
                Match m = Regex.Match(output, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
                if (m.Success) return m.Value;
            }
            return "";
        }

        private int RunPowerCfg(string args)
        {
            string unused;
            return RunPowerCfg(args, out unused);
        }

        private int RunPowerCfg(string args, out string stdout)
        {
            stdout = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powercfg.exe", args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process p = Process.Start(psi))
                {
                    if (p == null) return -1;
                    stdout = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(3000))
                    {
                        return -1;
                    }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                SettingsStore.Log("powercfg error (" + args + "): " + ex.Message);
                return -1;
            }
        }

        public string GenerateWindowsBatteryReport()
        {
            try
            {
                string reportPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "VoltGuard_BatteryReport.html");
                string output;
                int code = RunPowerCfg("/batteryreport /output \"" + reportPath + "\"", out output);
                if (code == 0 && File.Exists(reportPath))
                {
                    return reportPath;
                }
            }
            catch (Exception ex)
            {
                SettingsStore.Log("Battery report error: " + ex.Message);
            }
            return null;
        }
    }
}
