# NotifyGuard

> Windows 托盘小工具：定期巡检，自动关掉屏幕右下角弹出来的通知弹窗。

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform: Windows 10 / 11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-lightgrey)

一句话：**它只把屏幕上弹出的通知横幅「收起来」，不删通知** —— 通知仍然留在操作中心里（点任务栏通知图标还能看到），不丢消息，也不改任何系统通知设置。

| 关闭前 | 关闭后 |
| --- | --- |
| ![关闭前：右下角 Orca 通知弹窗](docs/images/toast-visible.png) | ![关闭后：弹窗消失](docs/images/toast-closed.png) |

## 功能一览

| 功能 | 说明 | 默认 |
| --- | --- | --- |
| 定期巡检 | 每隔 N 分钟扫一次屏幕右下角，把还挂着的通知弹窗收掉。菜单预设 1 / 3 / 5 / 10 / 15 / 30 / 60 分钟，配置文件可填 1–1440 分钟 | **5 分钟，开启** |
| 实时拦截（可选） | 每隔 N 秒轻量扫一次，新弹窗出现约 2 秒内消失（间隔 1–60 秒） | 关闭 |
| 启动巡检 | 程序启动 1.2 秒后先扫一次 | 开 |
| 手动巡检 | 左键单击托盘图标，或菜单「立即巡检」 | — |
| 暂停巡检 | 菜单「暂停巡检」：暂停 30 分钟 / 1 小时 / 直到程序退出；到点自动恢复，也可随时在菜单里「恢复巡检」 | — |
| 计数统计 | 菜单第一行显示今日已关闭 N 条；悬停托盘图标也会显示。统计存 `NotifyGuard.state`（`closed_today` / `closed_total` / `last_sweep`） | — |
| 配置热重载 | 手工编辑 `NotifyGuard.ini` 保存后**自动生效**（下一次巡检 / 打开菜单时检查），无需重启；菜单里改开关也会写回 ini | 开 |
| 额外目标（高级） | `extra_targets=进程名\|窗口类名`，可把第三方软件自绘的右下角弹窗一起隐藏；默认留空，只处理 Windows 系统通知 | 空 |
| 开机自启 | 写入 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，登录后 `--minimized` 静默启动；菜单里可取消 | 可开 |
| 运行日志 | `NotifyGuard.log`，超过 1MB 自动轮转为 `NotifyGuard.log.old`；菜单「查看日志」 | — |
| 单实例 | 重复启动只会弹提示，不会多开 | — |
| 命令行 | `--sweep` / `--status` / `--exit` / `--install-autostart` / `--remove-autostart` / `--version` / `--help` | — |

## 它做什么、不做什么

**做**：检测出现在右下角的 Windows 通知横幅窗口（所有走系统通知的应用：微信、QQ、邮件、浏览器、Orca……），用 `ShowWindow(SW_HIDE)` 把它从屏幕上收起；以及你在 `extra_targets` 里显式配置的第三方自绘弹窗。

**不做**：

- ❌ 不清空、不删除通知中心里的历史（消息不会丢）
- ❌ 不改注册表的通知设置、不开「专注助手」
- ❌ 不碰普通应用窗口（检测叠加了位置 + 尺寸 + 进程 + 类名 + 标题 多重过滤）

为什么用 `ShowWindow(SW_HIDE)` 而不是模拟点 × 或 `WM_CLOSE`：在这台 Windows 10 22H2 上实测，`WM_CLOSE`、UIA Invoke、模拟点击 × 对「新通知」这个窗口**都无效**，只有 `ShowWindow(SW_HIDE)` 有效；且实测隐藏之后来了新通知，系统会照常重新显示它（不会把通知通道堵死）。详细原理与实测表见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)。

## 安装 / 使用

- 系统要求：Windows 10（实测 22H2 / 19045）或 Windows 11；**无需管理员权限**（.NET Framework 4.8 为系统自带）。
- 从 [Releases](../../releases) 下载 `NotifyGuard.exe`，双击运行即可，托盘出现铃铛图标。
- **Win10 新托盘图标默认藏在 ^ 折叠区**：点开 ^，把铃铛拖到任务栏即可常驻显示。

