# 开发文档（DEVELOPMENT）

本文记录 NotifyGuard 的实现原理、在 Windows 10 上的实测结论、调试方法和踩过的坑。想改代码之前先看一遍，能省很多时间。

## 1. 架构

```
Program.cs     入口。解析命令行（--sweep / --status / --exit / --install-autostart / …）；
               默认走 GUI：单实例 Mutex → 载入配置 → 创建退出事件 → Application.Run(TrayApp)
TrayApp.cs     ApplicationContext：NotifyIcon + ContextMenuStrip + 4 个 WinForms Timer
               （periodic / realtime / startup / ipc），暂停状态机，配置热重载，统计落盘
Sweeper.cs     无状态巡检：Scan() 用 WindowFromPoint 网格打点找候选窗口；Run() 逐个隐藏并写日志
Config.cs      NotifyGuard.ini 解析/校验（越界夹取）/保存；extra_targets 规则；mtime 变化检测
StateStore.cs  NotifyGuard.state：date / closed_today / closed_total / last_sweep
Autostart.cs   HKCU\Software\Microsoft\Windows\CurrentVersion\Run 读写
Log.cs         追加写日志，>1MB 轮转 .old；任何异常吞掉（日志不能拖垮主功能）
Native.cs      user32 P/Invoke：WindowFromPoint / GetWindowRect / GetClassName / GetWindowText /
               IsWindowVisible / IsWindow / ShowWindowAsync / ShowWindow / SetProcessDPIAware …
AssemblyInfo.cs 版本 1.1.0.0
app.manifest   asInvoker / supportedOS Win10 / dpiAware=true
```

约束：**C# 5 语法**（.NET Framework 4.x 的 `csc.exe` 不支持新语法：不能用字符串插值 `$""`、`?.`、`nameof`、表达式体成员、`out var` 等）、**无第三方依赖**（只引用 System.Windows.Forms / System.Drawing）、**源码文件 UTF-8 带 BOM**（配合 `/codepage:65001`，中文注释和字符串才不会乱码）。

## 2. 关键原理与实测结论（Windows 10 22H2 / 19045，200% DPI 缩放测试机）

### 2.1 通知弹窗是什么窗口

- 进程 `ShellExperienceHost.exe`
- 窗口类 `Windows.UI.Core.CoreWindow`
- 窗口标题 `新通知`（英文系统 `New notification`）
- 贴在主屏工作区**右下角**，宽度约 396 逻辑像素，高度随通知条数变化（实测出现 31～45 行高矩形，`1524,789,1920,1040` → `1524,846,1920,1040` 这种）
- 系统**复用**同一个窗口句柄来显示后续通知（隐藏后句柄仍然有效，IsWindow=true，下次来通知系统会再次 Show 它）

### 2.2 为什么必须用 WindowFromPoint 打点，而不能用 EnumWindows

实测（同一时刻、同一个可见的通知窗口）：

| 手段 | 结果 |
| --- | --- |
| `EnumWindows` / `EnumDesktopWindows` / `GetTopWindow`+`GetWindow(GW_HWNDNEXT)` 遍历 | **枚举不到**这个窗口（同一桌面、同一窗口站 WinSta0） |
| `WindowFromPoint` 在右下角区域打点 | **100% 命中**该窗口句柄 |
| `AutomationElement.FromHandle(hwnd)` | 可以拿到 UI 树（ToastCenterScrollViewer / NormalToastView / DismissButton / TitleText…），但很多子元素 BoundingRectangle 为 inf |

所以 `Sweeper.Scan` 的做法：在主屏工作区右下角 **620×520 dip** 的区域里按 **16 dip** 网格打点 `WindowFromPoint`，对命中句柄去重后过滤：

1. 类名 == `Windows.UI.Core.CoreWindow`（或命中 `extra_targets` 里的类名）
2. 进程名 == `ShellExperienceHost`（toast 路径）
3. 标题 == `新通知` / `New notification`
4. `IsWindowVisible` 为真
5. `GetWindowRect`：宽高 > 0；宽 ≤ 屏宽/2；高 ≤ 屏高×0.65；右边界 ≥ 工作区右边界−80dip；下边界 ≥ 工作区下边界−24dip
6. （仅 extra_targets）宽 ≤ 720dip 且高 ≤ 480dip，进程+类名都要精确匹配

