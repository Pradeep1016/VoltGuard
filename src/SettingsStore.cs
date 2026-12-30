using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace VoltGuard
{
    public static class SettingsStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "VoltGuard";

        public static string DataDir
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "VoltGuard");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDir, "settings.json"); }
        }

        public static string SnapshotPath
        {
            get { return Path.Combine(DataDir, "original_state.json"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(DataDir, "voltguard.log"); }
        }

        private static void EnsureDir()
        {
            if (!Directory.Exists(DataDir))
            {
                Directory.CreateDirectory(DataDir);
            }
        }

        public static AppSettings LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return new AppSettings();
                }
                string json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                    AppSettings s = ser.ReadObject(ms) as AppSettings;
                    if (s != null)
                    {
                        s.EnsureDefaults();
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                Log("LoadSettings error: " + ex.Message);
            }
            return new AppSettings();
        }

        public static void SaveSettings(AppSettings settings)
        {
            try
            {
                EnsureDir();
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                    ser.WriteObject(ms, settings);
                    string json = Encoding.UTF8.GetString(ms.ToArray());
                    File.WriteAllText(SettingsPath, json, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                Log("SaveSettings error: " + ex.Message);
            }
        }

        public static OriginalState LoadSnapshot()
        {
            try
            {
                if (!File.Exists(SnapshotPath))
                {
                    return new OriginalState();
                }
                string json = File.ReadAllText(SnapshotPath, Encoding.UTF8);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(OriginalState));
                    OriginalState s = ser.ReadObject(ms) as OriginalState;
                    if (s != null) return s;
                }
            }
            catch (Exception ex)
            {
                Log("LoadSnapshot error: " + ex.Message);
            }
            return new OriginalState();
        }

        public static void SaveSnapshot(OriginalState state)
        {
            try
            {
                EnsureDir();
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(OriginalState));
                    ser.WriteObject(ms, state);
                    string json = Encoding.UTF8.GetString(ms.ToArray());
                    File.WriteAllText(SnapshotPath, json, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                Log("SaveSnapshot error: " + ex.Message);
            }
        }

        public static void ClearSnapshot()
        {
            try
            {
                if (File.Exists(SnapshotPath))
                {
                    File.Delete(SnapshotPath);
                }
            }
            catch
            {
            }
        }

        public static bool SetStartWithWindows(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return false;
                    if (enabled)
                    {
                        key.SetValue(RunValueName, "\"" + exePath + "\" --minimized", RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(RunValueName) != null)
                        {
                            key.DeleteValue(RunValueName, false);
                        }
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log("SetStartWithWindows error: " + ex.Message);
                return false;
            }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    return key.GetValue(RunValueName) != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void Log(string message)
        {
            try
            {
                EnsureDir();
                FileInfo fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 256 * 1024)
                {
                    File.Delete(LogPath);
                }
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine;
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
            catch
            {
            }
        }
    }
}
