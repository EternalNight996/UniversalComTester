param(
    [Parameter(Mandatory=$true)][string]$Exe,
    [string]$Args = "",
    [string]$WorkDir = "",
    [int]$Runs = 3,
    [int]$WaitMs = 15000
)

Add-Type @"
using System;
using System.Runtime.InteropServices;
public class SW {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    public static IntPtr FindMainWindow(int targetPid) {
        IntPtr best = IntPtr.Zero; long bestArea = 0;
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid != (uint)targetPid) return true;
            if (!IsWindowVisible(h)) return true;
            RECT r; if (!GetWindowRect(h, out r)) return true;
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

$samples = @()
for ($i = 0; $i -lt $Runs; $i++) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe
    $psi.Arguments = $Args
    if ($WorkDir -ne "") { $psi.WorkingDirectory = $WorkDir }
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $p = [System.Diagnostics.Process]::Start($psi)
    $outTask = $p.StandardOutput.ReadToEndAsync()
    $null = $p.StandardError.ReadToEndAsync()

    $elapsed = -1
    $deadline = (Get-Date).AddMilliseconds($WaitMs)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 25
        $p.Refresh()
        if ($p.HasExited) { break }
        $h = [SW]::FindMainWindow($p.Id)
        if ($h -ne [IntPtr]::Zero) { $elapsed = $sw.ElapsedMilliseconds; break }
    }
    Start-Sleep -Milliseconds 300
    if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit(3000) | Out-Null }
    $samples += $elapsed
}

$sorted = $samples | Sort-Object
$median = $sorted[[int][math]::Floor($sorted.Count / 2)]
[ordered]@{
    exe = (Split-Path -Leaf $Exe)
    samples_ms = $samples
    min_ms = ($sorted | Select-Object -First 1)
    median_ms = $median
    max_ms = ($sorted | Select-Object -Last 1)
} | ConvertTo-Json -Compress
