using System.Diagnostics;
using System.Text;

namespace UniversalComTester.Core;

/// <summary>
/// 分层测试引擎：Level1 端口 → Level2 数据链路 → Level3 控制信号。
/// 任一 Level 失败即停，失败可整口重试；重试通过会标记 PassedAfterRetry（首检合格率统计要用）。
/// </summary>
public sealed class TestEngine
{
    /// <summary>压力测试重复跑时置 true：不再重复打印"开始测试"。</summary>
    public bool QuietStart { get; set; }

    /// <summary>环境类错误：重试无意义（端口不在、被别人占着）。</summary>
    private static bool IsFatal(string? code) =>
        code == ErrorCodes.PortNotFound || code == ErrorCodes.PortBusy || code == ErrorCodes.Cancelled;

    /// <summary>演示模式：放慢节奏，让人看得清界面变化。</summary>
    private void DemoPause()
    {
        if (_cfg.Etest.DemoSlowMs > 0) Thread.Sleep(_cfg.Etest.DemoSlowMs);
    }

    private readonly TestConfig _cfg;
    private readonly ILogSink _log;
    private readonly PinTruthTable _table;
    private readonly ITestObserver _obs;

    public TestEngine(TestConfig cfg, ILogSink log, ITestObserver? observer = null)
    {
        _cfg = cfg;
        _log = log;
        _obs = observer ?? NullObserver.Instance;
        _table = cfg.Table ?? throw new InvalidOperationException("配置未加载真值表（TestConfig.Load 会自动加载）");
    }