托盘图标操作：

- **左键单击**：立即巡检一次
- **右键**：右键菜单

![托盘菜单](docs/images/tray-menu.png)

```
右键菜单
├ 通知巡检 · 今日已关闭 N 条        （状态行，灰色）
├ 立即巡检
├ 定期巡检 ✓
├ 巡检间隔（当前 5 分钟） ▸  1 / 3 / 5 / 10 / 15 / 30 / 60 分钟
├ 实时拦截新弹窗（每 2 秒）
├ 暂停巡检 ▸  暂停 30 分钟 / 暂停 1 小时 / 暂停直到程序退出 / 恢复巡检
├ ─────────
├ 开机自启 ✓
├ 查看日志
├ 编辑配置文件
├ ─────────
└ 退出
```

## 配置文件 `NotifyGuard.ini`

与 `NotifyGuard.exe` 放在同一目录，首次运行自动生成，改完保存即可（自动重载）。

| 键 | 取值 | 默认 | 说明 |
| --- | --- | --- | --- |
| `interval_minutes` | 1–1440 | 5 | 定期巡检间隔（分钟），超范围自动夹到边界 |
| `periodic_enabled` | 1 / 0 | 1 | 定期巡检开关 |
| `realtime_enabled` | 1 / 0 | 0 | 实时拦截开关 |
| `realtime_seconds` | 1–60 | 2 | 实时拦截间隔（秒） |
| `extra_targets` | 见下 | 空 | 额外要隐藏的弹窗：`进程名\|窗口类名`，多项用 `;` 分隔 |

`extra_targets` 示例：

```ini
extra_targets=SomeApp.exe|SomePopupClass;Other.exe|OtherPopupWnd
```

只对「右下角区域、可见、尺寸不超过 720×480 dip」的匹配窗口生效。怎么查一个弹窗的进程名 / 窗口类名？见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) 里的调试方法。

## 命令行

| 命令 | 说明 | 退出码 |
| --- | --- | --- |
| `NotifyGuard.exe` | 启动托盘程序（已有实例则提示后退出） | 0 |
| `NotifyGuard.exe --minimized` | 同上（开机自启使用，兼容参数） | 0 |
| `NotifyGuard.exe --sweep` | 立即巡检一次并退出，打印 `found= closed= failed= ms=` | 0 |
| `NotifyGuard.exe --status` | 打印 `running=` 和统计（date / closed_today / closed_total / last_sweep） | 运行中 0 / 未运行 1 |
| `NotifyGuard.exe --exit` | 让正在运行的实例优雅退出 | 成功 0 / 未运行 1 |
| `NotifyGuard.exe --install-autostart` | 写入当前用户开机自启（HKCU Run） | 0 |
| `NotifyGuard.exe --remove-autostart` | 取消开机自启 | 0 |
| `NotifyGuard.exe --version` / `--help` | 版本 / 帮助 | 0 |

```powershell
PS> .\NotifyGuard.exe --status
NotifyGuard 1.1.0
running=true
date=2026-12-29
closed_today=24
closed_total=33
last_sweep=2026-12-29 08:45:10
```

## 从源码构建

只需要 Windows 自带的 .NET Framework 4.x 编译器 `csc.exe`（不用装 Visual Studio / .NET SDK）：

```powershell
git clone https://github.com/AIjackgo/notify-guard.git
cd notify-guard
powershell -ExecutionPolicy Bypass -File .\build.ps1
# built ...\NotifyGuard.exe  version=1.1.0.0  size=53248  sha256=...
```

- 构建脚本：`build.ps1`（可选 `-Output .\dist\NotifyGuard.exe`、`-Clean`）
- 冒烟测试：`powershell -ExecutionPolicy Bypass -File .\tests\smoke.ps1`
- CI：GitHub Actions（`.github/workflows/build.yml`），push / PR 自动编译 + 冒烟测试并上传 exe 产物

