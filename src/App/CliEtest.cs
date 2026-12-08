using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// etest 平台接入 CLI（对齐 docs/02 的 R&lt;json&gt;R 协议与退出码铁律）：
///   1. 读预配置 → 按 PortRules 自动匹配物理串口（COM 号漂移也不怕）
///   2. 跑测试 → 关闭端口
///   3. 日志末尾输出一行 R&lt;json&gt;R
///   4. 倒计时 N 秒（默认 3）后退出；退出码 0=status true，非 0=FAIL
///
/// 用法：UniversalComTester.exe --etest --sn &lt;SN&gt; --station &lt;工站&gt; --mode &lt;RS232|RS422|RS485&gt;
///        [--config machine-pair-rs485.json] [--sim] [--close 3]
/// </summary>
internal static class CliEtest
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run(string[] args, string configDir)
    {
        // 平台用管道读 stdout 时不能 attach 控制台，否则输出会进控制台而不是管道
        if (!Console.IsOutputRedirected) AttachConsole(-1);
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        // SN 由 etest 平台提供（扫码/系统SN校验），本程序只做追溯标识，不校验、不上报
        var sn = Get(args, "--sn") ?? "";
        if (string.IsNullOrWhiteSpace(sn)) sn = "PLATFORM";
        var station = Get(args, "--station") ?? "";   // 传了优先，没传用配置里的
        var modeArg = Get(args, "--mode");
        var cfgName = Get(args, "--config") ?? "machine-pair-rs485.json";
        var simulate = Has(args, "--sim") || Has(args, "--simulate");
        var closeArg = Get(args, "--close");

        Console.WriteLine($"=== Universal COM AutoTester {AppVersion.Full} · etest 接入模式 ===");
        Console.WriteLine($"SN={sn}  工站={station}  时间={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine("说明：SN 与 MES 由 etest 平台负责，本程序只回传测试结果（PASS/FAIL + 错误码）");

        var cfgPath = Path.IsPathRooted(cfgName) ? cfgName : Path.Combine(configDir, cfgName);
        TestConfig cfg;
        try
        {
            cfg = TestConfig.LoadAny(cfgPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[致命] 配置载入失败：{ex.Message}");
            EmitResult(false, $"配置载入失败：{ex.Message}", true);
            Countdown(3);
            return 1;
        }

        if (!string.IsNullOrWhiteSpace(modeArg)) cfg.Mode = modeArg!.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(station)) station = cfg.Station;
        Console.WriteLine($"[配置] 工站={station}  波特率={cfg.Baud}  机型={cfg.Model}");
        var closeSeconds = int.TryParse(closeArg, out var cs) && cs >= 0 ? cs : Math.Max(0, cfg.Etest.CloseCountdownSeconds);

        Console.WriteLine($"机型={cfg.Model}  模式={cfg.Mode}  仿真={(simulate ? "是" : "否")}  超时={cfg.Etest.TimeoutSeconds}s");

        // ---------- 1. 端口自动匹配 ----------
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (cfg.Etest.MatchPorts && cfg.PortRules.Count > 0)
        {
            var detected = PortMatcher.Enumerate();
            Console.WriteLine($"[匹配] 枚举到 {detected.Count} 个 USB 串口");
            foreach (var d in detected) Console.WriteLine($"        {d}");
            map = PortMatcher.Resolve(cfg.PortRules, detected, out var notes);
            foreach (var n in notes) Console.WriteLine($"[匹配] {n}");
        }
        else
        {
            Console.WriteLine("[匹配] 未启用自动匹配，直接使用配置里的端口名");
        }

        string Resolve(string role) => map.TryGetValue(role, out var p) ? p : role;

        // ---------- 2. 跑测试 ----------
        var logDir = Path.GetDirectoryName(Path.Combine(AppContext.BaseDirectory, cfg.Etest.LogFile ?? "logs/etest-run.log"))!;
        using var fileSink = new FileLogSink(logDir, string.IsNullOrWhiteSpace(sn) ? "ETEST" : sn);
        var sink = new MultiSink(fileSink, new ConsoleSink());

        Console.WriteLine($"[日志] 文件：{fileSink.FilePath}");

        BoardRunResult board;
        var sw = Stopwatch.StartNew();
        try
        {
            BoardRunResult RunOnce(bool quiet = false)
            {
                var work = Task.Run(() =>
                {
                    if (cfg.IsPairMode)
                    {
                        var pairs = cfg.Pairs
                            .Select(p => new PortPair { A = Resolve(p.A), B = Resolve(p.B) })
                            .ToList();
                        var runner = new PairBoardRunner(cfg, sink) { QuietStart = quiet };
                        return runner.RunAsync(string.IsNullOrWhiteSpace(sn) ? "ETEST" : sn, pairs,
                            p => DeviceFactory.CreatePair(p, cfg, simulate)).GetAwaiter().GetResult();
                    }

                    var ports = cfg.Ports.Select(Resolve).ToList();
                    var br = new BoardRunner(cfg, sink) { QuietStart = quiet };
                    return br.RunAsync(string.IsNullOrWhiteSpace(sn) ? "ETEST" : sn, ports,
                        p => DeviceFactory.CreateSingle(p, cfg, simulate)).GetAwaiter().GetResult();
                });

                var timeoutMs = Math.Max(5, cfg.Etest.TimeoutSeconds) * 1000;
                if (!work.Wait(timeoutMs))
                    throw new TimeoutException($"整轮超时（>{cfg.Etest.TimeoutSeconds}s）");
                return work.Result;
            }

            // 压力测试：反复跑直到时间到
            var stressMs = cfg.StressMs;
            if (stressMs > 0)
            {
                Console.WriteLine($"[压力] 目标 {stressMs / 1000.0:F1} 秒，测完前反复跑");
                var deadline = DateTime.Now.AddMilliseconds(stressMs);
                var rounds = 0;
                var fails = 0;
                var consecutiveFail = 0;
                BoardRunResult last;
                do
                {
                    last = RunOnce(quiet: rounds > 0);   // 第二轮起不再重复打印"开始测试"
                    rounds++;
                    if (!last.Pass) fails++;
                    Console.WriteLine($"[压力] 第 {rounds} 轮：{(last.Pass ? "全部通过" : "有失败")}");

                    // 连续 3 轮全失败：硬件根本不通，再空跑没意义
                    if (last.Pass) consecutiveFail = 0; else consecutiveFail++;
                    if (consecutiveFail >= 3)
                    {
                        Console.WriteLine($"[压力] 连续 {consecutiveFail} 轮全部失败，提前结束（先排查接线/治具）");
                        break;
                    }
                } while (DateTime.Now < deadline);

                last.StressRounds = rounds;
                last.StressFails = fails;
                board = last;
                Console.WriteLine($"[压力] 结束：{rounds} 轮，失败 {fails} 轮，用时 {sw.ElapsedMilliseconds} ms");
            }
            else
            {
                board = RunOnce();
            }
            sw.Stop();
        }
        catch (Exception ex)
        {
            sw.Stop();
            Console.WriteLine($"[异常] {ex.Message}");
            EmitResult(false, $"运行异常：{ex.Message}", cfg.Etest.EmitResultToStdout);
            WriteResultFile(cfg, sn, station, false, ex.Message);
            Countdown(closeSeconds);
            return 1;
        }

        // ---------- 3. 判定与结果 ----------
        var ok = board.Pass;
        string content;
        if (board.StressRounds > 0)
        {
            content = ok ? $"PASS: 压力 {board.StressRounds} 轮"
                         : $"FAIL: 压力 {board.StressRounds} 轮 失败 {board.StressFails} 轮";
            Console.WriteLine($"[结果] {(ok ? "PASS" : "FAIL")}  {content}");
        }
        else if (ok)
        {
            content = "PASS";
            Console.WriteLine($"[结果] PASS  共 {board.Ports.Count} 项  用时 {sw.ElapsedMilliseconds} ms");
        }
        else
        {
            var f = board.FirstFailure!;
            content = $"FAIL: {f.Port} {f.ErrorCode} {Trim(f.ErrorDetail, 60)}";
            Console.WriteLine($"[结果] FAIL  {content}");
            if (!string.IsNullOrEmpty(f.ErrorCode))
                Console.WriteLine($"[排查] {ErrorCodes.Hint(f.ErrorCode!)}");
        }

        WriteResultFile(cfg, sn, station, ok, content);

        // 协议：末行一行 R<json>R，随后才倒计时（平台取最后一个匹配）
        EmitResult(ok, content, cfg.Etest.EmitResultToStdout);

        // ---------- 4. 倒计时关闭 ----------
        Countdown(closeSeconds);
        return ok ? 0 : 1;
    }

    /// <summary>打印本机 USB 串口清单，用于编写 portRules。</summary>
    public static int ListPorts()
    {
        AttachConsole(-1);
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        var list = PortMatcher.Enumerate();
        Console.WriteLine($"=== 本机 USB 转串口（{list.Count} 个）===");
        if (list.Count == 0)
        {
            Console.WriteLine("未枚举到 USB 串口。若是主板自带 COM 口，不受 portRules 管理，直接用配置里的端口名即可。");
            return 0;
        }
        foreach (var d in list) Console.WriteLine(d);
        Console.WriteLine();
        Console.WriteLine("编写 portRules 示例：");
        foreach (var d in list.Take(4))
        {
            var sn = string.IsNullOrEmpty(d.Serial) ? "\"serial\": \"<该驱动无序列号，改用 location>\"" : $"\"serial\": \"{d.Serial}\"";
            Console.WriteLine($"  {{ \"role\": \"{d.Port}\", \"vidPid\": \"{d.VidPid}\", {sn}, \"location\": \"{d.Location}\" }}");
        }
        return 0;
    }

    // ------------------------------------------------------------------ 工具

    private sealed class ConsoleSink : ILogSink
    {
        private readonly object _gate = new();
        public void Write(LogLevel level, string port, string message)
        {
            lock (_gate)
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} {port,-8} {message}");
        }
    }

    private static void EmitResult(bool ok, string content, bool toStdout)
    {
        if (!toStdout) return;
        var json = $"{{\"content\":\"{Esc(content)}\",\"status\":{(ok ? "true" : "false")}," +
                   "\"opts\":{\"api\":\"None\",\"task\":\"\",\"init\":false,\"full\":false," +
                   "\"filter\":[],\"args\":[],\"command\":[]}}";
        Console.WriteLine($"R<{json}>R");
        Console.Out.Flush();
    }

    private static void WriteResultFile(TestConfig cfg, string sn, string station, bool ok, string content)
    {
        if (string.IsNullOrWhiteSpace(cfg.Etest.ResultFile)) return;
        try
        {
            var path = Path.IsPathRooted(cfg.Etest.ResultFile)
                ? cfg.Etest.ResultFile
                : Path.Combine(AppContext.BaseDirectory, cfg.Etest.ResultFile);
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var text = new StringBuilder();
            text.AppendLine($"SN={sn}");
            text.AppendLine($"Station={station}");
            text.AppendLine($"Model={cfg.Model}");
            text.AppendLine($"Mode={cfg.Mode}");
            text.AppendLine($"Time={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            text.AppendLine($"Result={(ok ? "PASS" : "FAIL")}");
            text.AppendLine($"Content={content}");
            text.AppendLine("Note=MES/SN 由 etest 平台负责，本程序不参与上报与校验");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"[结果] 已写 {path}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[警告] 结果文件写入失败：{ex.Message}");
        }
    }

    private static void Countdown(int seconds)
    {
        if (seconds <= 0) return;
        for (var i = seconds; i > 0; i--)
        {
            Console.WriteLine($"[关闭] {i} 秒后退出…");
            Console.Out.Flush();
            Thread.Sleep(1000);
        }
    }

    private static string Esc(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");

    private static string Trim(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s!.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= max ? s : s.Substring(0, max) + "…";
    }

    private static string? Get(string[] args, string key)
    {
        var i = Array.FindIndex(args, a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static bool Has(string[] args, string key) =>
        args.Any(a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
}