    public PortRunResult Run(string port, IPortDevice dev, CancellationToken ct = default)
    {
        var res = new PortRunResult { Port = port, Mode = _cfg.Mode };
        var total = Stopwatch.StartNew();
        var attempts = Math.Max(0, _cfg.Retry) + 1;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            res.Attempts = attempt;
            res.Steps.Clear();
            if (attempt > 1)
                _log.Write(LogLevel.Warn, port, $"第 {attempt - 1} 次失败（{res.ErrorCode}），开始第 {attempt} 次重试");

            bool ok;
            try
            {
                ok = RunOnce(port, dev, res, ct);
            }
            catch (OperationCanceledException)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.Cancelled;
                res.ErrorDetail = "操作员中止";
                break;
            }
            catch (PortException ex)
            {
                res.Pass = false;
                res.ErrorCode = ex.Code;
                res.ErrorDetail = ex.Message;
                ok = false;
            }
            catch (Exception ex)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.InternalError;
                res.ErrorDetail = ex.Message;
                ok = false;
            }
            finally
            {
                try { dev.Close(); } catch { /* 关闭异常不影响判定 */ }
            }

            if (ok)
            {
                res.Pass = true;
                res.ErrorCode = null;
                res.ErrorDetail = null;
                break;
            }

            if (!res.Pass)
                _log.Write(LogLevel.Error, port, $"判定失败 {res.ErrorCode}（{ErrorCodes.Describe(res.ErrorCode!)}）：{res.ErrorDetail}");

            // 端口不存在 / 被占用属于环境问题，重试必然同样失败，直接收工省时间
            if (IsFatal(res.ErrorCode))
            {
                _log.Write(LogLevel.Info, port, "环境类错误（端口不存在/被占用），跳过重试");
                break;
            }

            if (attempt == attempts) break;
        }

        total.Stop();
        res.ElapsedMs = total.Elapsed.TotalMilliseconds;
        if (res.Pass)
        {
            var suffix = res.PassedAfterRetry ? $"（重试 {res.Attempts - 1} 次后通过）" : "";
            _log.Write(LogLevel.Ok, port, $"PASS  用时 {res.ElapsedMs:F0} ms{suffix}");
        }
        return res;
    }

    private bool RunOnce(string port, IPortDevice dev, PortRunResult res, CancellationToken ct)
    {
        // ---------------- Level 1：端口通信 ----------------
        var sw = Stopwatch.StartNew();
        DemoPause();
        _obs.OnLevel(port, "L1 端口");
        _log.Write(LogLevel.Info, port, $"Level1 打开端口 @ {_cfg.Baud} 8-N-1");
        try
        {
            dev.Open(_cfg.Baud);
        }
        catch (PortException ex)
        {
            res.Pass = false;
            res.ErrorCode = ex.Code;
            res.ErrorDetail = ex.Message;
            AddStep(res, "L1", "端口通信", false, ex.Code, ex.Message, sw);
            _log.Write(LogLevel.Error, port, $"Level1 失败 [{ex.Code}] {ex.Message}");
            return false;
        }

        sw.Stop();
        AddStep(res, "L1", "端口通信", true, null, $"打开成功 @ {_cfg.Baud}", sw);
        _log.Write(LogLevel.Ok, port, "Level1 端口通信 OK");

        // ---------------- Level 2：数据链路 ----------------
        ct.ThrowIfCancellationRequested();
        sw.Restart();
        var payload = Encoding.ASCII.GetBytes(_cfg.Payload);
        DemoPause();
        _obs.OnLevel(port, "L2 数据");
        _log.Write(LogLevel.Info, port, $"Level2 发送: {_cfg.Payload}  (hex {ToHex(payload)})");
        dev.Purge();
        try
        {
            dev.Write(payload);
            _obs.OnData(port, true, payload.Length);
        }
        catch (PortException ex)
        {
            res.Pass = false;
            res.ErrorCode = ErrorCodes.TxFailed;
            res.ErrorDetail = ex.Message;
            AddStep(res, "L2", "数据链路", false, ErrorCodes.TxFailed, ex.Message, sw);
            _log.Write(LogLevel.Error, port, $"Level2 发送失败：{ex.Message}");
            return false;
        }

        var received = new List<byte>();
        var deadline = Clock.Millis() + _cfg.ReadTimeoutMs;
        var buffer = new byte[256];
        while (Clock.Millis() < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var n = dev.Read(buffer, 0, buffer.Length, (int)Math.Max(1, deadline - Clock.Millis()));
            if (n > 0) received.AddRange(buffer.Take(n));
            if (received.Count >= payload.Length) break;
        }

        sw.Stop();
        if (received.Count > 0) _obs.OnData(port, false, received.Count);
        if (received.Count == 0)
        {
            res.Pass = false;
            res.ErrorCode = ErrorCodes.RxTimeout;
            res.ErrorDetail = $"{_cfg.ReadTimeoutMs} ms 内未收到任何数据（TXD/RXD 断线？治具未短接？）";
            AddStep(res, "L2", "数据链路", false, ErrorCodes.RxTimeout, res.ErrorDetail, sw);
            _log.Write(LogLevel.Error, port, $"Level2 接收超时：{res.ErrorDetail}");
            return false;
        }

        if (!received.SequenceEqual(payload))
        {
            res.Pass = false;
            res.ErrorCode = ErrorCodes.RxDataMismatch;
            res.ErrorDetail = $"预期 {ToHex(payload)}，实际 {ToHex(received.ToArray())}";
            AddStep(res, "L2", "数据链路", false, ErrorCodes.RxDataMismatch, res.ErrorDetail, sw);
            _log.Write(LogLevel.Error, port, $"Level2 数据校验失败：{res.ErrorDetail}");
            return false;
        }

        _log.Write(LogLevel.Info, port, $"Level2 接收: {Encoding.ASCII.GetString(received.ToArray())}");
        AddStep(res, "L2", "数据链路", true, null, $"{received.Count} 字节校验一致", sw);
        _log.Write(LogLevel.Ok, port, "Level2 数据链路 OK");

        // ---------------- Level 3：控制信号 ----------------
        ct.ThrowIfCancellationRequested();
        sw.Restart();
        DemoPause();
        _obs.OnLevel(port, "L3 引脚");
        _log.Write(LogLevel.Info, port, $"Level3 引脚真值表「{_table.Name}」共 {_table.Rows.Count} 组激励");
        var changed = new Dictionary<string, bool> { ["dcd"] = false, ["dsr"] = false, ["cts"] = false, ["ri"] = false };

        foreach (var row in _table.Rows)
        {
            ct.ThrowIfCancellationRequested();
            dev.SetDtr(row.Dtr);
            dev.SetRts(row.Rts);
            _obs.OnOutputs(port, row.Dtr, row.Rts);
            Thread.Sleep(_table.SettleMs);

            var actual = Sample(dev, ct);
            _obs.OnPins(port, actual);
            foreach (var pin in new[] { "dcd", "dsr", "cts", "ri" })
            {
                var e = row.Expected.Get(pin);
                if (e) changed[pin] = true;
            }

            var diff = actual.Diff(row.Expected);
            _log.Write(LogLevel.Info, port, $"  激励 {row.Stimulus} → 读回 {actual}");

            if (diff.Length > 0)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.PinMismatch;
                res.ErrorDetail = $"激励 {row.Stimulus}：{diff}";
                sw.Stop();
                AddStep(res, "L3", "控制信号", false, ErrorCodes.PinMismatch, res.ErrorDetail, sw);
                _log.Write(LogLevel.Error, port, $"Level3 失败：{res.ErrorDetail}");
                _log.Write(LogLevel.Error, port, $"[{port}] 判定失败: {DescribePin(diff)}  — {ErrorCodes.Describe(ErrorCodes.PinMismatch)}");
                return false;
            }
        }

        // 恢复静态
        dev.SetDtr(false);
        dev.SetRts(false);
        Thread.Sleep(_table.SettleMs);
        sw.Stop();

        AddStep(res, "L3", "控制信号", true, null,
            $"{_table.Rows.Count} 组激励全部匹配（DTR→DSR/DCD、RTS→CTS）", sw);
        _log.Write(LogLevel.Ok, port, "Level3 控制信号 OK（真值表全通过）");
        return true;
    }

    /// <summary>多次采样取多数值，抵抗 USB 转串口 MSR 刷新延迟造成的抖动。</summary>
    private PinState Sample(IPortDevice dev, CancellationToken ct)
    {
        var n = Math.Max(1, _table.Samples);
        var dcd = 0; var dsr = 0; var cts = 0; var ri = 0;
        for (var i = 0; i < n; i++)
        {
            if (i > 0) { Thread.Sleep(_table.SampleGapMs); ct.ThrowIfCancellationRequested(); }
            var p = dev.ReadPins();
            if (p.Dcd) dcd++;
            if (p.Dsr) dsr++;
            if (p.Cts) cts++;
            if (p.Ri) ri++;
        }
        return PinState.From(dcd * 2 > n, dsr * 2 > n, cts * 2 > n, ri * 2 > n);
    }

    private static void AddStep(PortRunResult res, string level, string name, bool pass,
        string? code, string detail, Stopwatch sw) =>
        res.Steps.Add(new StepResult(level, name, pass, code, detail, sw.Elapsed.TotalMilliseconds));

    private static string DescribePin(string diff)
    {
        if (diff.Contains("DCD")) return "DCD 引脚短路或未跟随 DTR";
        if (diff.Contains("DSR")) return "DSR 引脚短路或未跟随 DTR";
        if (diff.Contains("CTS")) return "CTS 引脚短路或未跟随 RTS";
        if (diff.Contains("RI")) return "RI 引脚异常";
        return "引脚异常";
    }

    private static string ToHex(byte[] data) =>
        string.Join(" ", data.Select(b => b.ToString("X2")));
}