## 项目结构

```
notify-guard/
├─ src/NotifyGuard/          C# 源码（C# 5 / .NET Framework 4.8，无第三方依赖）
│  ├─ Program.cs             入口：命令行、单实例、启动托盘
│  ├─ TrayApp.cs             托盘图标、右键菜单、定时器、暂停、统计
│  ├─ Sweeper.cs             巡检（打点检测）与关闭（SW_HIDE）
│  ├─ Config.cs              NotifyGuard.ini 读写 / 校验 / 热重载检测
│  ├─ StateStore.cs          NotifyGuard.state 统计
│  ├─ Autostart.cs           开机自启（HKCU Run）
│  ├─ Native.cs              Win32 P/Invoke
│  ├─ Log.cs                 日志（1MB 滚动）
│  ├─ AssemblyInfo.cs        版本信息
│  └─ app.manifest           清单（asInvoker / DPI aware / Win10+）
├─ assets/NotifyGuard.ico    图标（16–256 多尺寸）
├─ docs/DEVELOPMENT.md       开发文档：原理、实测结论、调试方法、坑
├─ docs/images/              README 截图
├─ tests/smoke.ps1           命令行冒烟测试
├─ .github/workflows/        CI
├─ build.ps1                 构建脚本
├─ CHANGELOG.md / LICENSE
```

运行时在同目录生成（已在 `.gitignore`）：`NotifyGuard.ini`、`NotifyGuard.log`（+ `.old`）、`NotifyGuard.state`，以及编译产物 `NotifyGuard.exe`。

## 常见问题

**Q：托盘里找不到图标？**
A：Win10 默认把新托盘图标放进 ^ 折叠区，点开 ^ 把它拖到任务栏即可。

**Q：折叠区里出现好几个一样的铃铛图标？**
A：强制结束进程（任务管理器 / `Stop-Process`）会留下「幽灵图标」，鼠标划过去或重启资源管理器 / 重启电脑就消失。用菜单「退出」不会留。

**Q：微信/QQ 那种从角落滑出来的广告弹窗能关吗？**
A：那不是系统通知，是应用自己画的窗口，默认不碰。可以用 `extra_targets` 加规则（先按 docs/DEVELOPMENT.md 查出进程名 + 类名）。

**Q：会影响通知本身吗？消息会不会丢？**
A：不会。只是把屏幕上的横幅窗口隐藏，通知照常进通知中心；也没有改任何系统通知设置。

**Q：怎么开机自启？**
A：菜单里勾「开机自启」，或运行 `NotifyGuard.exe --install-autostart`。它写 `HKCU\...\Run` 的值 `"…\NotifyGuard.exe" --minimized`，仅当前用户、无需管理员。

**Q：杀毒软件 / SmartScreen 提示未知程序？**
A：单文件小工具、没有代码签名，可能被 SmartScreen 提示「更多信息 → 仍要运行」；源码全在仓库里，可以用 `build.ps1` 自己编译。

## 已知限制

- 只处理**屏幕右下角正在显示**的弹窗；已经收进通知中心的不处理。
- 巡检区域是**主屏**工作区右下角 620×520 dip；多显示器 / 非主屏的通知没有专门验证。
- 在 Windows 10 22H2（19045）上实测；Windows 11 未实测（不同版本的通知宿主进程 / 窗口类可能不同；失效请提 issue 并附 `--sweep` 日志和窗口信息）。
- 依赖通知窗口标题为 `新通知` / `New notification`（见 `Sweeper.IsToastTitle`）。

## 开发 / 原理

见 [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)：检测算法、为什么是 WindowFromPoint + SW_HIDE、实测对比表、调试脚本、已知坑、路线图。

## 变更记录

见 [CHANGELOG.md](CHANGELOG.md)。

## License

[MIT](LICENSE) © 2026 AIjackgo
