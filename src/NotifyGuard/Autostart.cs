using System;
using System.IO;
using Microsoft.Win32;

namespace NotifyGuard
{
    /// <summary>当前用户登录自启（HKCU\...\Run 下的 NotifyGuard 值）。</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "NotifyGuard";

        public static string CommandLine(string exePath)
        {
            return "\"" + exePath + "\" --minimized";
        }

        public static bool IsEnabled(string exePath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    object v = k.GetValue(RunValue);
                    if (v == null) return false;
                    return v.ToString().IndexOf(exePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool Set(bool on, string exePath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return false;
                    if (on) k.SetValue(RunValue, CommandLine(exePath));
                    else k.DeleteValue(RunValue, false);
                }
                Log.Info("AUTOSTART " + (on ? "enabled" : "disabled") + " value=" + CommandLine(exePath));
                return true;
            }
            catch (Exception ex)
            {
                Log.Info("AUTOSTART error: " + ex.Message);
                return false;
            }
        }
    }
}
