# 查一个窗口的 进程名 / 类名 / 标题 / 矩形 —— 用于给 NotifyGuard.ini 的 extra_targets 填规则。
# 用法：运行后 5 秒内把鼠标移到目标弹窗上（不要移动/不要点击，等待倒计时结束）。
param([int]$DelaySeconds = 5)
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public class WindowProbe {
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
}
"@
Write-Host ("请把鼠标移到目标弹窗上，" + $DelaySeconds + " 秒后读取...")
Start-Sleep -Seconds $DelaySeconds

$pt = New-Object WindowProbe+POINT
[void][WindowProbe]::GetCursorPos([ref]$pt)
$h = [WindowProbe]::WindowFromPoint($pt)
$cls = New-Object System.Text.StringBuilder 256
[void][WindowProbe]::GetClassName($h, $cls, 256)
$title = New-Object System.Text.StringBuilder 256
[void][WindowProbe]::GetWindowText($h, $title, 256)
$rect = New-Object WindowProbe+RECT
[void][WindowProbe]::GetWindowRect($h, [ref]$rect)
$procId = 0
[void][WindowProbe]::GetWindowThreadProcessId($h, [ref]$procId)
$proc = '?'
try { $proc = (Get-Process -Id $procId).ProcessName + '.exe' } catch { }

Write-Host ('hwnd    = 0x{0:X}' -f $h.ToInt64())
Write-Host ('process = ' + $proc)
Write-Host ('class   = ' + $cls.ToString())
Write-Host ('title   = ' + $title.ToString())
Write-Host ('rect    = {0},{1},{2},{3}' -f $rect.L, $rect.T, $rect.R, $rect.B)
Write-Host ''
Write-Host ('NotifyGuard.ini 里可写： extra_targets=' + $proc + '|' + $cls.ToString())
