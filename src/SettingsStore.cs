using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace IPadAudioBridge
{
    public sealed class AppSettings
    {
        public string LastDeviceId { get; set; }
        public string LastDeviceName { get; set; }
        public bool AutoReconnect { get; set; }
        public bool MinimizeToTray { get; set; }

        public AppSettings()
        {
            LastDeviceId = string.Empty;
            LastDeviceName = string.Empty;
            AutoReconnect = true;
            MinimizeToTray = true;
        }
    }

    public static class SettingsStore
    {
        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iPadAudioBridge";

        private static string SettingsDirectory
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "iPadAudioBridge");
            }
        }

        private static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static AppSettings Load()
        {
            AppSettings settings = new AppSettings();
            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return settings;
                }

                string[] lines = File.ReadAllLines(SettingsPath, Encoding.UTF8);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    int idx = line.IndexOf('=');
                    if (idx <= 0)
                    {
                        continue;
                    }

                    string key = line.Substring(0, idx).Trim();
                    string val = line.Substring(idx + 1).Trim();

                    if (key == "LastDeviceId")
                    {
                        settings.LastDeviceId = val;
                    }
                    else if (key == "LastDeviceName")
                    {
                        settings.LastDeviceName = val;
                    }
                    else if (key == "AutoReconnect")
                    {
                        bool parsed;
                        if (bool.TryParse(val, out parsed))
                        {
                            settings.AutoReconnect = parsed;
                        }
                    }
                    else if (key == "MinimizeToTray")
                    {
                        bool parsed;
                        if (bool.TryParse(val, out parsed))
                        {
                            settings.MinimizeToTray = parsed;
                        }
                    }
                }
            }
            catch
            {
                // Ignore corrupt/unreadable settings and fall back to defaults.
            }

            return settings;
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                if (!Directory.Exists(SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsDirectory);
                }

                var sb = new StringBuilder();
                sb.AppendLine("# iPad Audio Bridge settings");
                sb.AppendLine("LastDeviceId=" + (settings.LastDeviceId ?? string.Empty));
                sb.AppendLine("LastDeviceName=" + (settings.LastDeviceName ?? string.Empty));
                sb.AppendLine("AutoReconnect=" + settings.AutoReconnect);
                sb.AppendLine("MinimizeToTray=" + settings.MinimizeToTray);

                File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // Best-effort persistence.
            }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetStartWithWindows(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    if (enabled)
                    {
                        key.SetValue(RunValueName, "\"" + exePath + "\" --minimized");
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
            catch
            {
                return false;
            }
        }
    }
}
