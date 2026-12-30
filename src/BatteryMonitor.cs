using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace VoltGuard
{
    public class BatteryMonitor
    {
        private readonly List<double> _wattHistory = new List<double>();
        private const int MaxHistoryPoints = 60;
        private double _smoothedDischargeWatts = 0.0;
        private double _normalBaselineWatts = 0.0;
        private int _baselineSamples = 0;
        private int _batterySavedMinutesToday = 0;
        private double _savedMwhAccumulator = 0.0;
        private DateTime _lastEnergySample = DateTime.MinValue;
        private readonly Dictionary<PowerProfile, double> _modeAvgWatts = new Dictionary<PowerProfile, double>();
        private readonly Dictionary<PowerProfile, int> _modeSampleCount = new Dictionary<PowerProfile, int>();

        public void OnProfileChanged()
        {
            // Reset ETA smoothing so users immediately see the new mode's real draw instead of lagging 45s
            _smoothedDischargeWatts = 0.0;
        }

        public string GetModeComparisonSummary()
        {
            List<string> parts = new List<string>();
            PowerProfile[] order = new PowerProfile[] { PowerProfile.Normal, PowerProfile.Eco, PowerProfile.Deep, PowerProfile.Ultra };
            for (int i = 0; i < order.Length; i++)
            {
                double avg;
                if (_modeAvgWatts.TryGetValue(order[i], out avg) && avg > 0.2)
                {
                    parts.Add(string.Format("{0} {1:0.0}W", ProfileHelper.ToKey(order[i]), avg));
                }
            }
            return parts.Count > 0 ? ("Measured avg: " + string.Join("  |  ", parts.ToArray())) : "";
        }

        public IList<double> WattHistory
        {
            get { return _wattHistory.AsReadOnly(); }
        }

        public double BaselineWatts
        {
            get { return _normalBaselineWatts; }
        }

        public int EstimatedExtraMinutesSession
        {
            get { return _batterySavedMinutesToday; }
        }

        public BatteryReading Read(PowerProfile activeProfile)
        {
            BatteryReading reading = new BatteryReading();
            reading.Timestamp = DateTime.Now;

            // Baseline via Win32 GetSystemPowerStatus (always works)
            NativeMethods.SYSTEM_POWER_STATUS sps;
            if (NativeMethods.GetSystemPowerStatus(out sps))
            {
                reading.OnAcPower = (sps.ACLineStatus == 1);
                reading.HasBattery = ((sps.BatteryFlag & 128) == 0 && sps.BatteryLifePercent <= 100);
                reading.IsCharging = ((sps.BatteryFlag & 8) != 0);
                reading.WindowsSaverActive = (sps.SystemStatusFlag == 1);
                if (reading.HasBattery)
                {
                    reading.Percent = sps.BatteryLifePercent;
                }
                if (sps.BatteryLifeTime > 0 && !reading.OnAcPower)
                {
                    reading.EstimatedMinutesLeft = sps.BatteryLifeTime / 60;
                }
            }

            // Enrich with IOCTL_BATTERY_QUERY_STATUS (exact mW, health, voltage, cycle count)
            if (reading.HasBattery)
            {
                bool ioctlOk = TryReadIoctl(reading);
                if (!ioctlOk)
                {
                    TryReadWmiFallback(reading);
                }
            }

            // Compute health & wear
            if (reading.DesignCapacityMwh > 0 && reading.FullChargeMwh > 0)
            {
                double health = (reading.FullChargeMwh * 100.0) / reading.DesignCapacityMwh;
                if (health > 100.0) health = 100.0;
                reading.HealthPercent = Math.Round(health, 1);
                reading.WearPercent = Math.Round(100.0 - health, 1);
            }

            // Compute smoothed watts & ETA
            if (reading.PowerWatts > 0.2 && !reading.OnAcPower)
            {
                if (_smoothedDischargeWatts <= 0.1)
                {
                    _smoothedDischargeWatts = reading.PowerWatts;
                }
                else
                {
                    _smoothedDischargeWatts = (_smoothedDischargeWatts * 0.72) + (reading.PowerWatts * 0.28);
                }

                if (reading.RemainingMwh > 0 && _smoothedDischargeWatts > 0.5)
                {
                    double hoursLeft = (reading.RemainingMwh / 1000.0) / _smoothedDischargeWatts;
                    reading.EstimatedMinutesLeft = (int)Math.Round(hoursLeft * 60.0);
                }
            }
            else if (reading.OnAcPower)
            {
                reading.EstimatedMinutesLeft = -1;
            }

            // Track wattage history for sparkline
            double plotWatts = reading.PowerWatts > 0 ? reading.PowerWatts : 0.0;
            _wattHistory.Add(plotWatts);
            if (_wattHistory.Count > MaxHistoryPoints)
            {
                _wattHistory.RemoveAt(0);
            }

            // Track realistic session baseline and estimated savings on battery
            TrackSessionSavings(reading, activeProfile);

            // Friendly status text
            if (!reading.HasBattery)
            {
                reading.StatusText = "AC Desktop (No Battery)";
            }
            else if (reading.IsCharging)
            {
                reading.StatusText = reading.PowerWatts > 0.3
                    ? string.Format("Charging ({0:0.0} W)", reading.PowerWatts)
                    : "Charging";
            }
            else if (reading.OnAcPower)
            {
                reading.StatusText = reading.Percent >= 99 ? "Plugged In (Full)" : "Plugged In (AC)";
            }
            else
            {
                reading.StatusText = reading.PowerWatts > 0.3
                    ? string.Format("Discharging ({0:0.0} W)", reading.PowerWatts)
                    : "On Battery";
            }

            return reading;
        }

        private void TrackSessionSavings(BatteryReading r, PowerProfile profile)
        {
            DateTime now = DateTime.Now;
            if (_lastEnergySample == DateTime.MinValue)
            {
                _lastEnergySample = now;
                return;
            }

            double dtHours = (now - _lastEnergySample).TotalHours;
            _lastEnergySample = now;
            if (dtHours <= 0 || dtHours > 0.1) return;
            if (!r.HasBattery || r.OnAcPower || r.PowerWatts < 0.5 || r.PowerWatts > 120.0) return;

            if (profile == PowerProfile.Normal)
            {
                _baselineSamples++;
                if (_baselineSamples == 1)
                {
                    _normalBaselineWatts = r.PowerWatts;
                }
                else
                {
                    _normalBaselineWatts = (_normalBaselineWatts * 0.88) + (r.PowerWatts * 0.12);
                }
            }

            // Record per-mode real average wattage for honest side-by-side comparison
            int cnt;
            _modeSampleCount.TryGetValue(profile, out cnt);
            cnt++;
            _modeSampleCount[profile] = cnt;
            double prevAvg;
            if (!_modeAvgWatts.TryGetValue(profile, out prevAvg) || cnt == 1)
            {
                _modeAvgWatts[profile] = r.PowerWatts;
            }
            else
            {
                _modeAvgWatts[profile] = (prevAvg * 0.85) + (r.PowerWatts * 0.15);
            }

            if (profile != PowerProfile.Normal && _normalBaselineWatts > 1.0 && r.PowerWatts < _normalBaselineWatts)
            {
                double savedWatts = _normalBaselineWatts - r.PowerWatts;
                _savedMwhAccumulator += savedWatts * dtHours * 1000.0;
                if (r.PowerWatts > 0.5)
                {
                    _batterySavedMinutesToday = (int)Math.Round((_savedMwhAccumulator / 1000.0) / r.PowerWatts * 60.0);
                }
            }
        }

        private bool TryReadIoctl(BatteryReading reading)
        {
            IntPtr devInfo = IntPtr.Zero;
            try
            {
                Guid batGuid = NativeMethods.GUID_DEVCLASS_BATTERY;
                devInfo = NativeMethods.SetupDiGetClassDevs(
                    ref batGuid, IntPtr.Zero, IntPtr.Zero,
                    NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_DEVICEINTERFACE);

                if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1))
                {
                    return false;
                }

                int totalRemaining = 0;
                int totalFull = 0;
                int totalDesign = 0;
                int totalSignedRate = 0;
                int maxVoltage = 0;
                int maxCycles = 0;
                bool anyBatteryFound = false;

                for (uint i = 0; i < 4; i++)
                {
                    NativeMethods.SP_DEVICE_INTERFACE_DATA did = new NativeMethods.SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = (uint)Marshal.SizeOf(typeof(NativeMethods.SP_DEVICE_INTERFACE_DATA));

                    if (!NativeMethods.SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref batGuid, i, ref did))
                    {
                        break;
                    }

                    uint requiredSize = 0;
                    NativeMethods.SetupDiGetDeviceInterfaceDetail(devInfo, ref did, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize == 0) continue;

                    IntPtr detailPtr = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        // cbSize is 8 on 64-bit, 6 on 32-bit for Unicode SP_DEVICE_INTERFACE_DETAIL_DATA
                        Marshal.WriteInt32(detailPtr, IntPtr.Size == 8 ? 8 : (4 + Marshal.SystemDefaultCharSize));

                        if (!NativeMethods.SetupDiGetDeviceInterfaceDetail(devInfo, ref did, detailPtr, requiredSize, out requiredSize, IntPtr.Zero))
                        {
                            continue;
                        }

                        IntPtr pathPtr = new IntPtr(detailPtr.ToInt64() + 4);
                        string devicePath = Marshal.PtrToStringAuto(pathPtr);
                        if (string.IsNullOrEmpty(devicePath)) continue;

                        IntPtr hBat = NativeMethods.CreateFile(
                            devicePath,
                            NativeMethods.GENERIC_READ | NativeMethods.GENERIC_WRITE,
                            NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                            IntPtr.Zero,
                            NativeMethods.OPEN_EXISTING,
                            0,
                            IntPtr.Zero);

                        if (hBat == new IntPtr(-1) || hBat == IntPtr.Zero)
                        {
                            // Retry read-only
                            hBat = NativeMethods.CreateFile(
                                devicePath,
                                NativeMethods.GENERIC_READ,
                                NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE,
                                IntPtr.Zero,
                                NativeMethods.OPEN_EXISTING,
                                0,
                                IntPtr.Zero);
                        }

                        if (hBat == new IntPtr(-1) || hBat == IntPtr.Zero) continue;

                        try
                        {
                            uint zero = 0;
                            uint tag = 0;
                            uint bytesRet = 0;
                            if (!NativeMethods.DeviceIoControl(
                                hBat, NativeMethods.IOCTL_BATTERY_QUERY_TAG,
                                ref zero, sizeof(uint),
                                ref tag, sizeof(uint),
                                out bytesRet, IntPtr.Zero) || tag == 0)
                            {
                                continue;
                            }

                            NativeMethods.BATTERY_QUERY_INFORMATION bqi = new NativeMethods.BATTERY_QUERY_INFORMATION();
                            bqi.BatteryTag = tag;
                            bqi.InformationLevel = NativeMethods.BATTERY_QUERY_INFORMATION_LEVEL.BatteryInformation;
                            bqi.AtRate = 0;

                            NativeMethods.BATTERY_INFORMATION bi;
                            if (NativeMethods.DeviceIoControl(
                                hBat, NativeMethods.IOCTL_BATTERY_QUERY_INFORMATION,
                                ref bqi, Marshal.SizeOf(typeof(NativeMethods.BATTERY_QUERY_INFORMATION)),
                                out bi, Marshal.SizeOf(typeof(NativeMethods.BATTERY_INFORMATION)),
                                out bytesRet, IntPtr.Zero))
                            {
                                if (bi.DesignedCapacity > 0 && bi.DesignedCapacity != uint.MaxValue)
                                    totalDesign += (int)bi.DesignedCapacity;
                                if (bi.FullChargedCapacity > 0 && bi.FullChargedCapacity != uint.MaxValue)
                                    totalFull += (int)bi.FullChargedCapacity;
                                if (bi.CycleCount > 0 && bi.CycleCount != uint.MaxValue && (int)bi.CycleCount > maxCycles)
                                    maxCycles = (int)bi.CycleCount;
                            }

                            NativeMethods.BATTERY_WAIT_STATUS bws = new NativeMethods.BATTERY_WAIT_STATUS();
                            bws.BatteryTag = tag;
                            bws.Timeout = 0;

                            NativeMethods.BATTERY_STATUS bs;
                            if (NativeMethods.DeviceIoControl(
                                hBat, NativeMethods.IOCTL_BATTERY_QUERY_STATUS,
                                ref bws, Marshal.SizeOf(typeof(NativeMethods.BATTERY_WAIT_STATUS)),
                                out bs, Marshal.SizeOf(typeof(NativeMethods.BATTERY_STATUS)),
                                out bytesRet, IntPtr.Zero))
                            {
                                anyBatteryFound = true;
                                if (bs.Capacity != uint.MaxValue && bs.Capacity < 500000)
                                    totalRemaining += (int)bs.Capacity;
                                if (bs.Voltage != uint.MaxValue && (int)bs.Voltage > maxVoltage && bs.Voltage < 50000)
                                    maxVoltage = (int)bs.Voltage;
                                // Ignore sentinel UNKNOWN value (unchecked((int)0x80000000))
                                if (bs.Rate != int.MinValue && Math.Abs(bs.Rate) < 300000)
                                {
                                    totalSignedRate += bs.Rate;
                                }
                                if ((bs.PowerState & NativeMethods.BATTERY_POWER_ONLINE) != 0) reading.OnAcPower = true;
                                if ((bs.PowerState & NativeMethods.BATTERY_CHARGING) != 0) reading.IsCharging = true;
                            }
                        }
                        finally
                        {
                            NativeMethods.CloseHandle(hBat);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailPtr);
                    }
                }

                if (anyBatteryFound)
                {
                    reading.RemainingMwh = totalRemaining;
                    reading.FullChargeMwh = totalFull;
                    reading.DesignCapacityMwh = totalDesign;
                    reading.VoltageMv = maxVoltage;
                    reading.CycleCount = maxCycles;
                    reading.SignedRateMw = totalSignedRate;
                    reading.PowerWatts = Math.Abs(totalSignedRate) / 1000.0;
                    if (totalFull > 0 && reading.Percent == 0 && totalRemaining > 0)
                    {
                        reading.Percent = Math.Min(100, (int)Math.Round(totalRemaining * 100.0 / totalFull));
                    }
                    reading.Source = "IOCTL";
                    return true;
                }
            }
            catch (Exception ex)
            {
                SettingsStore.Log("IOCTL battery read error: " + ex.Message);
            }
            finally
            {
                if (devInfo != IntPtr.Zero && devInfo != new IntPtr(-1))
                {
                    NativeMethods.SetupDiDestroyDeviceInfoList(devInfo);
                }
            }
            return false;
        }

        private void TryReadWmiFallback(BatteryReading reading)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM BatteryStatus"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        bool charging = Convert.ToBoolean(obj["Charging"]);
                        bool online = Convert.ToBoolean(obj["PowerOnline"]);
                        int rem = Convert.ToInt32(obj["RemainingCapacity"]);
                        int volt = Convert.ToInt32(obj["Voltage"]);
                        int disRate = Convert.ToInt32(obj["DischargeRate"]);
                        int chgRate = Convert.ToInt32(obj["ChargeRate"]);

                        reading.IsCharging = charging;
                        reading.OnAcPower = online;
                        if (rem > 0) reading.RemainingMwh = rem;
                        if (volt > 0 && volt < 50000) reading.VoltageMv = volt;
                        if (charging && chgRate > 0 && chgRate < 300000)
                        {
                            reading.SignedRateMw = chgRate;
                            reading.PowerWatts = chgRate / 1000.0;
                        }
                        else if (!charging && disRate > 0 && disRate < 300000)
                        {
                            reading.SignedRateMw = -disRate;
                            reading.PowerWatts = disRate / 1000.0;
                        }
                        reading.Source = "WMI";
                        break;
                    }
                }

                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        reading.FullChargeMwh = Convert.ToInt32(obj["FullChargedCapacity"]);
                        break;
                    }
                }

                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT DesignedCapacity FROM BatteryStaticData"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        reading.DesignCapacityMwh = Convert.ToInt32(obj["DesignedCapacity"]);
                        break;
                    }
                }

                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        reading.CycleCount = Convert.ToInt32(obj["CycleCount"]);
                        break;
                    }
                }
            }
            catch
            {
            }
        }
    }
}