### 2.3 怎么“关掉”它（实测对比）

在同一台机器、同一个真实通知上实测：

| 手段 | 弹窗是否消失 |
| --- | --- |
| `PostMessage(WM_CLOSE)` / `WM_SYSCOMMAND` | ❌ 无效（窗口还在） |
| UIA：找到 `DismissButton` 并 `Invoke()` | ❌ 无效（弹窗还在，只多了一句「将通知移动到操作中心」提示） |
| 模拟鼠标点击 × 按钮（SendInput 点击真实坐标） | ❌ 无效 |
| `PostMessage(WM_LBUTTONDOWN/UP)` 到客户区 | ❌ 无效 |
| `ToastNotificationManager.History.Clear(aumid)` | ❌ 只清操作中心历史，屏幕上的横幅仍在（还会删通知，**不要**用） |
| **`ShowWindowAsync(hwnd, SW_HIDE)`** | ✅ 立刻消失（`IsWindowVisible` 变 false，截图确认）；`IsWindow` 仍为 true |

**重要验证**：隐藏之后，系统来了新通知会**重新显示**这个窗口（实测连续多条新通知都能被正常显示→被巡检关闭），不会把通知通道堵死；它也不会阻止通知进入通知中心。所以这只是一个“把横幅从屏幕上收起来”的效果，不是删除通知。

### 2.4 DPI 与坐标

- 进程必须 DPI aware（manifest `dpiAware=true` + 启动时 `SetProcessDPIAware()`），否则拿到的坐标是虚拟化的逻辑坐标。
- DPI aware 后，`Screen.PrimaryScreen.WorkingArea`、`GetWindowRect`、`WindowFromPoint` 都在同一个物理像素坐标系里；`Graphics.FromHwnd(IntPtr.Zero).DpiX / 96f` 得到缩放比例，代码用它把“dip 数值”（区域大小、步长、阈值）换算成像素。
- 实测机：2560×1440 物理屏、缩放 128%，工作区 2560×1400，窗口 rect 例：`2164,1149,2560,1400`。

### 2.5 其它行为

- 系统一次只显示一条通知横幅；新的排队等前一条消失（隐藏）后再显示。
- 用 WinRT `ToastNotificationManager.CreateToastNotifier(aumid).Show()` 发测试通知：能用已注册 AUMID 的应用（如某个安装过的 Electron/UWP 应用的 AppUserModelId）发出**真正可见**的横幅；用 PowerShell 的 AUMID 发只会进历史、不出横幅（这台机器上如此）。
- 强杀进程会在通知区域留下幽灵图标（鼠标划过/重启 explorer 才消失）；走菜单「退出」或 `--exit` 正常释放 NotifyIcon 不会留。

## 3. 调试方法

### 3.1 常用命令

```powershell
# 编译
powershell -ExecutionPolicy Bypass -File .\build.ps1
# 立刻巡检一次（打印 found/closed/failed/ms，并把细节写进 NotifyGuard.log）
.\NotifyGuard.exe --sweep
# 看状态（running + 统计），运行中返回 0，未运行返回 1
.\NotifyGuard.exe --status
# 让正在运行的实例优雅退出 / 重新启动
.\NotifyGuard.exe --exit
Start-Process .\NotifyGuard.exe -ArgumentList '--minimized'
# 冒烟测试
powershell -ExecutionPolicy Bypass -File .\tests\smoke.ps1
```

### 3.2 复现一条真实通知来测试

1. 找本机一个已安装的、会发系统通知的应用（浏览器网页通知、邮件客户端、微信/QQ、Electron 应用如 Orca 等），**触发一条新通知**（例如给自己发一封 Gmail、或让某个应用完成任务）。
2. 立即跑 `.\NotifyGuard.exe --sweep` 或等定期巡检，观察 `NotifyGuard.log`：
   ```
   CLOSE [periodic] hwnd=0x10518 rect=2164,1149,2560,1400 kind=toast proc=ShellExperienceHost class=Windows.UI.Core.CoreWindow title=新通知
   SWEEP [periodic] found=1 closed=1 failed=0 ms=60
   ```
