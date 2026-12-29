using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NotifyGuard
{
    /// <summary>一个被识别到的右下角弹窗候选。</summary>
    internal class PopupWindow
    {
        public IntPtr Handle;
        public Rectangle Rect;
        public string Title;
        public string ClassName;
        public string Process;
        public bool IsToast;
    }

    internal class SweepResult
    {
        public int Found;
        public int Closed;
        public int Failed;
        public long DurationMs;
    }

    /// <summary>
    /// 巡检与关闭逻辑（无状态，每次传入 Config）。
    ///
    /// 检测：在屏幕工作区右下角按 16dip 网格打点 WindowFromPoint，收集命中的窗口句柄，
    /// 再按 类名/进程/标题/位置/尺寸 过滤。
    /// 之所以不用 EnumWindows：Win10 22H2 的通知窗口（ShellExperienceHost 的
    /// Windows.UI.Core.CoreWindow）不在 EnumWindows / Z 序链里，但 WindowFromPoint 能命中。
    ///
    /// 关闭：ShowWindowAsync(SW_HIDE)。实测 WM_CLOSE / UIA Invoke / 模拟点击对它都无效；
    /// 隐藏后新通知到来时系统会重新显示该窗口，不会把通知通道“堵死”。
    /// </summary>
    internal static class Sweeper
    {
        private const string ToastClass = "Windows.UI.Core.CoreWindow";
        private const string ToastProcess = "ShellExperienceHost";

        private static string GetClassName(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(128);
            Native.GetClassName(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetTitle(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }

        private static string GetProcessName(uint pid)
        {
            try
            {
                return Process.GetProcessById((int)pid).ProcessName;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsToastTitle(string title)
        {
            if (title == null) return false;
            string t = title.Trim();
            if (t.Length == 0) return false;
            if (t == "新通知") return true;
            if (t.Equals("New notification", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static List<PopupWindow> Scan(Config cfg, bool verbose)
        {
            List<PopupWindow> list = new List<PopupWindow>();
            Dictionary<long, bool> seen = new Dictionary<long, bool>();

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            float scale = 1f;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    scale = g.DpiX / 96f;
                }
            }
            catch { scale = 1f; }
            if (scale <= 0f) scale = 1f;

            // 右下角 620x520 dip 的巡检区域，16 dip 步长打点
            int regW = (int)(620 * scale);
            int regH = (int)(520 * scale);
            int step = Math.Max(6, (int)(16 * scale));
            if (regW > wa.Width) regW = wa.Width;
            if (regH > wa.Height) regH = wa.Height;
            int x0 = wa.Right - regW;
            int y0 = wa.Bottom - regH;

            for (int y = wa.Bottom - step / 2; y >= y0; y -= step)
            {
                for (int x = wa.Right - step / 2; x >= x0; x -= step)
                {
                    Native.POINT p;
                    p.X = x;
                    p.Y = y;
                    IntPtr h = Native.WindowFromPoint(p);
                    if (h == IntPtr.Zero) continue;
                    long key = h.ToInt64();
                    if (seen.ContainsKey(key)) continue;
                    seen[key] = true;

                    string cls = GetClassName(h);
                    if (cls.Length == 0) continue;

                    bool toastClass = cls == ToastClass;
                    bool extraClass = false;
                    for (int i = 0; i < cfg.ExtraTargets.Count; i++)
                    {
                        if (cls.Equals(cfg.ExtraTargets[i].ClassName, StringComparison.OrdinalIgnoreCase))
                        {
                            extraClass = true;
                            break;
                        }
                    }
                    if (!toastClass && !extraClass) continue;

                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    string proc = GetProcessName(pid);
                    string title = GetTitle(h);

                    bool isToast = toastClass && proc.Equals(ToastProcess, StringComparison.OrdinalIgnoreCase) && IsToastTitle(title);
                    bool isExtra = false;
                    if (!isToast && extraClass)
                    {
                        for (int i = 0; i < cfg.ExtraTargets.Count; i++)
                        {
                            ExtraTarget t = cfg.ExtraTargets[i];
                            if (proc.Equals(t.Process, StringComparison.OrdinalIgnoreCase) && cls.Equals(t.ClassName, StringComparison.OrdinalIgnoreCase))
                            {
                                isExtra = true;
                                break;
                            }
                        }
                    }
                    if (!isToast && !isExtra) continue;
                    if (!Native.IsWindowVisible(h)) continue;

                    Native.RECT r;
                    if (!Native.GetWindowRect(h, out r)) continue;
                    Rectangle rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    if (rect.Width <= 0 || rect.Height <= 0) continue;
                    if (rect.Width > wa.Width / 2) continue;
                    if (rect.Height > (int)(wa.Height * 0.65)) continue;
                    if (rect.Right < wa.Right - (int)(80 * scale)) continue;
                    if (rect.Bottom < wa.Bottom - (int)(24 * scale)) continue;
                    if (isExtra)
                    {
                        // 额外目标再收紧尺寸，避免误伤普通窗口
                        if (rect.Width > (int)(720 * scale) || rect.Height > (int)(480 * scale)) continue;
                    }

                    if (verbose && !isToast)
                    {
                        Log.Info("SKIP candidate hwnd=0x" + key.ToString("X") + " rect=" + rect.Left + "," + rect.Top + "," + rect.Right + "," + rect.Bottom + " title=" + title);
                    }

                    PopupWindow w = new PopupWindow();
                    w.Handle = h;
                    w.Rect = rect;
                    w.Title = title;
                    w.ClassName = cls;
                    w.Process = proc;
                    w.IsToast = isToast;
                    list.Add(w);
                }
            }
            return list;
        }

        private static bool Dismiss(PopupWindow w)
        {
            Native.ShowWindowAsync(w.Handle, Native.SW_HIDE);
            for (int i = 0; i < 25; i++)
            {
                Thread.Sleep(12);
                if (!Native.IsWindow(w.Handle)) return true;
                if (!Native.IsWindowVisible(w.Handle)) return true;
            }
            try { Native.ShowWindow(w.Handle, Native.SW_HIDE); } catch { }
            Thread.Sleep(20);
            if (!Native.IsWindow(w.Handle)) return true;
            return !Native.IsWindowVisible(w.Handle);
        }

        public static SweepResult Run(Config cfg, string trigger, bool verbose)
        {
            SweepResult res = new SweepResult();
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                List<PopupWindow> toasts = Scan(cfg, verbose);
                res.Found = toasts.Count;
                for (int i = 0; i < toasts.Count; i++)
                {
                    PopupWindow w = toasts[i];
                    bool ok = Dismiss(w);
                    string desc = "hwnd=0x" + w.Handle.ToInt64().ToString("X")
                        + " rect=" + w.Rect.Left + "," + w.Rect.Top + "," + w.Rect.Right + "," + w.Rect.Bottom
                        + " kind=" + (w.IsToast ? "toast" : "extra")
                        + " proc=" + w.Process + " class=" + w.ClassName + " title=" + w.Title;
                    if (ok)
                    {
                        res.Closed++;
                        Log.Info("CLOSE [" + trigger + "] " + desc);
                    }
                    else
                    {
                        res.Failed++;
                        Log.Info("FAIL  [" + trigger + "] " + desc);
                    }
                }
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
                if (verbose || res.Found > 0 || res.Failed > 0)
                {
                    Log.Info("SWEEP [" + trigger + "] found=" + res.Found + " closed=" + res.Closed + " failed=" + res.Failed + " ms=" + res.DurationMs);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
                Log.Info("ERROR sweep [" + trigger + "]: " + ex.Message);
            }
            return res;
        }
    }
}
