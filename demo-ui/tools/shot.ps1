param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Args = "",
    [Parameter(Mandatory=$true)][string]$Out,
    [int]$WaitMs = 12000,
    [string]$WorkDir = "",
    [int]$Width = 0,
    [int]$Height = 0
)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class W {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    delegate bool EnumProc(IntPtr h, IntPtr l);

    // pick the largest visible top-level window of the process
    // (winit/egui creates hidden helper windows first, so MainWindowHandle is unreliable)
    public static IntPtr FindMainWindow(int targetPid) {
        IntPtr best = IntPtr.Zero;
        long bestArea = 0;
        EnumWindows((h, l) => {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid != (uint)targetPid) return true;
            if (!IsWindowVisible(h)) return true;
            RECT r;
            if (!GetWindowRect(h, out r)) return true;
            long w = r.Right - r.Left, hh = r.Bottom - r.Top;
            if (w < 200 || hh < 150) return true;
            long area = w * hh;
            if (area > bestArea) { bestArea = area; best = h; }
            return true;
        }, IntPtr.Zero);
        return best;
    }
}
"@
[W]::SetProcessDPIAware() | Out-Null

$argList = @()
if ($Args -ne "") { $argList = $Args.Split(' ') }

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $Exe
$psi.Arguments = $Args
if ($WorkDir -ne "") { $psi.WorkingDirectory = $WorkDir }
$psi.UseShellExecute = $false
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.CreateNoWindow = $false

$sw = [System.Diagnostics.Stopwatch]::StartNew()
$p = [System.Diagnostics.Process]::Start($psi)
$outTask = $p.StandardOutput.ReadToEndAsync()
$errTask = $p.StandardError.ReadToEndAsync()

# 等待窗口出现
$hwnd = [IntPtr]::Zero
$deadline = (Get-Date).AddMilliseconds($WaitMs)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 100
    $p.Refresh()
    if ($p.HasExited) { break }
    $h = [W]::FindMainWindow($p.Id)
    if ($h -ne [IntPtr]::Zero) { $hwnd = $h; break }
}

$windowMs = $sw.ElapsedMilliseconds
$result = [ordered]@{
    pid = $p.Id
    window_ms = $windowMs
    hwnd = $hwnd.ToInt64()
    captured = $false
}

if ($hwnd -ne [IntPtr]::Zero) {
    # 等待渲染稳定（首帧 + 模拟序列跑一跑）
    Start-Sleep -Milliseconds 1800
    [W]::ShowWindow($hwnd, 9) | Out-Null
    # 可选：强制窗口尺寸（README 配图需要完整布局，不被裁切）
    if ($Width -gt 0 -and $Height -gt 0) {
        [W]::SetWindowPos($hwnd, [IntPtr]::Zero, 0, 0, $Width, $Height, 0x0004 -bor 0x0010) | Out-Null
        Start-Sleep -Milliseconds 900
    }
    # 置顶，保证不被浏览器等窗口遮挡（CopyFromScreen 需要真实可见）
    [W]::SetWindowPos($hwnd, [IntPtr](-1), 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040) | Out-Null
    [W]::SetForegroundWindow($hwnd) | Out-Null
    Start-Sleep -Milliseconds 600

    $r = New-Object W+RECT
    [W]::GetWindowRect($hwnd, [ref]$r) | Out-Null
    $w = $r.Right - $r.Left
    $h = $r.Bottom - $r.Top
    if ($w -gt 0 -and $h -gt 0) {
        $bmp = New-Object System.Drawing.Bitmap($w, $h)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try {
            $g.CopyFromScreen($r.Left, $r.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
            $used = "screen"
        } catch {
            $hdc = $g.GetHdc()
            [W]::PrintWindow($hwnd, $hdc, 2) | Out-Null
            $g.ReleaseHdc($hdc)
            $used = "printwindow"
        }
        $g.Dispose()
        $dir = Split-Path -Parent $Out
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        # 取消置顶
        [W]::SetWindowPos($hwnd, [IntPtr](-2), 0, 0, 0, 0, 0x0001 -bor 0x0002 -bor 0x0040) | Out-Null
        $result.captured = $true
        $result.method = $used
        $result.width = $w
        $result.height = $h
    }
}

Start-Sleep -Milliseconds 200
if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit(3000) | Out-Null }
$result.exited = $p.HasExited
$result.stdout = $outTask.Result
$result.stderr = $errTask.Result
$result | ConvertTo-Json -Compress