3. 验证副作用：点任务栏通知图标，通知应当仍在操作中心里（没被删）。

### 3.3 查某个弹窗的“进程名|类名”以配置 extra_targets

用 `tools/window-probe.ps1`：运行后 5 秒内把鼠标移到目标弹窗上，脚本会打印该点窗口的 进程名 / 窗口类名 / 标题 / 矩形：

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\window-probe.ps1
```

把输出的 `Process|Class` 填进 `NotifyGuard.ini` 的 `extra_targets=`（多项用 `;` 分隔），保存即生效。

### 3.4 看托盘菜单 / 改 UI 后自测

- 托盘图标可能在 ^ 折叠区：Win10 下打开折叠面板再右键图标即可看到菜单。
- 菜单项都走 `TrayApp` 的匿名委托；改完菜单记得测一遍「暂停巡检 → 恢复巡检」和「巡检间隔」子菜单勾选状态。
- `--sweep` 与菜单「立即巡检」走同一个 `Sweeper.Run`（trigger 不同，日志里分别是 `[cli]` 和 `[manual]`）。

### 3.5 配置热重载

运行中修改 `NotifyGuard.ini` 并保存，下一次定时巡检（或打开菜单）时 `TrayApp.ReloadConfigIfChanged()` 检测 mtime 变化并重新载入，日志出现：

```
CONFIG reloaded interval=5min periodic=True realtime=False(2s) extra_targets=0
```

自己的菜单改动（`Save()`）会刷新 `Config.StampUtc`，不会误判为外部修改。

## 4. 坑（都已踩过）

1. **`Timer` 歧义**：`System.Threading.Timer` 与 `System.Windows.Forms.Timer` 同名，必须 `using Timer = System.Windows.Forms.Timer;`。
2. **编码**：`.cs` 必须是 UTF-8 **带 BOM** 且 csc 传 `/codepage:65001`；`.ps1` 里若有中文也必须带 BOM（Windows PowerShell 5.1 会把无 BOM 的 UTF-8 当 GBK 读，直接语法报错）。
3. **`readonly` 字段不能在热重载时重新赋值**：`TrayApp._cfg` 故意不是 readonly。
4. **NotifyIcon.Text 最长 63 个字符**，超了要截断，否则 `NotifyIcon` 会抛异常。
5. **`ShowWindowAsync` 比 `ShowWindow` 稳**：后者跨进程调用可能阻塞等待目标线程；异步版 + 轮询 `IsWindowVisible` 确认（`Dismiss` 里最多等 25×12ms）。
6. **窗口枚举不到时别怀疑人生**：这类 CoreWindow 通知窗口不在 EnumWindows 链里是正常的，用 WindowFromPoint 打点即可。打点要按真实 DPI 换算，否则高 DPI 下会漏。
7. **模拟点击/键鼠注入对通知窗口无效**，别在这上面浪费时间（实测表见 2.3）。
8. **`--sweep` 的 Console 输出**：`/target:winexe` 的程序从 bash/PowerShell 重定向 stdout 时 Console.WriteLine 能被捕获；交互式 CMD 下看不到输出是因为没有 attach 控制台，`Program.InitConsole()` 用 `AttachConsole(-1)` 缓解（不影响重定向场景）。
9. **gh CLI 在本机走 Go 的网络栈访问 github.com 会 EOF**（curl 正常），这是本机 Clash TUN + Go TLS 的坑，与 NotifyGuard 无关；提交代码用普通 git HTTPS 即可。

## 5. 路线图 / 想法

- [ ] Windows 11 通知宿主（类名/进程/标题）实测与适配
- [ ] 多显示器：每块屏的右下角都巡检
- [ ] 按应用白名单/黑名单（比如只关某几个应用的通知）
- [ ] 更细的日志统计（按 trigger 计数）
- [ ] 托盘图标菜单增加「打开配置文件所在目录」

欢迎 PR。
