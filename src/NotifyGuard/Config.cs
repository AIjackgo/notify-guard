using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NotifyGuard
{
    /// <summary>额外要隐藏的右下角弹窗规则：进程名 + 窗口类名（精确匹配）。</summary>
    internal class ExtraTarget
    {
        public string Process;
        public string ClassName;

        public override string ToString()
        {
            return Process + "|" + ClassName;
        }
    }

    /// <summary>NotifyGuard.ini 的读写、校验和“文件被改过”检测。</summary>
    internal class Config
    {
        public int IntervalMinutes = 5;
        public bool PeriodicEnabled = true;
        public bool RealtimeEnabled = false;
        public int RealtimeSeconds = 2;
        public List<ExtraTarget> ExtraTargets = new List<ExtraTarget>();
        public string FilePath;
        public DateTime StampUtc = DateTime.MinValue;

        private const string Header =
            "# NotifyGuard 配置文件\n" +
            "# 用记事本改完保存即可自动生效（无需重启）；托盘菜单里的开关也会写回本文件。\n" +
            "#\n" +
            "# interval_minutes  定期巡检间隔，单位分钟（1-1440）\n" +
            "# periodic_enabled  定期巡检开关（1 开 / 0 关）\n" +
            "# realtime_enabled  实时拦截开关：每隔 realtime_seconds 秒轻量扫一次（1 开 / 0 关）\n" +
            "# realtime_seconds  实时拦截间隔，单位秒（1-60）\n" +
            "# extra_targets     额外要隐藏的右下角弹窗（高级用法，默认留空）\n" +
            "#                   格式：进程名|窗口类名，多项用分号 ; 分隔\n" +
            "#                   例：extra_targets=SomeApp.exe|SomePopupClass\n";

        public static bool ParseSwitch(string v)
        {
            if (v == null) return false;
            v = v.Trim();
            return v == "1"
                || v.Equals("true", StringComparison.OrdinalIgnoreCase)
                || v.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || v.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        public static Config Load(string path)
        {
            Config c = new Config();
            c.FilePath = path;
            if (!File.Exists(path))
            {
                c.Save();
                return c;
            }
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "interval_minutes")
                    {
                        int n;
                        if (int.TryParse(v, out n)) c.IntervalMinutes = Math.Max(1, Math.Min(1440, n));
                    }
                    else if (k == "periodic_enabled")
                    {
                        c.PeriodicEnabled = ParseSwitch(v);
                    }
                    else if (k == "realtime_enabled")
                    {
                        c.RealtimeEnabled = ParseSwitch(v);
                    }
                    else if (k == "realtime_seconds")
                    {
                        int n;
                        if (int.TryParse(v, out n)) c.RealtimeSeconds = Math.Max(1, Math.Min(60, n));
                    }
                    else if (k == "extra_targets")
                    {
                        c.ExtraTargets = ParseTargets(v);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Info("CONFIG load error: " + ex.Message);
            }
            try { c.StampUtc = File.GetLastWriteTimeUtc(path); } catch { }
            return c;
        }

        private static List<ExtraTarget> ParseTargets(string v)
        {
            List<ExtraTarget> list = new List<ExtraTarget>();
            if (v == null) return list;
            string[] parts = v.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) continue;
                int bar = p.IndexOf('|');
                if (bar <= 0 || bar >= p.Length - 1) continue;
                ExtraTarget t = new ExtraTarget();
                t.Process = p.Substring(0, bar).Trim();
                t.ClassName = p.Substring(bar + 1).Trim();
                if (t.Process.Length > 0 && t.ClassName.Length > 0) list.Add(t);
            }
            return list;
        }

        /// <summary>ini 文件在磁盘上是否被改过（用于热重载）。</summary>
        public bool IsFileChanged()
        {
            try
            {
                if (!File.Exists(FilePath)) return false;
                return File.GetLastWriteTimeUtc(FilePath) != StampUtc;
            }
            catch
            {
                return false;
            }
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append(Header);
                sb.AppendLine("interval_minutes=" + IntervalMinutes.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("periodic_enabled=" + (PeriodicEnabled ? "1" : "0"));
                sb.AppendLine("realtime_enabled=" + (RealtimeEnabled ? "1" : "0"));
                sb.AppendLine("realtime_seconds=" + RealtimeSeconds.ToString(CultureInfo.InvariantCulture));
                if (ExtraTargets.Count > 0)
                {
                    string[] parts = new string[ExtraTargets.Count];
                    for (int i = 0; i < parts.Length; i++) parts[i] = ExtraTargets[i].ToString();
                    sb.AppendLine("extra_targets=" + string.Join(";", parts));
                }
                else
                {
                    sb.AppendLine("extra_targets=");
                }
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
                try { StampUtc = File.GetLastWriteTimeUtc(FilePath); } catch { }
            }
            catch (Exception ex)
            {
                Log.Info("CONFIG save error: " + ex.Message);
            }
        }
    }
}