/// <summary>整板多端口并发执行。</summary>
public sealed class BoardRunner
{
    /// <summary>压力测试重复跑时置 true：不再重复打印"开始测试"。</summary>
    public bool QuietStart { get; set; }

    private readonly TestConfig _cfg;
    private readonly ILogSink _log;
    private readonly ITestObserver _obs;

    public BoardRunner(TestConfig cfg, ILogSink log, ITestObserver? observer = null)
    {
        _cfg = cfg;
        _log = log;
        _obs = observer ?? NullObserver.Instance;
    }

    public async Task<BoardRunResult> RunAsync(
        string serialNumber,
        IReadOnlyList<string> ports,
        Func<string, IPortDevice> deviceFactory,
        IProgress<PortRunResult>? progress = null,
        CancellationToken ct = default)
    {
        var board = new BoardRunResult { SerialNumber = serialNumber, Model = _cfg.Model };
        if (!QuietStart)
            _log.Write(LogLevel.Info, "SYS", $"开始测试 SN={serialNumber}，机型={_cfg.Model}，{ports.Count} 个端口并发，重试={_cfg.Retry}");

        var tasks = ports.Select(port => Task.Run(() =>
        {
            IPortDevice? dev = null;
            try
            {
                dev = deviceFactory(port);
                var engine = new TestEngine(_cfg, _log, _obs) { QuietStart = QuietStart };
                var r = engine.Run(port, dev, ct);
                progress?.Report(r);
                return r;
            }
            catch (OperationCanceledException)
            {
                return new PortRunResult { Port = port, Mode = _cfg.Mode, Pass = false, ErrorCode = ErrorCodes.Cancelled, ErrorDetail = "已中止" };
            }
            catch (Exception ex)
            {
                return new PortRunResult { Port = port, Mode = _cfg.Mode, Pass = false, ErrorCode = ErrorCodes.InternalError, ErrorDetail = ex.Message };
            }
            finally
            {
                dev?.Dispose();
            }
        }, ct)).ToArray();

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        board.Ports.AddRange(results.OrderBy(r => PortIndex(r.Port)));
        board.EndTime = DateTime.Now;

        if (board.Pass)
            _log.Write(LogLevel.Ok, "SYS", $"整板 PASS  用时 {board.ElapsedMs:F0} ms");
        else
        {
            var f = board.FirstFailure!;
            _log.Write(LogLevel.Error, "SYS", $"整板 FAIL  {f.Port} {f.ErrorCode}：{f.ErrorDetail}");
        }
        return board;
    }

    private static int PortIndex(string port) =>
        int.TryParse(new string(port.Where(char.IsDigit).ToArray()), out var n) ? n : int.MaxValue;
}
