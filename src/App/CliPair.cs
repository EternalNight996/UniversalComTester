using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 端口对（串口对）双向测试：A→B 与 B→A 分开测、分开判。
/// 产线治具常把两个口互连（COM1↔COM2、COM3↔COM4），
/// 单向故障会被"回环能通"掩盖，所以必须按方向分别断言。
/// 用法：UniversalComTester.exe --pair COM3,COM4 [--baud 115200] [--repeat 3]
/// </summary>
internal static class CliPair
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run(string[] args)
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }

        var sb = new StringBuilder();
        void Say(string s = "") { sb.AppendLine(s); Console.WriteLine(s); }

        var pairArg = GetValue(args, "--pair");
        if (pairArg is null)
        {
            Say("用法：UniversalComTester.exe --pair COM3,COM4 [--baud 115200] [--repeat 3]");
            Save(sb);
            return 2;
        }

        var parts = Num.SplitTrim(pairArg, ',', '，');
        if (parts.Length != 2)
        {
            Say("错误：--pair 需要两个端口，例如 COM3,COM4");
            Save(sb);
            return 2;
        }

        var portA = parts[0];
        var portB = parts[1];
        var baud = int.TryParse(GetValue(args, "--baud"), out var b) ? b : 115200;
        var repeat = int.TryParse(GetValue(args, "--repeat"), out var r) ? Num.Clamp(r, 1, 20) : 3;
        var timeoutMs = int.TryParse(GetValue(args, "--timeout"), out var t) ? Num.Clamp(t, 50, 5000) : 300;
        // RS485 半双工方向控制：写前拉 RTS（DE），写完保持 holdMs 再释放。不指定则不动 RTS。
        var rtsDe = args.Any(a => a.Equals("--rts-de", StringComparison.OrdinalIgnoreCase));
        var rtsHold = int.TryParse(GetValue(args, "--rts-de"), out var rh) ? Num.Clamp(rh, 0, 200) : 2;

        Say("=== 串口对双向测试 ===");
        Say($"端口对：{portA} ↔ {portB}    波特率：{baud}    每方向重复：{repeat} 次    接收超时：{timeoutMs} ms");
        if (rtsDe) Say($"RS485 方向控制：写前 RTS=1，写完保持 {rtsHold} ms 再 RTS=0");
        Say();

        IPortDevice? a = null;
        IPortDevice? bdev = null;
        try
        {
            a = new Win32SerialPort(portA);
            bdev = new Win32SerialPort(portB);
            a.Open(baud);
            bdev.Open(baud);
        }
        catch (PortException ex)
        {
            Say($"❌ 打开失败 [{ex.Code}] {ex.Message}");
            Say("  → 检查端口号、是否被串口助手（SSCOM 等）占用。");
            a?.Dispose(); bdev?.Dispose();
            Save(sb);
            return 3;
        }

        try
        {
            var ab = RunDirection(a, bdev, portA, portB, repeat, timeoutMs, rtsDe, rtsHold, Say);
            var ba = RunDirection(bdev, a, portB, portA, repeat, timeoutMs, rtsDe, rtsHold, Say);

            Say();
            Say("=== 结论 ===");
            Say($"  {portA} → {portB} ：{(ab.Ok ? "✅ 通过" : "❌ 失败")}  {ab.Reason}");
            Say($"  {portB} → {portA} ：{(ba.Ok ? "✅ 通过" : "❌ 失败")}  {ba.Reason}");
            Say();

            if (ab.Ok && ba.Ok)
            {
                Say("判读：双向都通，这一对链路正常。");
                Say("     （若旧工具也判过，说明这一对不是问题点；重点查别处。）");
                Save(sb);
                return 0;
            }

            if (ab.Ok != ba.Ok)
            {
                var good = ab.Ok ? portA : portB;
                var badTx = ab.Ok ? portB : portA;
                var badRx = ab.Ok ? portA : portB;
                Say("判读：★ 单向通、反向不通 —— 属于非对称故障，常见四种原因（按概率）：");
                Say($"  1) RS485 方向控制单边失效：查 {badTx} 侧的 DE/RE（是否由 RTS 控制、RTS 是否接通）");
                Say($"  2) A/B 极性接反一处：查 {badTx}～{badRx} 之间 A/B 是否对调");
                Say($"  3) 线缆/端子接触不良：{badTx} 的 TX 差分对 或 {badRx} 的 RX 差分对");
                Say($"  4) 端口收发器单边损坏：换线换口交叉验证，若跟着 {badTx} 走则是该口硬件");
                Say();
                Say("下一步：把结论方向反过再测一次（交换两个适配器位置），能区分是「端口坏」还是「接线坏」。");
            }
            else
            {
                Say("判读：双向都不通 —— 优先查 A/B 极性、线缆、两端是否都在同一总线/同一模式。");
                Say("     若旧工具此时仍判 PASS，那就是它的判定逻辑有盲区（只发不验 / 只验单向）。");
            }

            Save(sb);
            return 1;
        }
        catch (Exception ex)
        {
            Say($"❌ 测试异常 {ex.GetType().Name}: {ex.Message}");
            Save(sb);
            return 9;
        }
        finally
        {
            a?.Dispose();
            bdev?.Dispose();
        }
    }

    private sealed record DirResult(bool Ok, string Reason);

    private static DirResult RunDirection(IPortDevice tx, IPortDevice rx, string txName, string rxName,
        int repeat, int timeoutMs, bool rtsDe, int rtsHold, Action<string> say)
    {
        var okCount = 0;
        var partial = 0;
        var lastHeard = "";
        var sw = System.Diagnostics.Stopwatch.StartNew();

        for (var i = 1; i <= repeat; i++)
        {
            var payload = Encoding.ASCII.GetBytes($"PAIR-{i:00}-0123456789");
            tx.Purge();
            rx.Purge();
            Thread.Sleep(20);
            if (rtsDe) tx.SetRts(true);
            tx.Write(payload);
            if (rtsDe) { Thread.Sleep(rtsHold); tx.SetRts(false); }

            var got = new List<byte>();
            var deadline = Clock.Millis() + timeoutMs;
            var buf = new byte[256];
            while (Clock.Millis() < deadline && got.Count < payload.Length)
            {
                var n = rx.Read(buf, 0, buf.Length, (int)Math.Max(1, deadline - Clock.Millis()));
                if (n > 0) got.AddRange(buf.Take(n));
                else if (got.Count == 0) { Thread.Sleep(5); }
            }

            var match = got.SequenceEqual(payload);
            if (match) okCount++;
            else if (got.Count > 0)
            {
                partial++;
                lastHeard = $"{got.Count}/{payload.Length} 字节  {BitConverter.ToString(got.ToArray())}";
            }
            else lastHeard = "0 字节";

            say($"  [{i}/{repeat}] {txName} → {rxName}  {payload.Length} 字节  收到 {(got.Count == 0 ? "0" : got.Count.ToString())}" +
                $"  {(match ? "OK" : "NG")}" + (match ? "" : $"  ({lastHeard})"));
        }

        sw.Stop();
        say($"  小计：{txName} → {rxName}  成功 {okCount}/{repeat}，部分接收 {partial} 次，用时 {sw.ElapsedMilliseconds:F0} ms");

        if (okCount == repeat) return new DirResult(true, $"全部 {repeat} 次一致");
        if (okCount > 0) return new DirResult(false, $"不稳定：{okCount}/{repeat} 通过（信号裕量/时序问题）");
        if (partial > 0) return new DirResult(false, $"只收到部分字节（{lastHeard}）—— 方向切换时序或线缆质量");
        return new DirResult(false, "完全收不到数据（TX 未发出 / RX 未接到 / 极性反）");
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
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "pair-report.txt"), sb.ToString(),
                new UTF8Encoding(false));
        }
        catch { }
    }
}
