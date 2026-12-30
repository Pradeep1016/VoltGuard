using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace VoltGuard
{
    public enum PowerProfile
    {
        Normal = 0,
        Eco = 1,
        Deep = 2,
        Ultra = 3
    }

    public static class ProfileHelper
    {
        public static string ToDisplayName(PowerProfile p)
        {
            switch (p)
            {
                case PowerProfile.Eco: return "Balanced Eco";
                case PowerProfile.Deep: return "Deep Saver";
                case PowerProfile.Ultra: return "Ultra Saver";
                default: return "Normal";
            }
        }

        public static string ToKey(PowerProfile p)
        {
            switch (p)
            {
                case PowerProfile.Eco: return "Eco";
                case PowerProfile.Deep: return "Deep";
                case PowerProfile.Ultra: return "Ultra";
                default: return "Normal";
            }
        }

        public static PowerProfile Parse(string key)
        {
            if (string.IsNullOrEmpty(key)) return PowerProfile.Normal;
            if (string.Equals(key, "Eco", StringComparison.OrdinalIgnoreCase)) return PowerProfile.Eco;
            if (string.Equals(key, "Deep", StringComparison.OrdinalIgnoreCase)) return PowerProfile.Deep;
            if (string.Equals(key, "Ultra", StringComparison.OrdinalIgnoreCase)) return PowerProfile.Ultra;
            return PowerProfile.Normal;
        }
    }

    [DataContract]
    public class AppSettings
    {
        [DataMember] public string ActiveProfile;
        [DataMember] public bool AutoSwitchOnPower;
        [DataMember] public string DefaultBatteryProfile;
        [DataMember] public bool AutoUltraEnabled;
        [DataMember] public int AutoUltraPercent;
        [DataMember] public bool EnableEcoQosGuard;
        [DataMember] public bool EnableRefreshRateSwitch;
        [DataMember] public bool EnableIdleDim;
        [DataMember] public int IdleDimSeconds;
        [DataMember] public bool EnableVisualEffectsCut;
        [DataMember] public bool PauseOnFullscreenOrMedia;
        [DataMember] public bool ChargeAlertsEnabled;
        [DataMember] public int HighChargeAlertPercent;
        [DataMember] public int LowChargeAlertPercent;
        [DataMember] public bool StartWithWindows;
        [DataMember] public bool StartMinimized;
        [DataMember] public int BrightnessEco;
        [DataMember] public int BrightnessDeep;
        [DataMember] public int BrightnessUltra;
        [DataMember] public List<string> WhitelistedApps;

        public AppSettings()
        {
            ActiveProfile = "Normal";
            AutoSwitchOnPower = true;
            DefaultBatteryProfile = "Eco";
            AutoUltraEnabled = true;
            AutoUltraPercent = 20;
            EnableEcoQosGuard = true;
            EnableRefreshRateSwitch = true;
            EnableIdleDim = true;
            IdleDimSeconds = 60;
            EnableVisualEffectsCut = true;
            PauseOnFullscreenOrMedia = true;
            ChargeAlertsEnabled = true;
            HighChargeAlertPercent = 80;
            LowChargeAlertPercent = 20;
            StartWithWindows = false;
            StartMinimized = false;
            BrightnessEco = 65;
            BrightnessDeep = 42;
            BrightnessUltra = 22;
            WhitelistedApps = new List<string>();
        }

        public void EnsureDefaults()
        {
            if (WhitelistedApps == null) WhitelistedApps = new List<string>();
            if (string.IsNullOrEmpty(ActiveProfile)) ActiveProfile = "Normal";
            if (string.IsNullOrEmpty(DefaultBatteryProfile)) DefaultBatteryProfile = "Eco";
            if (AutoUltraPercent < 5 || AutoUltraPercent > 50) AutoUltraPercent = 20;
            if (IdleDimSeconds < 15 || IdleDimSeconds > 600) IdleDimSeconds = 60;
            if (HighChargeAlertPercent < 50 || HighChargeAlertPercent > 100) HighChargeAlertPercent = 80;
            if (LowChargeAlertPercent < 5 || LowChargeAlertPercent > 40) LowChargeAlertPercent = 20;
            if (BrightnessEco < 15 || BrightnessEco > 100) BrightnessEco = 65;
            if (BrightnessDeep < 10 || BrightnessDeep > 100) BrightnessDeep = 42;
            if (BrightnessUltra < 5 || BrightnessUltra > 100) BrightnessUltra = 22;
        }
    }

    [DataContract]
    public class OriginalState
    {
        [DataMember] public bool HasSnapshot;
        [DataMember] public string ActiveSchemeGuid;
        [DataMember] public int OrigBoostModeDc;
        [DataMember] public int OrigMaxCpuDc;
        [DataMember] public int OrigMinCpuDc;
        [DataMember] public int OrigEppDc;
        [DataMember] public int OrigPcieAspmDc;
        [DataMember] public int OrigWifiPowerDc;
        [DataMember] public int OrigUsbSuspendDc;
        [DataMember] public int OrigRefreshRate;
        [DataMember] public int OrigDisplayWidth;
        [DataMember] public int OrigDisplayHeight;
        [DataMember] public int OrigBrightness;
        [DataMember] public int OrigTransparency;
        [DataMember] public int OrigScreenOffTimeoutDc;
        [DataMember] public int OrigEnergySaverThresholdDc;
        [DataMember] public string OrigOverlayGuid;
        [DataMember] public int OrigFreqMaxDc;
        [DataMember] public int OrigCpMinCoresDc;
        [DataMember] public int OrigCpMaxCoresDc;
        [DataMember] public int OrigNvmeLpmDc;
        [DataMember] public int OrigVideoQualDc;
        [DataMember] public int OrigDiskIdleDc;
        [DataMember] public int OrigAnimations;
        [DataMember] public int OrigIdleDemoteDc;
        [DataMember] public int OrigIdlePromoteDc;
        [DataMember] public int OrigDecPolDc;
        [DataMember] public int OrigTimeCheckDc;
        [DataMember] public int OrigAllowThrotDc;

        public OriginalState()
        {
            HasSnapshot = false;
            ActiveSchemeGuid = "";
            OrigBoostModeDc = -1;
            OrigMaxCpuDc = -1;
            OrigMinCpuDc = -1;
            OrigEppDc = -1;
            OrigPcieAspmDc = -1;
            OrigWifiPowerDc = -1;
            OrigUsbSuspendDc = -1;
            OrigRefreshRate = -1;
            OrigDisplayWidth = -1;
            OrigDisplayHeight = -1;
            OrigBrightness = -1;
            OrigTransparency = -1;
            OrigScreenOffTimeoutDc = -1;
            OrigEnergySaverThresholdDc = -1;
            OrigOverlayGuid = "";
            OrigFreqMaxDc = -1;
            OrigCpMinCoresDc = -1;
            OrigCpMaxCoresDc = -1;
            OrigNvmeLpmDc = -1;
            OrigVideoQualDc = -1;
            OrigDiskIdleDc = -1;
            OrigAnimations = -1;
            OrigIdleDemoteDc = -1;
            OrigIdlePromoteDc = -1;
            OrigDecPolDc = -1;
            OrigTimeCheckDc = -1;
            OrigAllowThrotDc = -1;
        }
    }

    public class BatteryReading
    {
        public bool HasBattery;
        public int Percent;
        public bool IsCharging;
        public bool OnAcPower;
        public bool WindowsSaverActive;
        public int SignedRateMw;
        public double PowerWatts;
        public int RemainingMwh;
        public int FullChargeMwh;
        public int DesignCapacityMwh;
        public int VoltageMv;
        public int CycleCount;
        public double HealthPercent;
        public double WearPercent;
        public int EstimatedMinutesLeft;
        public string StatusText;
        public string Source;
        public DateTime Timestamp;

        public BatteryReading()
        {
            HasBattery = false;
            Percent = 0;
            EstimatedMinutesLeft = -1;
            StatusText = "Reading...";
            Source = "Win32";
            Timestamp = DateTime.Now;
        }
    }

    public class AppGuardItem
    {
        public int Pid;
        public string Name;
        public string WindowTitle;
        public double MemoryMb;
        public double CpuPercent;
        public string Status;
        public bool IsWhitelisted;
        public bool IsThrottled;
        public bool IsProtectedSystem;
        public bool IsForeground;
    }

    public class PowerActionResult
    {
        public bool BoostControlled;
        public bool MaxCpuControlled;
        public bool EppControlled;
        public bool RefreshRateChanged;
        public int ActiveRefreshRate;
        public bool BrightnessChanged;
        public bool VisualEffectsChanged;
        public bool IsPausedForFocus;
        public string FocusReason;
        public int ThrottledAppCount;
        public int ProtectedAppCount;
        public string Summary;

        public PowerActionResult()
        {
            ActiveRefreshRate = 0;
            FocusReason = "";
            Summary = "";
        }
    }
}
