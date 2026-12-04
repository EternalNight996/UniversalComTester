using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 归属判定：是"设备端口"还是"测试治具"的问题。
///
/// 原理：软件只能观察"对端收到没有"，一个方程两个未知量，单靠一次测试无法唯一分辨。
/// 但在"治具是无源对称直连"这个前提下，可以做一次关键推理：
///   无源直连（只有线、没有有源器件）不可能造成单向失效 —— 一根线断了两向都死。
///   所以"单向通、反向不通"在物理上只能来自有源端（端口的收发器 / 方向控制）。
/// 这就是本命令能给出的硬结论；其余情况它会明确说"软件判不了，需要哪一步人工动作"。
///
/// 用法：UniversalComTester.exe --judge COM3,COM4 [--passive] [--repeat 3] [--baud 115200]
///       加 --passive 声明治具是无源直连（没有中继/隔离/方向控制电路）
/// </summary>
internal static class CliJudge
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run(string[] args)
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }

        var sb = new StringBuilder();
        void Say(string s = "") { sb.AppendLine(s); Console.WriteLine(s); }

        var pairArg = GetValue(args, "--pair") ?? GetValue(args, "--judge");
        if (pairArg is null)
        {
            Say("用法：UniversalComTester.exe --judge COM3,COM4 [--passive] [--repeat 3]");
            Save(sb);
            return 2;
        }

        var parts = Num.SplitTrim(pairArg, ',', '，');
        if (parts.Length != 2)
        {
            Say("错误：需要两个端口，例如 COM3,COM4");
            Save(sb);
            return 2;
        }

        var pa = parts[0];
        var pb = parts[1];
        var passive = args.Any(a => a.Equals("--passive", StringComparison.OrdinalIgnoreCase));
        var repeat = int.TryParse(GetValue(args, "--repeat"), out var r) ? Num.Clamp(r, 1, 20) : 3;
        var baud = int.TryParse(GetValue(args, "--baud"), out var bd) ? bd : 115200;
        var rtsDe = args.Any(a => a.Equals("--rts-de", StringComparison.OrdinalIgnoreCase));

        Say("=== 端口 / 治具 归属判定 ===");
        Say($"端口对：{pa} ↔ {pb}    治具声明：{(passive ? "无源直连（无中继/隔离/方向控制）" : "未声明（结果只能给到'无法区分'）")}");
        Say();

        // ---- 观测 1：端口自身的 modem 线通路（独立于数据通路） ----
        Say("[观测 1] 端口 modem 线通路（不经过数据链路，仅供参考）");
        var (okA, detA) = ModemProbe(pa);
        var (okB, detB) = ModemProbe(pb);
        Say($"  {pa}：{detA}");
        Say($"  {pb}：{detB}");
        Say("  说明：RS485 模式下 DSR/CTS 可能未引出，此项无变化不等于端口坏。");
        Say();

        // ---- 观测 2：数据通路，双向分离 ----
        Say("[观测 2] 数据通路（双向分开测）");
        DirOutcome ab, ba;
        try
        {
            ab = Direction(pa, pb, repeat, baud, rtsDe);
            ba = Direction(pb, pa, repeat, baud, rtsDe);
        }
        catch (PortException ex)
        {
            Say($"  ❌ 打开失败 [{ex.Code}] {ex.Message}");
            Save(sb);
            return 3;
        }

        Say($"  {pa} → {pb}：{(ab.Ok ? "通过" : "失败")}  {ab.OkCount}/{repeat}  {ab.Reason}");
        Say($"  {pb} → {pa}：{(ba.Ok ? "通过" : "失败")}  {ba.OkCount}/{repeat}  {ba.Reason}");
        Say();

        // ---- 判定 ----
        Say("[判定]");
        var bothOk = ab.Ok && ba.Ok;
        var oneWay = (ab.Ok && !ba.Ok) || (!ab.Ok && ba.Ok);
        var bothBad = !ab.Ok && !ba.Ok;

        if (bothOk)
        {
            Say("  结论：双向都通，这一对链路正常，无需归属判定。");
            Save(sb);
            return 0;
        }

        if (oneWay)
        {
            var failTx = ab.Ok ? pb : pa;   // 发不出去的那一端
            var failRx = ab.Ok ? pa : pb;   // 收不到的那一端
            Say($"  现象：单向失效（{failTx} → {failRx} 不通）。");
            Say();
            if (passive)
            {
                Say("  ★ 可判定：治具为无源对称直连，物理上不可能产生单向失效（线断/接触不良都是双向对称的）。");
                Say($"  ★ 因此故障必在有源端：要么 {failTx} 的发送通路（DE/驱动器）没工作，");
                Say($"     要么 {failRx} 的接收通路坏了。二者都在**设备端口侧**，不是治具。");
                Say();
                Say("  下一步（区分是'发不出'还是'收不到'）：");
                Say("    a) 万用表量发送端 A-B：发送时无翻转 → 是发送侧；有翻转 → 是接收侧");
                Say("    b) 或把第三个已知好的端口接到发送端做裁判（治具支持才可做）");
            }
            else
            {
                Say("  ⚠ 无法判定：治具未声明为无源直连。");
                Say("     若治具里串了 RS485 中继器/隔离器/方向控制电路，治具本身也能造成单向失效。");
                Say("     请确认治具拓扑后加 --passive 重跑，或按下面的交叉换位流程走。");
                Say();
                Say("  交叉换位（唯一能脱离前提的办法）：");
                Say($"    把 {pa} 与 {pb} 在治具上的接头对调，重跑本命令：");
                Say("      · 故障仍固定在同一个端口 → 设备端口问题");
                Say("      · 故障跟着接头位置走 → 治具/线缆问题");
                Say("      · 故障消失 → 原接头接触不良");
            }
            Save(sb);
            return 1;
        }

        if (bothBad)
        {
            Say("  现象：双向都不通。");
            Say("  ⚠ 无法判定：治具断线、A/B 极性、端口模式不一致、两端都坏，软件从这一侧都看不出来。");
            Say();
            Say("  快速分流：");
            Say("    1) 把这一对换成已知良好的端口对（如 COM1↔COM2）再测：");
            Say("       · 换了就好 → 问题在原端口或原接头");
            Say("       · 换了还坏 → 问题在治具线缆/极性/两端配置");
            Say("    2) 检查两端是否都在同一模式（RS232/RS485）、同一波特率");
            Say("    3) 万用表量 A-B 空闲差分电压（应 > +200mV）与发送时是否翻转");
            Save(sb);
            return 1;
        }

        Save(sb);
        return 1;
    }

    private sealed record DirOutcome(bool Ok, int OkCount, string Reason);

    private static (bool ok, string detail) ModemProbe(string port)
    {
        try
        {
            using var dev = new Win32SerialPort(port);
            dev.Open(9600);
            var basePins = Sample3(dev);
            dev.SetDtr(true); Thread.Sleep(25);
            var dtrPins = Sample3(dev);
            dev.SetDtr(false); Thread.Sleep(25);
            dev.SetRts(true); Thread.Sleep(25);
            var rtsPins = Sample3(dev);
            dev.SetRts(false);

            var dsr = !basePins.Dsr && dtrPins.Dsr;
            var cts = !basePins.Cts && rtsPins.Cts;
            var ok = dsr || cts;
            return (ok, $"DSR跟随DTR={(dsr ? "是" : "否")}  CTS跟随RTS={(cts ? "是" : "否")}  " +
                        $"基线[{basePins}]");
        }
        catch (Exception ex)
        {
            return (false, $"探测失败 {ex.Message}");
        }
    }

    private static PinState Sample3(IPortDevice dev)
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

    private static DirOutcome Direction(string txName, string rxName, int repeat, int baud, bool rtsDe)
    {
        using var tx = new Win32SerialPort(txName);
        using var rx = new Win32SerialPort(rxName);
        tx.Open(baud);
        rx.Open(baud);

        var ok = 0;
        var any = false;
        for (var i = 1; i <= repeat; i++)
        {
            var payload = Encoding.ASCII.GetBytes($"JUDGE-{i:00}-0123456789");
            tx.Purge(); rx.Purge();
            Thread.Sleep(20);
            if (rtsDe) tx.SetRts(true);
            tx.Write(payload);
            if (rtsDe) { Thread.Sleep(2); tx.SetRts(false); }

            var got = new List<byte>();
            var deadline = Clock.Millis() + 300;
            var buf = new byte[256];
            while (Clock.Millis() < deadline && got.Count < payload.Length)
            {
                var n = rx.Read(buf, 0, buf.Length, (int)Math.Max(1, deadline - Clock.Millis()));
                if (n > 0) { got.AddRange(buf.Take(n)); any = true; }
            }
            if (got.SequenceEqual(payload)) ok++;
        }

        if (ok == repeat) return new DirOutcome(true, ok, "全部一致");
        if (ok > 0) return new DirOutcome(false, ok, "不稳定");
        return new DirOutcome(false, 0, any ? "收到数据但不一致" : "完全收不到");
    }

    private static string? GetValue(string[] args, string key)
    {
        var i = Array.FindIndex(args, a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void Save(StringBuilder sb)
    {
        try
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "judge-report.txt"), sb.ToString(),
                new UTF8Encoding(false));
        }
        catch { }
    }
}
