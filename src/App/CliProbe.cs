using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 真机串口能力探测：判断这块 USB 转串口 / 这台机器的串口，
/// 到底能不能读 DCD/DSR/CTS/RI，以及它们的跟随关系。
/// 只插一个转接头 + 一根回环线就能跑，不需要治具和被测板。
/// 用法：UniversalComTester.exe --probe [COMx]
/// </summary>
internal static class CliProbe
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run(string[] args)
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }

        var sb = new StringBuilder();
        void Say(string s = "") { sb.AppendLine(s); Console.WriteLine(s); }

        var port = args.SkipWhile(a => !a.Equals("--probe", StringComparison.OrdinalIgnoreCase))
                       .Skip(1)
                       .FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));

        if (port is null)
        {
            var free = PlatformPorts.Discover().Where(p => p.Exists && !p.Busy).ToList();
            port = free.FirstOrDefault()?.Name;
            if (port is null)
            {
                Say("=== 串口能力探测 ===");
                Say("结果：本机没有可用串口。");
                Say();
                Say("请插上一个 USB 转串口（CH340 / FT232 / CP210x / PL2303 均可），");
                Say("并在 DB9 上做好回环：2-3 短接、4-6 短接、7-8 短接、4-1 短接（DCD 取 DTR）。");
                Say("然后重新运行：UniversalComTester.exe --probe COMx");
                Save(sb);
                return 2;
            }
        }

        Say("=== 串口能力探测 ===");
        Say($"端口：{port}");
        Say();

        try
        {
            using var dev = new Win32SerialPort(port);
            dev.Open(9600);

            var rows = new List<(string stim, PinState pins)> { ("基线 DTR=0 RTS=0", Sample(dev)) };
            dev.SetDtr(true); Thread.Sleep(30); rows.Add(("DTR=1", Sample(dev)));
            dev.SetDtr(false); Thread.Sleep(30);
            dev.SetRts(true); Thread.Sleep(30); rows.Add(("RTS=1", Sample(dev)));
            dev.SetRts(false); Thread.Sleep(30);
            dev.SetDtr(true); dev.SetRts(true); Thread.Sleep(30); rows.Add(("DTR=1 RTS=1", Sample(dev)));
            dev.SetDtr(false); dev.SetRts(false);

            Say("采样（每项取 3 次多数值）：");
            Say($"  {"激励",-16} DCD DSR CTS RI");
            foreach (var (stim, p) in rows)
                Say($"  {stim,-16}  {B(p.Dcd)}   {B(p.Dsr)}   {B(p.Cts)}   {B(p.Ri)}");
            Say();

            var basePins = rows[0].pins;
            var dtr1 = rows[1].pins;
            var rts1 = rows[2].pins;

            var dsrFollow = !basePins.Dsr && dtr1.Dsr;
            var ctsFollow = !basePins.Cts && rts1.Cts;
            var dcdFollow = !basePins.Dcd && dtr1.Dcd;
            var dcdInvert = basePins.Dcd && !dtr1.Dcd;
            var anyChange = dtr1.Dcd || dtr1.Dsr || rts1.Cts || dtr1.Ri || rts1.Ri || basePins.Dcd || basePins.Dsr;

            Say("判定：");
            Say($"  DSR 跟随 DTR：{(dsrFollow ? "是" : "否")}");
            Say($"  CTS 跟随 RTS：{(ctsFollow ? "是" : "否")}");
            Say($"  DCD 跟随 DTR：{(dcdFollow ? "是（共源接线）" : dcdInvert ? "是（反相接线，推荐）" : "否")}");
            Say($"  RI 有变化：{(rows.Any(r => r.pins.Ri) ? "是" : "否")}");
            Say();

            if (!anyChange)
            {
                Say("结论：四个输入全部无变化。");
                Say("  → 最大可能是【没有接回环线】：DB9 的 2-3 / 4-6 / 7-8 / 4-1 都要短接。");
                Say("  → 若确认已短接，则这块芯片/驱动不上报 MSR 位，不能用于本系统的 Level3。");
                Save(sb);
                return 1;
            }

            var ok = dsrFollow && ctsFollow;
            if (ok && (dcdFollow || dcdInvert))
            {
                Say("结论：✅ 该串口支持完整 Level3（DTR/DSR、RTS/CTS、DCD 三项均可测）。");
            }
            else if (ok)
            {
                Say("结论：⚠ 该串口能测 DTR/DSR 与 RTS/CTS，但 DCD 未接线或不可读。");
                Say("  → 检查 DB9 第 1 脚（DCD）到第 4 脚（DTR）的回环；若是 PL2303，可能驱动不上报 DCD。");
            }
            else
            {
                Say("结论：❌ 该串口无法完成 Level3（DSR 或 CTS 不跟随）。");
                Say("  → 先确认回环线；若是 PL2303 类芯片，请换 CH340/FT232 再试。");
            }

            Save(sb);
            return ok ? 0 : 1;
        }
        catch (PortException ex)
        {
            Say($"结论：❌ 打开失败 [{ex.Code}] {ex.Message}");
            Say("  → 检查端口号是否正确、是否被串口助手占用。");
            Save(sb);
            return 3;
        }
        catch (Exception ex)
        {
            Say($"结论：❌ 探测异常 {ex.GetType().Name}: {ex.Message}");
            Save(sb);
            return 9;
        }
    }

    private static string B(bool v) => v ? " 1 " : " 0 ";

    /// <summary>3 次采样取多数，抵抗 USB 转串口 MSR 刷新延迟。</summary>
    private static PinState Sample(IPortDevice dev)
    {
        var dcd = 0; var dsr = 0; var cts = 0; var ri = 0;
        for (var i = 0; i < 3; i++)
        {
            if (i > 0) Thread.Sleep(5);
            var p = dev.ReadPins();
            if (p.Dcd) dcd++;
            if (p.Dsr) dsr++;
            if (p.Cts) cts++;
            if (p.Ri) ri++;
        }
        return PinState.From(dcd >= 2, dsr >= 2, cts >= 2, ri >= 2);
    }

    private static void Save(StringBuilder sb)
    {
        try
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "probe-report.txt"), sb.ToString(),
                new UTF8Encoding(false));
        }
        catch { /* 无写权限时忽略 */ }
    }
}
