using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace NotifyGuard
{
    /// <summary>托盘图标、右键菜单、定时器与统计。</summary>
    internal class TrayApp : ApplicationContext
    {
        private readonly string _exeDir;
        private readonly string _iniPath;
        private Config _cfg;
        private readonly StateStore _state;
        private readonly EventWaitHandle _exitEvent;
        private readonly NotifyIcon _icon;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _itemHeader;
        private readonly ToolStripMenuItem _itemPeriodic;
        private readonly ToolStripMenuItem _itemRealtime;
        private readonly ToolStripMenuItem _itemInterval;
        private readonly ToolStripMenuItem _itemPause;
        private readonly ToolStripMenuItem _itemPauseResume;
        private readonly ToolStripMenuItem _itemAutostart;
        private readonly Timer _periodicTimer;
        private readonly Timer _realtimeTimer;
        private readonly Timer _startupTimer;
        private readonly Timer _ipcTimer;
        private readonly Icon _trayIcon;

        private DateTime _pausedUntil = DateTime.MinValue;
        private bool _pausedForever = false;
        private DateTime _lastSweep = DateTime.MinValue;
        private DateTime _lastStateSave = DateTime.MinValue;
        private bool _exited = false;

        public TrayApp(string exeDir, Config cfg, EventWaitHandle exitEvent)
        {
            _exeDir = exeDir;
            _iniPath = cfg.FilePath;
            _cfg = cfg;
            _exitEvent = exitEvent;
            _state = new StateStore(Path.Combine(exeDir, "NotifyGuard.state"));
            _lastSweep = _state.LastSweep;

            _menu = new ContextMenuStrip();
            _itemHeader = new ToolStripMenuItem("通知巡检");
            _itemHeader.Enabled = false;
            _menu.Items.Add(_itemHeader);
            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem itemSweep = new ToolStripMenuItem("立即巡检");
            itemSweep.Click += delegate { RunSweep("manual", true, true); };
            _menu.Items.Add(itemSweep);

            _itemPeriodic = new ToolStripMenuItem("定期巡检");
            _itemPeriodic.Click += delegate
            {
                _cfg.PeriodicEnabled = !_cfg.PeriodicEnabled;
                _cfg.Save();
                ApplyConfig();
                UpdateUi();
                Log.Info("CONFIG periodic_enabled=" + (_cfg.PeriodicEnabled ? "1" : "0"));
            };
            _menu.Items.Add(_itemPeriodic);

            _itemInterval = new ToolStripMenuItem("巡检间隔");
            int[] choices = new int[] { 1, 3, 5, 10, 15, 30, 60 };
            for (int i = 0; i < choices.Length; i++)
            {
                int minutes = choices[i];
                ToolStripMenuItem sub = new ToolStripMenuItem(minutes + " 分钟");
                sub.Tag = minutes;
                sub.Click += delegate
                {
                    _cfg.IntervalMinutes = minutes;
                    _cfg.Save();
                    ApplyConfig();
                    UpdateUi();
                    Log.Info("CONFIG interval_minutes=" + minutes);
                };
                _itemInterval.DropDownItems.Add(sub);
            }
            _menu.Items.Add(_itemInterval);

            _itemRealtime = new ToolStripMenuItem("实时拦截新弹窗");
            _itemRealtime.Click += delegate
            {
                _cfg.RealtimeEnabled = !_cfg.RealtimeEnabled;
                _cfg.Save();
                ApplyConfig();
                UpdateUi();
                Log.Info("CONFIG realtime_enabled=" + (_cfg.RealtimeEnabled ? "1" : "0"));
            };
            _menu.Items.Add(_itemRealtime);

            _itemPause = new ToolStripMenuItem("暂停巡检");
            ToolStripMenuItem pause30 = new ToolStripMenuItem("暂停 30 分钟");
            pause30.Click += delegate { Pause(DateTime.Now.AddMinutes(30), false); };
            ToolStripMenuItem pause60 = new ToolStripMenuItem("暂停 1 小时");
            pause60.Click += delegate { Pause(DateTime.Now.AddHours(1), false); };
            ToolStripMenuItem pauseForever = new ToolStripMenuItem("暂停直到程序退出");
            pauseForever.Click += delegate { Pause(DateTime.MinValue, true); };
            _itemPauseResume = new ToolStripMenuItem("恢复巡检");
            _itemPauseResume.Click += delegate { Resume("menu"); };
            _itemPause.DropDownItems.Add(pause30);
            _itemPause.DropDownItems.Add(pause60);
            _itemPause.DropDownItems.Add(pauseForever);
            _itemPause.DropDownItems.Add(new ToolStripSeparator());
            _itemPause.DropDownItems.Add(_itemPauseResume);
            _menu.Items.Add(_itemPause);

            _menu.Items.Add(new ToolStripSeparator());

            _itemAutostart = new ToolStripMenuItem("开机自启");
            _itemAutostart.Click += delegate
            {
                bool want = !Autostart.IsEnabled(Application.ExecutablePath);
                if (!Autostart.Set(want, Application.ExecutablePath))
                {
                    MessageBox.Show("写入开机自启失败，详情见日志。", "通知巡检", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                UpdateUi();
            };
            _menu.Items.Add(_itemAutostart);

            ToolStripMenuItem itemLog = new ToolStripMenuItem("查看日志");
            itemLog.Click += delegate { OpenInNotepad(Log.FilePath); };
            _menu.Items.Add(itemLog);

            ToolStripMenuItem itemConfig = new ToolStripMenuItem("编辑配置文件");
            itemConfig.Click += delegate { OpenInNotepad(_iniPath); };
            _menu.Items.Add(itemConfig);

            _menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem itemExit = new ToolStripMenuItem("退出");
            itemExit.Click += delegate { ExitApp("menu"); };
            _menu.Items.Add(itemExit);

            _menu.Opening += delegate
            {
                CheckPauseExpiry();
                ReloadConfigIfChanged();
                UpdateUi();
            };

            _trayIcon = LoadTrayIcon();
            _icon = new NotifyIcon();
            _icon.Icon = _trayIcon;
            _icon.Text = "通知巡检";
            _icon.ContextMenuStrip = _menu;
            _icon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RunSweep("manual", true, true);
            };
            _icon.Visible = true;

            _periodicTimer = new Timer();
            _periodicTimer.Tick += delegate { OnTimerTick("periodic"); };
            _realtimeTimer = new Timer();
            _realtimeTimer.Tick += delegate { OnTimerTick("realtime"); };
            _startupTimer = new Timer();
            _startupTimer.Interval = 1200;
            _startupTimer.Tick += delegate
            {
                _startupTimer.Stop();
                OnTimerTick("startup");
            };
            _ipcTimer = new Timer();
            _ipcTimer.Interval = 500;
            _ipcTimer.Tick += delegate
            {
                CheckPauseExpiry();
                if (_exitEvent.WaitOne(0)) ExitApp("cli");
            };
            _ipcTimer.Start();

            ApplyConfig();
            UpdateUi();
            _startupTimer.Start();

            Log.Info("START version=" + Program.Version + " exe=" + Application.ExecutablePath
                + " interval=" + _cfg.IntervalMinutes + "min periodic=" + _cfg.PeriodicEnabled
                + " realtime=" + _cfg.RealtimeEnabled + "(" + _cfg.RealtimeSeconds + "s)"
                + " extra_targets=" + _cfg.ExtraTargets.Count
                + " autostart=" + Autostart.IsEnabled(Application.ExecutablePath));
        }

        private Icon LoadTrayIcon()
        {
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ico != null) return ico;
            }
            catch { }
            return SystemIcons.Information;
        }

        private static void OpenInNotepad(string path)
        {
            try
            {
                if (path == null) return;
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                Log.Info("open file error: " + ex.Message);
            }
        }

        private bool IsPaused
        {
            get { return _pausedForever || (_pausedUntil != DateTime.MinValue && DateTime.Now < _pausedUntil); }
        }

        private void Pause(DateTime until, bool forever)
        {
            _pausedForever = forever;
            _pausedUntil = forever ? DateTime.MinValue : until;
            if (forever) Log.Info("PAUSE until exit");
            else Log.Info("PAUSE until " + until.ToString("yyyy-MM-dd HH:mm:ss"));
            UpdateUi();
        }

        private void Resume(string source)
        {
            _pausedForever = false;
            _pausedUntil = DateTime.MinValue;
            Log.Info("RESUME (" + source + ")");
            UpdateUi();
        }

        private void CheckPauseExpiry()
        {
            if (_pausedUntil != DateTime.MinValue && DateTime.Now >= _pausedUntil)
            {
                _pausedUntil = DateTime.MinValue;
                Log.Info("RESUME (timer) pause expired");
                UpdateUi();
            }
        }

        private string PauseRemaining()
        {
            if (_pausedForever) return "直到退出前已暂停";
            TimeSpan left = _pausedUntil - DateTime.Now;
            if (left <= TimeSpan.Zero) return "即将恢复";
            if (left.TotalMinutes >= 1) return ((int)Math.Ceiling(left.TotalMinutes)) + " 分钟后恢复";
            return ((int)Math.Ceiling(left.TotalSeconds)) + " 秒后恢复";
        }

        private void ApplyConfig()
        {
            _periodicTimer.Stop();
            _periodicTimer.Interval = Math.Max(1, _cfg.IntervalMinutes) * 60000;
            if (_cfg.PeriodicEnabled) _periodicTimer.Start();

            _realtimeTimer.Stop();
            _realtimeTimer.Interval = Math.Max(1, _cfg.RealtimeSeconds) * 1000;
            if (_cfg.RealtimeEnabled) _realtimeTimer.Start();
        }

        private void UpdateUi()
        {
            bool paused = IsPaused;
            string header = "通知巡检 · 今日已关闭 " + _state.ClosedToday + " 条";
            if (paused) header += " · 已暂停";
            _itemHeader.Text = header;

            _itemPeriodic.Checked = _cfg.PeriodicEnabled;
            _itemRealtime.Checked = _cfg.RealtimeEnabled;
            _itemRealtime.Text = "实时拦截新弹窗（每 " + _cfg.RealtimeSeconds + " 秒）";
            _itemInterval.Text = "巡检间隔（当前 " + _cfg.IntervalMinutes + " 分钟）";
            _itemPauseResume.Enabled = paused;
            _itemPause.Text = paused ? "暂停巡检（" + PauseRemaining() + "）" : "暂停巡检";
            _itemAutostart.Checked = Autostart.IsEnabled(Application.ExecutablePath);

            for (int i = 0; i < _itemInterval.DropDownItems.Count; i++)
            {
                ToolStripMenuItem sub = _itemInterval.DropDownItems[i] as ToolStripMenuItem;
                if (sub != null && sub.Tag is int) sub.Checked = ((int)sub.Tag == _cfg.IntervalMinutes);
            }

            string tip = "通知巡检｜今日已关 " + _state.ClosedToday + " 条";
            if (paused) tip = "通知巡检｜" + PauseRemaining() + "｜今日已关 " + _state.ClosedToday + " 条";
            else if (_lastSweep != DateTime.MinValue) tip += "｜上次 " + _lastSweep.ToString("HH:mm");
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _icon.Text = tip;
        }

        private void ReloadConfigIfChanged()
        {
            if (!_cfg.IsFileChanged()) return;
            _cfg = Config.Load(_iniPath);
            ApplyConfig();
            Log.Info("CONFIG reloaded interval=" + _cfg.IntervalMinutes + "min periodic=" + _cfg.PeriodicEnabled
                + " realtime=" + _cfg.RealtimeEnabled + "(" + _cfg.RealtimeSeconds + "s)"
                + " extra_targets=" + _cfg.ExtraTargets.Count);
        }

        private void OnTimerTick(string trigger)
        {
            if (_exited) return;
            CheckPauseExpiry();
            if (IsPaused) return;
            RunSweep(trigger, false, false);
        }

        private void RunSweep(string trigger, bool verbose, bool manual)
        {
            ReloadConfigIfChanged();
            SweepResult r = Sweeper.Run(_cfg, trigger, verbose);
            DateTime now = DateTime.Now;
            _lastSweep = now;
            if (r.Closed > 0)
            {
                _state.AddClosed(r.Closed, now);
                _lastStateSave = now;
            }
            else
            {
                bool persist = (now - _lastStateSave).TotalSeconds >= 60;
                _state.Touch(now, persist);
                if (persist) _lastStateSave = now;
            }
            UpdateUi();
        }

        private void ExitApp(string why)
        {
            if (_exited) return;
            _exited = true;
            Log.Info("EXIT by " + why);
            try { _ipcTimer.Stop(); _periodicTimer.Stop(); _realtimeTimer.Stop(); _startupTimer.Stop(); }
            catch { }
            try { _state.Save(); } catch { }
            try { _icon.Visible = false; _icon.Dispose(); } catch { }
            ExitThread();
        }
    }
}
