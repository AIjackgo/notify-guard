using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace NotifyGuard
{
    internal static class Program
    {
        public const string AppName = "NotifyGuard";
        public const string Version = "1.1.0";
        public const string MutexName = "Local\\NotifyGuard.SingleInstance";
        public const string ExitEventName = "Local\\NotifyGuard.Exit";

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            bool flagSweep = false, flagStatus = false, flagVersion = false, flagHelp = false;
            bool flagExit = false, flagInstall = false, flagRemove = false;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--sweep") flagSweep = true;
                else if (a == "--status") flagStatus = true;
                else if (a == "--version" || a == "-v") flagVersion = true;
                else if (a == "--help" || a == "-h" || a == "/?") flagHelp = true;
                else if (a == "--exit") flagExit = true;
                else if (a == "--install-autostart") flagInstall = true;
                else if (a == "--remove-autostart") flagRemove = true;
                else if (a == "--minimized") { /* 开机自启参数，兼容保留 */ }
            }

            bool cli = flagSweep || flagStatus || flagVersion || flagHelp || flagExit || flagInstall || flagRemove;
            if (cli)
            {
                InitConsole();
                return RunCli(exeDir, flagSweep, flagStatus, flagVersion, flagHelp, flagExit, flagInstall, flagRemove);
            }

            Native.SetProcessDPIAware();
            Log.Init(Path.Combine(exeDir, "NotifyGuard.log"));
            Config cfg = Config.Load(Path.Combine(exeDir, "NotifyGuard.ini"));

            bool createdNew = false;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("通知巡检已经在托盘中运行了。\r\n右键托盘图标（可能在 ^ 折叠区）可以打开菜单。", "通知巡检", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Log.Info("THREAD-EXCEPTION: " + e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    Log.Info("UNHANDLED-EXCEPTION: " + e.ExceptionObject);
                };
                using (EventWaitHandle exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName))
                {
                    exitEvent.Reset();
                    using (TrayApp app = new TrayApp(exeDir, cfg, exitEvent))
                    {
                        Application.Run(app);
                    }
                }
            }
            return 0;
        }

        private static void InitConsole()
        {
            try { AttachConsole(-1); } catch { }
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        }

        private static int RunCli(string exeDir, bool sweep, bool status, bool version, bool help, bool exit, bool install, bool remove)
        {
            string exe = typeof(Program).Assembly.Location;

            if (help)
            {
                PrintHelp();
                return 0;
            }
            if (version)
            {
                Console.WriteLine(AppName + " " + Version);
                return 0;
            }

            if (install || remove)
            {
                Log.Init(Path.Combine(exeDir, "NotifyGuard.log"));
                bool ok = Autostart.Set(install, exe);
                if (!ok)
                {
                    Console.WriteLine("autostart change failed (see NotifyGuard.log)");
                    return 1;
                }
                Console.WriteLine(install ? "autostart enabled: " + Autostart.CommandLine(exe) : "autostart disabled");
                return 0;
            }

            if (exit)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ExitEventName))
                    {
                        ev.Set();
                    }
                    Console.WriteLine("exit signal sent");
                    return 0;
                }
                catch (Exception)
                {
                    Console.WriteLine("NotifyGuard is not running");
                    return 1;
                }
            }

            if (status)
            {
                bool running = false;
                try
                {
                    using (Mutex m = Mutex.OpenExisting(MutexName))
                    {
                        running = true;
                    }
                }
                catch (Exception)
                {
                    running = false;
                }
                StateStore st = new StateStore(Path.Combine(exeDir, "NotifyGuard.state"));
                Console.WriteLine(AppName + " " + Version);
                Console.WriteLine("running=" + (running ? "true" : "false"));
                Console.WriteLine("date=" + st.Date);
                Console.WriteLine("closed_today=" + st.ClosedToday);
                Console.WriteLine("closed_total=" + st.ClosedTotal);
                Console.WriteLine("last_sweep=" + (st.LastSweep == DateTime.MinValue ? "-" : st.LastSweep.ToString("yyyy-MM-dd HH:mm:ss")));
                return running ? 0 : 1;
            }

            if (sweep)
            {
                Native.SetProcessDPIAware();
                Log.Init(Path.Combine(exeDir, "NotifyGuard.log"));
                Config cfg = Config.Load(Path.Combine(exeDir, "NotifyGuard.ini"));
                SweepResult r = Sweeper.Run(cfg, "cli", true);
                Console.WriteLine(AppName + " sweep: found=" + r.Found + " closed=" + r.Closed + " failed=" + r.Failed + " ms=" + r.DurationMs);
                return 0;
            }
            return 0;
        }

        private static void PrintHelp()
        {
            Console.WriteLine(AppName + " " + Version + " — Windows 托盘通知巡检");
            Console.WriteLine();
            Console.WriteLine("用法：");
            Console.WriteLine("  NotifyGuard.exe                    启动托盘程序（已运行则只提示）");
            Console.WriteLine("  NotifyGuard.exe --minimized        同上（开机自启用，兼容参数）");
            Console.WriteLine("  NotifyGuard.exe --sweep            立即巡检一次并退出");
            Console.WriteLine("  NotifyGuard.exe --status           打印是否在运行 + 今日/累计统计");
            Console.WriteLine("  NotifyGuard.exe --exit             让正在运行的实例优雅退出");
            Console.WriteLine("  NotifyGuard.exe --install-autostart  写入当前用户开机自启（HKCU Run）");
            Console.WriteLine("  NotifyGuard.exe --remove-autostart   取消开机自启");
            Console.WriteLine("  NotifyGuard.exe --version          打印版本");
            Console.WriteLine("  NotifyGuard.exe --help             显示本帮助");
            Console.WriteLine();
            Console.WriteLine("退出码：--status 运行中 0 / 未运行 1；--exit 发送成功 0 / 未运行 1；其余成功 0。");
            Console.WriteLine("配置：同目录 NotifyGuard.ini（保存后自动生效）；日志：NotifyGuard.log。");
        }
    }
}
