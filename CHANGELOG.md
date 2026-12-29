# Changelog

## [1.1.0] - 2026-12-29

### Added
- 暂停巡检：右键菜单「暂停巡检」→ 暂停 30 分钟 / 1 小时 / 直到程序退出；到点自动恢复，也可随时「恢复巡检」。暂停期间菜单标题和托盘提示会显示状态/剩余时间。
- 配置热重载：运行中修改 `NotifyGuard.ini` 保存后自动生效（下一次巡检或打开菜单时检查 mtime），无需重启。
- 额外目标 `extra_targets`：`进程名|窗口类名` 规则（`;` 分隔），可把第三方自绘的右下角弹窗一起隐藏；默认留空。
- 命令行：`--status`、`--exit`（通过命名事件让运行中的实例优雅退出）、`--install-autostart`、`--remove-autostart`、`--version`、`--help`；`--sweep` 保留。
- `NotifyGuard.state` 新增 `last_sweep` 字段；`--status` 可读。
- 源码拆分为多文件（Program / TrayApp / Sweeper / Config / StateStore / Autostart / Log / Native / AssemblyInfo）+ `app.manifest`。
- 仓库工程化：`build.ps1`（参数化输出、打印版本/大小/sha256）、`tests/smoke.ps1`、GitHub Actions CI、`tools/window-probe.ps1`、README、docs/DEVELOPMENT.md、LICENSE。

### Changed
- `Sweeper` 改为无状态（每次传入 Config），便于热重载。
- 日志 `CLOSE` 行增加 `kind=`（toast/extra）、`proc=`、`class=` 字段；`SWEEP` 行格式不变。
- `START` 日志增加 `version=` 与 `extra_targets=` 计数。

### Fixed
- 配置值越界（interval_minutes / realtime_seconds）时夹到合法范围，不产生异常定时器间隔。
- 退出时统一走 `ExitApp()`：停定时器、保存状态、隐藏并释放托盘图标，避免残留幽灵图标。

## [1.0.0] - 2026-12-25

- 首个版本：托盘常驻；定期巡检（默认 5 分钟）；可选实时拦截（每 2 秒）；启动巡检；手动巡检（左键/菜单）；开机自启（HKCU Run）；今日/累计计数；日志 1MB 滚动；单实例；`--sweep`。
- 检测：右下角区域 WindowFromPoint 打点（ShellExperienceHost / `Windows.UI.Core.CoreWindow` / 标题「新通知」）；关闭：`ShowWindowAsync(SW_HIDE)`。
