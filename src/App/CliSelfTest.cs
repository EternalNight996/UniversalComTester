using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 无界面自检：不需要硬件，用模拟器把"良品/故障板 × 接线方式"全跑一遍。
/// 用途：CI 回归 + 证明"共源接法抓不到桥接"这个架构结论。
/// 用法：UniversalComTester.exe --selftest
/// </summary>
internal static class CliSelfTest
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    private sealed record Scenario(string Name, string ConfigFile, bool ExpectPass, string Why);

    public static int Run(string configDir)
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* 某些宿主不支持 */ }
        var scenarios = new[]
        {
            new Scenario("良品 · 共源接线", "machine-default.json", true, "基线：接线与真值表一致"),
            new Scenario("良品 · DCD 反相接线", "machine-inv-dcd.json", true, "反相接线的良品也应通过"),
            new Scenario("故障 · DCD 短地", "machine-dcd-short.json", false, "DCD 恒低，必须拦"),
            new Scenario("故障 · DCD-DSR 桥接（反相表）", "machine-dcd-bridge.json", false, "反相激励能暴露桥接"),
            new Scenario("故障 · DCD-DSR 桥接（共源表）", "machine-dcd-bridge-cmn.json", true,
                "★ 盲区示范：共源激励下桥接会被判 PASS（这就是 C123 漏测的机理）"),
            new Scenario("串口对 · 良品（COM1↔COM2 / COM3↔COM4）", "machine-pair-rs485.json", true,
                "双向都通，两对都过"),
            new Scenario("串口对 · 单向不通（COM4 发不出）", "machine-pair-oneway.json", false,
                "★ 现场故障复现：正向通、反向不通，必须拦（E2402）")
        };

        var sb = new StringBuilder();
        var ok = 0;
        var bad = 0;

        sb.AppendLine("=== Universal COM AutoTester 引擎自检（无硬件） ===");
        sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine();

        foreach (var sc in scenarios)
        {
            var path = Path.Combine(configDir, sc.ConfigFile);
        if (!File.Exists(path)) path = Path.Combine(configDir, "selftest", sc.ConfigFile);
            if (!File.Exists(path))
            {
                sb.AppendLine($"[SKIP] {sc.Name}（配置缺失 {sc.ConfigFile}）");
                continue;
            }

            TestConfig cfg;
            try { cfg = TestConfig.LoadAny(path); }
            catch (Exception ex)
            {
                sb.AppendLine($"[ERR ] {sc.Name} 配置载入失败：{ex.Message}");
                bad++;
                continue;
            }

            var log = new MemoryLog();
            BoardRunResult board;
            if (cfg.IsPairMode)
            {
                var pairRunner = new PairBoardRunner(cfg, log);
                board = pairRunner.RunAsync("SELFTEST", cfg.Pairs,
                    p => DeviceFactory.CreatePair(p, cfg, true)).GetAwaiter().GetResult();
            }
            else
            {
                var runner = new BoardRunner(cfg, log);
                board = runner.RunAsync(
                    "SELFTEST",
                    cfg.Ports.Take(1).ToList(),
                    p => new SimulatedPort(p, cfg.Wiring, cfg.Faults)).GetAwaiter().GetResult();
            }

            var actualPass = board.Pass;
            var match = actualPass == sc.ExpectPass;
            if (match) ok++; else bad++;

            var first = board.FirstFailure;
            sb.AppendLine($"{(match ? "[ OK ]" : "[FAIL]")} {sc.Name}");
            sb.AppendLine($"        期望 {(sc.ExpectPass ? "PASS" : "FAIL")} / 实际 {(actualPass ? "PASS" : "FAIL")}" +
                          (first is null ? "" : $"  错误码={first.ErrorCode}  说明={first.ErrorDetail}"));
            sb.AppendLine($"        依据：{sc.Why}");
            sb.AppendLine($"        耗时：{board.ElapsedMs:F0} ms");
            sb.AppendLine();
        }

        sb.AppendLine($"=== 汇总：{ok} 项符合预期，{bad} 项不符合 ===");
        var report = sb.ToString();

        try { Console.WriteLine(report); } catch { /* 无控制台时忽略 */ }
        var outFile = Path.Combine(AppContext.BaseDirectory, "selftest-report.txt");
        try { File.WriteAllText(outFile, report, new UTF8Encoding(false)); } catch { /* ignore */ }

        return bad == 0 ? 0 : 1;
    }

    private sealed class MemoryLog : ILogSink
    {
        public List<string> Lines { get; } = new();
        public void Write(LogLevel level, string port, string message)
        {
            lock (Lines) Lines.Add($"{level,-5} {port,-6} {message}");
        }
    }
}
