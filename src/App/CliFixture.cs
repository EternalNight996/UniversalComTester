using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 命令行治具自检：开班脚本可以直接调用，返回码 0=PASS / 1=FAIL。
/// 用法：UniversalComTester.exe --fixture
/// </summary>
internal static class CliFixture
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run(string configDir)
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = Encoding.UTF8; } catch { }

        var sb = new StringBuilder();
        void Say(string s = "") { sb.AppendLine(s); Console.WriteLine(s); }

        var files = Directory.Exists(configDir)
            ? Directory.GetFiles(configDir, "fixture-*.json")
                .Concat(Directory.Exists(Path.Combine(configDir, "selftest"))
                    ? Directory.GetFiles(Path.Combine(configDir, "selftest"), "fixture-*.json")
                    : Array.Empty<string>())
                .OrderBy(f => f).ToArray()
            : Array.Empty<string>();

        if (files.Length == 0)
        {
            Say("未找到治具自检配置（config\\fixture-*.json）");
            Save(sb);
            return 2;
        }

        Say("=== 治具自检（金样回环）===");
        Say($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Say();

        var allPass = true;
        foreach (var file in files)
        {
            TestConfig cfg;
            try { cfg = TestConfig.LoadAny(file); }
            catch (Exception ex)
            {
                Say($"[ERR ] {Path.GetFileName(file)} 载入失败：{ex.Message}");
                allPass = false;
                continue;
            }

            var log = new MemoryLog();   // 治具自检只做内存记录
            BoardRunResult board;
            try
            {
                if (cfg.IsPairMode)
                {
                    var runner = new PairBoardRunner(cfg, log);
                    board = runner.RunAsync("FIXTURE", cfg.Pairs,
                        p => DeviceFactory.CreatePair(p, cfg, cfg.Simulated)).GetAwaiter().GetResult();
                }
                else
                {
                    var runner = new BoardRunner(cfg, log);
                    board = runner.RunAsync("FIXTURE", cfg.Ports,
                        p => DeviceFactory.CreateSingle(p, cfg, cfg.Simulated)).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex)
            {
                Say($"[ERR ] {Path.GetFileName(file)} 运行异常：{ex.Message}");
                allPass = false;
                continue;
            }

            var hours = Math.Max(1, cfg.FixtureValidHours);
            if (board.Pass)
            {
                FixtureGate.MarkPass(cfg.Model, $"全部通过，{board.ElapsedMs:F0} ms", hours);
                Say($"[ OK ] {cfg.Model}");
                Say($"       {board.Ports.Count} 项通过，用时 {board.ElapsedMs:F0} ms，{hours} 小时内有效");
            }
            else
            {
                var f = board.FirstFailure!;
                FixtureGate.MarkFail(cfg.Model, $"{f.Port} {f.ErrorCode}: {f.ErrorDetail}", hours);
                Say($"[FAIL] {cfg.Model}");
                Say($"       {f.Port} {f.ErrorCode}：{f.ErrorDetail}");
                Say("       排查：回环头/治具接线 → 串口占用 → 交叉换口");
                allPass = false;
            }
            Say();
        }

        Say(allPass ? "=== 治具自检通过，可以开始测产品 ===" : "=== 治具自检未通过，请先修治具再测产品 ===");
        Save(sb);
        return allPass ? 0 : 1;
    }

    private sealed class MemoryLog : ILogSink
    {
        public List<string> Lines { get; } = new();
        public void Write(LogLevel level, string port, string message)
        {
            lock (Lines) Lines.Add($"{level,-5} {port,-8} {message}");
        }
    }

    private static void Save(StringBuilder sb)
    {
        try
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "fixture-report.txt"),
                sb.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }
}
