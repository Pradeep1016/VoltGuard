using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace VoltGuard
{
    public class ProcessGuard
    {
        // Critical system, security, audio, and shell processes: NEVER touch!
        private static readonly HashSet<string> SystemAllowlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "idle", "system", "registry", "smss", "csrss", "wininit", "services", "lsass",
            "winlogon", "fontdrvhost", "dwm", "svchost", "explorer", "sihost", "taskhostw",
            "ctfmon", "runtimebroker", "searchhost", "startmenuexperiencehost", "shellexperiencehost",
            "audiodg", "spoolsv", "msmpeng", "mpdefendercoreservice", "securityhealthservice",
            "nissrv", "smartscreen", "conhost", "voltguard", "taskmgr", "mmc", "wmiprvse",
            "dllhost", "dashost", "lsm", "memory compression", "wlanext", "sgrmbroker",
            "windowsterminal", "cmd", "powershell", "pwsh"
        };

        // Essential communication, meeting, recording, and backup apps: NEVER throttle automatically!
        private static readonly HashSet<string> EssentialTaskAllowlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "zoom", "teams", "ms-teams", "slack", "webex", "skype", "obs64", "obs32",
            "discord", "signal", "whatsapp", "telegram", "vlc", "spotify", "itunes",
            "mpv", "potplayermini64", "audacity", "premiere", "resolve", "afterfx",
            "devenv", "msbuild", "cl", "gcc", "clang", "cargo", "rustc", "javac", "gradle",
            "docker", "com.docker.backend", "wsl", "wslhost", "vmware-vmx", "virtualboxvm",
            "googledrivesync", "onedrive", "dropbox", "rclone", "backup"
        };

        private readonly Dictionary<int, bool> _throttledPids = new Dictionary<int, bool>();
        private readonly Dictionary<int, ProcessPriorityClass> _origPriorities = new Dictionary<int, ProcessPriorityClass>();
        private readonly Dictionary<int, TimeSpan> _prevCpuTime = new Dictionary<int, TimeSpan>();
        private DateTime _prevSampleTime = DateTime.UtcNow;

        public int ThrottledCount { get { return _throttledPids.Count; } }
        public int ProtectedCount { get; private set; }

        public List<AppGuardItem> ScanAndApply(PowerProfile profile, AppSettings settings, bool onAcPower, bool audioActive)
        {
            List<AppGuardItem> results = new List<AppGuardItem>();
            bool shouldThrottle = !onAcPower && settings.EnableEcoQosGuard && profile != PowerProfile.Normal;

            uint fgPidUint = 0;
            IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
            if (fgHwnd != IntPtr.Zero)
            {
                NativeMethods.GetWindowThreadProcessId(fgHwnd, out fgPidUint);
            }
            int fgPid = (int)fgPidUint;
            string fgProcessName = "";
            if (fgPid > 0)
            {
                try
                {
                    using (Process fgp = Process.GetProcessById(fgPid))
                    {
                        fgProcessName = fgp.ProcessName;
                    }
                }
                catch
                {
                }
            }

            DateTime now = DateTime.UtcNow;
            double elapsedMs = (now - _prevSampleTime).TotalMilliseconds;
            if (elapsedMs < 200) elapsedMs = 200;
            int cpuCount = Math.Max(1, Environment.ProcessorCount);

            HashSet<string> userWhitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (settings.WhitelistedApps != null)
            {
                for (int i = 0; i < settings.WhitelistedApps.Count; i++)
                {
                    if (!string.IsNullOrEmpty(settings.WhitelistedApps[i]))
                    {
                        userWhitelist.Add(settings.WhitelistedApps[i]);
                    }
                }
            }

            HashSet<int> alivePids = new HashSet<int>();
            Dictionary<int, TimeSpan> nextCpuTimes = new Dictionary<int, TimeSpan>();
            int protectedCount = 0;

            Process[] procs;
            try
            {
                procs = Process.GetProcesses();
            }
            catch
            {
                return results;
            }

            int selfPid = Process.GetCurrentProcess().Id;

            for (int i = 0; i < procs.Length; i++)
            {
                Process p = procs[i];
                try
                {
                    int pid = p.Id;
                    if (pid <= 4 || pid == selfPid) continue;
                    alivePids.Add(pid);

                    string name = p.ProcessName;
                    bool isSystem = SystemAllowlist.Contains(name);
                    bool isEssential = EssentialTaskAllowlist.Contains(name);
                    bool isUserWhite = userWhitelist.Contains(name);
                    // Protect the foreground window AND its sibling/child processes (VS Code, Chrome, Discord, etc.)
                    bool isForeground = (pid == fgPid) ||
                        (!string.IsNullOrEmpty(fgProcessName) && !isSystem &&
                         string.Equals(name, fgProcessName, StringComparison.OrdinalIgnoreCase));

                    double cpuPct = 0.0;
                    double memMb = 0.0;
                    string title = "";
                    try
                    {
                        memMb = p.WorkingSet64 / (1024.0 * 1024.0);
                        title = p.MainWindowTitle;
                    }
                    catch
                    {
                        continue;
                    }

                    try
                    {
                        TimeSpan cpu = p.TotalProcessorTime;
                        nextCpuTimes[pid] = cpu;
                        TimeSpan prevCpu;
                        if (_prevCpuTime.TryGetValue(pid, out prevCpu))
                        {
                            double deltaMs = (cpu - prevCpu).TotalMilliseconds;
                            if (deltaMs > 0)
                            {
                                cpuPct = (deltaMs / (elapsedMs * cpuCount)) * 100.0;
                                if (cpuPct > 100.0) cpuPct = 100.0;
                            }
                        }
                    }
                    catch
                    {
                        // CPU time may be restricted on some processes; still safe to display
                    }

                    bool isMediaBrowserProtected = audioActive && IsBrowserOrMediaName(name);
                    bool exempt = isSystem || isEssential || isUserWhite || isForeground || isMediaBrowserProtected;
                    bool wasThrottled = _throttledPids.ContainsKey(pid);
                    bool nowThrottled = wasThrottled;

                    if (!shouldThrottle || exempt)
                    {
                        if (wasThrottled)
                        {
                            NativeMethods.SetProcessEcoQos(pid, false);
                            RestorePriority(p, pid);
                            _throttledPids.Remove(pid);
                            nowThrottled = false;
                        }
                        if (isForeground || isEssential || isUserWhite || isMediaBrowserProtected)
                        {
                            protectedCount++;
                        }
                    }
                    else
                    {
                        // Only apply EcoQoS to background apps that actually use CPU or have windows/work
                        bool candidate = (!string.IsNullOrEmpty(title)) || (cpuPct >= 0.3) || (memMb >= 60.0);
                        if (profile == PowerProfile.Ultra)
                        {
                            candidate = true;
                        }
                        if (candidate)
                        {
                            if (!wasThrottled)
                            {
                                if (NativeMethods.SetProcessEcoQos(pid, true))
                                {
                                    _throttledPids[pid] = true;
                                    nowThrottled = true;
                                }
                            }
                            // In Deep/Ultra also lower scheduling priority (always restored on focus or exit!)
                            if (nowThrottled && (profile == PowerProfile.Deep || profile == PowerProfile.Ultra))
                            {
                                ProcessPriorityClass targetPrio = profile == PowerProfile.Ultra
                                    ? ProcessPriorityClass.Idle
                                    : ProcessPriorityClass.BelowNormal;
                                SetBackgroundPriority(p, pid, targetPrio);
                            }
                            else if (nowThrottled && profile == PowerProfile.Eco)
                            {
                                RestorePriority(p, pid);
                            }
                        }
                    }

                    // Show meaningful user apps in the UI list (hide tiny silent system noise)
                    if (!isSystem && (!string.IsNullOrEmpty(title) || memMb >= 45.0 || cpuPct >= 0.5 || nowThrottled || isUserWhite))
                    {
                        AppGuardItem item = new AppGuardItem();
                        item.Pid = pid;
                        item.Name = name;
                        item.WindowTitle = title;
                        item.MemoryMb = Math.Round(memMb, 1);
                        item.CpuPercent = Math.Round(cpuPct, 1);
                        item.IsWhitelisted = isUserWhite;
                        item.IsThrottled = nowThrottled;
                        item.IsProtectedSystem = isEssential;
                        item.IsForeground = isForeground;

                        if (isForeground) item.Status = "Active Window";
                        else if (isUserWhite) item.Status = "Whitelisted";
                        else if (isMediaBrowserProtected) item.Status = "Playing Audio";
                        else if (isEssential) item.Status = "Essential App";
                        else if (nowThrottled) item.Status = "EcoQoS Guard";
                        else item.Status = "Normal";

                        results.Add(item);
                    }
                }
                catch
                {
                }
                finally
                {
                    p.Dispose();
                }
            }

            // Clean up exited PIDs
            List<int> dead = new List<int>();
            foreach (KeyValuePair<int, bool> kv in _throttledPids)
            {
                if (!alivePids.Contains(kv.Key)) dead.Add(kv.Key);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                _throttledPids.Remove(dead[i]);
                _origPriorities.Remove(dead[i]);
            }

            _prevCpuTime.Clear();
            foreach (KeyValuePair<int, TimeSpan> kv in nextCpuTimes)
            {
                _prevCpuTime[kv.Key] = kv.Value;
            }
            _prevSampleTime = now;
            ProtectedCount = protectedCount;

            // Sort by foreground first, then CPU %, then RAM
            results.Sort(delegate(AppGuardItem a, AppGuardItem b)
            {
                if (a.IsForeground != b.IsForeground) return a.IsForeground ? -1 : 1;
                int cpuCmp = b.CpuPercent.CompareTo(a.CpuPercent);
                if (cpuCmp != 0) return cpuCmp;
                return b.MemoryMb.CompareTo(a.MemoryMb);
            });

            return results;
        }

        public void ReleaseAll()
        {
            List<int> pids = new List<int>(_throttledPids.Keys);
            for (int i = 0; i < pids.Count; i++)
            {
                NativeMethods.SetProcessEcoQos(pids[i], false);
                try
                {
                    using (Process p = Process.GetProcessById(pids[i]))
                    {
                        RestorePriority(p, pids[i]);
                    }
                }
                catch
                {
                }
            }
            _throttledPids.Clear();
            _origPriorities.Clear();
        }

        private void SetBackgroundPriority(Process p, int pid, ProcessPriorityClass target)
        {
            try
            {
                if (!_origPriorities.ContainsKey(pid))
                {
                    _origPriorities[pid] = p.PriorityClass;
                }
                if (p.PriorityClass != target)
                {
                    p.PriorityClass = target;
                }
            }
            catch
            {
            }
        }

        private void RestorePriority(Process p, int pid)
        {
            ProcessPriorityClass orig;
            if (_origPriorities.TryGetValue(pid, out orig))
            {
                try
                {
                    if (p.PriorityClass != orig)
                    {
                        p.PriorityClass = orig;
                    }
                }
                catch
                {
                }
                _origPriorities.Remove(pid);
            }
        }

        private bool IsBrowserOrMediaName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            return n == "chrome" || n == "msedge" || n == "firefox" || n == "brave" ||
                   n == "opera" || n == "vivaldi" || n == "arc" || n == "spotify" ||
                   n == "vlc" || n == "mpv" || n == "music.ui" || n == "video.ui";
        }
    }
}
