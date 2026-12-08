using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 一键诊断：自动发现本机串口，逐口验证「能否打开 / 能否回环收发」，并给出结论。
/// 用途：现场不知道治具到底怎么接的、配置该写哪些口时，先跑这个。
/// 用法：UniversalComTester.exe --diagnose [--baud 115200] [--ports COM1,COM3]
/// </summary>
internal static class CliDiagnose
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    private sealed record PortDiag(string Name, bool Exists, bool Busy, bool OpenOk,
        int TxBytes, int RxBytes, string Note);

    public static int Run(string[] args)
    {
        if (!Console.IsOutputRedirected) AttachConsole(-1);
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        var baudArg = Get(args, "--baud");
        var baud = int.TryParse(baudArg, out var b) && b > 0 ? b : 115200;
        var portsArg = Get(args, "--ports");

        Console.WriteLine("=== 串口诊断向导 ===");
        Console.WriteLine($"本机时间 {DateTime.Now:yyyy-MM-dd HH:mm:ss}   波特率 {baud}");
        Console.WriteLine();

        // ---------- 1. 枚举 ----------
        var all = PlatformPorts.Discover().Where(p => p.Exists).ToList();
        Console.WriteLine($"[1] 发现 {all.Count} 个串口：{(all.Count == 0 ? "（无）" : string.Join(" ", all.Select(p => p.Name)))}");

        var usb = PortMatcher.Enumerate();
        if (usb.Count > 0)
        {
            Console.WriteLine("    USB 转串口明细：");
            foreach (var u in usb) Console.WriteLine($"      {u.Port,-6} VID:PID={u.VidPid}  SN={u.Serial}  LOC={u.Location}");
        }
        Console.WriteLine();

        // ---------- 2. 选定要测的口 ----------
        List<string> targets;
        if (!string.IsNullOrWhiteSpace(portsArg))
        {
            targets = portsArg!.Split(',', ';')
                .Select(s => s.Trim().ToUpperInvariant())
                .Where(s => s.Length > 0).Distinct().ToList();
            Console.WriteLine($"[2] 按参数指定 {targets.Count} 个口：{string.Join(" ", targets)}");
        }
        else
        {
            targets = all.Select(p => p.Name).ToList();
            Console.WriteLine($"[2] 未指定 --ports，测全部 {targets.Count} 个口");
        }
        if (targets.Count == 0)
        {
            Console.WriteLine();
            Console.WriteLine("没有可测的串口。请插上 USB 转串口后重跑；若端口是主板自带，用 --ports COM1 指定。");
            return 1;
        }
        Console.WriteLine();

        // ---------- 3. 逐口回环自测 ----------
        Console.WriteLine("[3] 逐口回环自测（发一串看能否原样收回）");
        Console.WriteLine("    口      存在  占用  打开  发送  接收  结论");
        Console.WriteLine("    ------  ----  ----  ----  ----  ----  --------------------------------");

        var results = new List<PortDiag>();
        foreach (var name in targets)
        {
            var info = all.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var exists = info is not null || !name.StartsWith("COM") || PlatformPorts.Discover()
                .Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var busy = info?.Busy == true;

            var d = ProbeLoopback(name, baud, exists, busy);
            results.Add(d);

            Console.WriteLine($"    {d.Name,-6}  {(d.Exists ? "是" : "否"),-4}  {(d.Busy ? "是" : "否"),-4}  " +
                              $"{(d.OpenOk ? "OK" : "--"),-4}  {d.TxBytes,4}  {d.RxBytes,4}  {d.Note}");
        }
        Console.WriteLine();

        // ---------- 4. 结论 ----------
        Console.WriteLine("[4] 结论");
        var usable = results.Where(r => r.OpenOk && r.RxBytes > 0).ToList();
        var openOnly = results.Where(r => r.OpenOk && r.RxBytes == 0 && !r.Busy).ToList();
        var missing = results.Where(r => !r.Exists).ToList();
        var busyPorts = results.Where(r => r.Busy).ToList();

        if (missing.Count > 0)
            Console.WriteLine($"    ✗ 不存在：{string.Join(" ", missing.Select(r => r.Name))} —— 检查 USB / 驱动 / 编号");
        if (busyPorts.Count > 0)
            Console.WriteLine($"    ✗ 被占用：{string.Join(" ", busyPorts.Select(r => r.Name))} —— 关掉串口助手等程序");
        if (openOnly.Count > 0)
            Console.WriteLine($"    △ 能打开但收不到：{string.Join(" ", openOnly.Select(r => r.Name))} —— 该口没有回环，治具没短接 TXD-RXD");
        if (usable.Count > 0)
            Console.WriteLine($"    ✓ 回环正常：{string.Join(" ", usable.Select(r => r.Name))} —— 这些口可以直接用来测");

        Console.WriteLine();
        if (usable.Count == 0 && openOnly.Count > 0)
        {
            Console.WriteLine("    提示：所有口都发得出去收不回来，说明治具没做回环。");
            Console.WriteLine("          RS232 单口测试需要把该口的 2-3（TXD-RXD）短接；");
            Console.WriteLine("          RS485 串口对测试需要 A-A / B-B 直连两个口。");
            Console.WriteLine("          先接好线，再跑一次本诊断。");
        }
        else if (usable.Count >= 2)
        {
            Console.WriteLine("    下一步：把上面「回环正常」的口写进配置。");
            Console.WriteLine($"    若两两互连（485），用 --pair {usable[0].Name},{usable[1].Name} 验证双向。");
        }

        var pass = usable.Count > 0;
        Console.WriteLine();
        Console.WriteLine(pass
            ? $"=== 诊断完成：{usable.Count} 个口可用 ==="
            : "=== 诊断完成：没有可用的回环口，请先检查接线 ===");
        return pass ? 0 : 1;
    }

    /// <summary>单口回环探测：打开 → 发一串 → 限时收 → 关闭。</summary>
    private static PortDiag ProbeLoopback(string name, int baud, bool exists, bool busy)
    {
        if (!exists) return new PortDiag(name, false, false, false, 0, 0, "串口不存在");
        if (busy) return new PortDiag(name, true, true, false, 0, 0, "被其他程序占用");

        var payload = Encoding.ASCII.GetBytes("DIAG?");
        IPortDevice? dev = null;
        try
        {
            dev = DeviceFactory.CreateSingle(name, new TestConfig { Baud = baud }, simulated: false);
            dev.Open(baud);
            dev.Write(payload);

            var buf = new byte[64];
            var rx = 0;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 400 && rx == 0)
            {
                rx = dev.Read(buf, 0, buf.Length, 120);
            }
            dev.Close();

            var note = rx == 0 ? "能打开，收不到（无回环）"
                     : rx == payload.Length ? "回环正常"
                     : $"收到 {rx} 字节（内容不符）";
            return new PortDiag(name, true, false, true, payload.Length, rx, note);
        }
        catch (PortException pex)
        {
            try { dev?.Close(); } catch { }
            return new PortDiag(name, true, false, false, 0, 0,
                pex.Code == ErrorCodes.PortBusy ? "被占用" : $"打开失败 {pex.Code}");
        }
        catch (Exception ex)
        {
            try { dev?.Close(); } catch { }
            return new PortDiag(name, true, false, false, 0, 0, $"异常：{ex.GetType().Name}");
        }
    }

    private static string? Get(string[] args, string key)
    {
        var i = Array.FindIndex(args, a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
