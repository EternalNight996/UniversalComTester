using System.Diagnostics;
using System.Text;

namespace UniversalComTester.Core;

/// <summary>一对互连的串口（治具把 A 与 B 的差分对短接）。</summary>
public sealed class PortPair
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public string Label => $"{A}↔{B}";
    public override string ToString() => Label;
}

/// <summary>
/// 串口对双向测试引擎。
/// 单向故障会被"能收到东西"掩盖，所以 A→B 与 B→A 必须分开断言、分开报错码。
/// 适用于治具把两口互连的场景（RS485 半双工、RS422 四线、或两路 RS232 交叉）。
/// </summary>
public sealed class PairTestEngine
{
    /// <summary>压力测试重复跑时置 true：不再重复打印"开始测试"。</summary>
    public bool QuietStart { get; set; }

    private static bool IsFatal(string? code) =>
        code == ErrorCodes.PortNotFound || code == ErrorCodes.PortBusy || code == ErrorCodes.Cancelled;

    /// <summary>演示模式：放慢节奏，让人看得清界面变化。</summary>
    private void DemoPause()
    {
        if (_cfg.Etest.DemoSlowMs > 0) Thread.Sleep(_cfg.Etest.DemoSlowMs);
    }

    private readonly TestConfig _cfg;
    private readonly ILogSink _log;
    private readonly ITestObserver _obs;

    public PairTestEngine(TestConfig cfg, ILogSink log, ITestObserver? observer = null)
    {
        _cfg = cfg;
        _log = log;
        _obs = observer ?? NullObserver.Instance;
    }

    public PortRunResult Run(PortPair pair, Func<PortPair, (IPortDevice A, IPortDevice B)> factory,
        CancellationToken ct = default)
    {
        var res = new PortRunResult { Port = pair.Label, Mode = _cfg.Mode };
        var total = Stopwatch.StartNew();
        var attempts = Math.Max(0, _cfg.Retry) + 1;

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            res.Attempts = attempt;
            res.Steps.Clear();
            if (attempt > 1)
                _log.Write(LogLevel.Warn, pair.Label, $"第 {attempt - 1} 次失败（{res.ErrorCode}），第 {attempt} 次重试");

            bool ok;
            try
            {
                ok = RunOnce(pair, factory, res, ct);
            }
            catch (OperationCanceledException)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.Cancelled;
                res.ErrorDetail = "操作员中止";
                break;
            }
            catch (Exception ex)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.InternalError;
                res.ErrorDetail = ex.Message;
                ok = false;
            }

            if (ok)
            {
                res.Pass = true;
                res.ErrorCode = null;
                res.ErrorDetail = null;
                break;
            }

            _log.Write(LogLevel.Error, pair.Label,
                $"判定失败 {res.ErrorCode}（{ErrorCodes.Describe(res.ErrorCode!)}）：{res.ErrorDetail}");
            if (attempt == attempts) break;
        }

        total.Stop();
        res.ElapsedMs = total.Elapsed.TotalMilliseconds;
        if (res.Pass)
            _log.Write(LogLevel.Ok, pair.Label,
                $"PASS  用时 {res.ElapsedMs:F0} ms{(res.PassedAfterRetry ? $"（重试 {res.Attempts - 1} 次后通过）" : "")}");
        return res;
    }

    private bool RunOnce(PortPair pair, Func<PortPair, (IPortDevice A, IPortDevice B)> factory,
        PortRunResult res, CancellationToken ct)
    {
        IPortDevice? a = null;
        IPortDevice? b = null;
        try
        {
            // ---------------- L1：两端打开 ----------------
            var sw = Stopwatch.StartNew();
            try
            {
                (a, b) = factory(pair);
                _obs.OnLevel(pair.Label, "L1 打开"); DemoPause();
                a.Open(_cfg.Baud);
                b.Open(_cfg.Baud);
            }
            catch (PortException ex)
            {
                res.Pass = false;
                res.ErrorCode = ex.Code;
                res.ErrorDetail = ex.Message;
                AddStep(res, "L1", "端口打开", false, ex.Code, ex.Message, sw.Elapsed.TotalMilliseconds);
                _log.Write(LogLevel.Error, pair.Label, $"Level1 失败 [{ex.Code}] {ex.Message}");
                return false;
            }

            sw.Stop();
            AddStep(res, "L1", "端口打开", true, null, $"{pair.A} 与 {pair.B} 均已打开 @ {_cfg.Baud}", sw.Elapsed.TotalMilliseconds);
            _log.Write(LogLevel.Ok, pair.Label, $"Level1 两端打开 OK（{pair.A} / {pair.B}）");

            // ---------------- L2：A → B ----------------
            ct.ThrowIfCancellationRequested();
            _obs.OnLevel(pair.Label, "L2 正向"); DemoPause();
            var forward = OneDirection(a, b, pair.Label, pair.A, pair.B, ct);
            AddStep(res, "L2", "正向 A→B", forward.Ok, forward.Ok ? null : ErrorCodes.DirForwardFail,
                forward.Detail, forward.ElapsedMs);
            if (!forward.Ok)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.DirForwardFail;
                res.ErrorDetail = forward.Detail;
                _log.Write(LogLevel.Error, pair.Label, $"L2 正向 {pair.A}→{pair.B} 失败：{forward.Detail}");
                return false;
            }
            _log.Write(LogLevel.Ok, pair.Label, $"Level2 正向 {pair.A}→{pair.B} OK");

            // ---------------- L3：B → A ----------------
            ct.ThrowIfCancellationRequested();
            _obs.OnLevel(pair.Label, "L3 反向"); DemoPause();
            var backward = OneDirection(b, a, pair.Label, pair.B, pair.A, ct);
            AddStep(res, "L3", "反向 B→A", backward.Ok, backward.Ok ? null : ErrorCodes.DirBackwardFail,
                backward.Detail, backward.ElapsedMs);
            if (!backward.Ok)
            {
                res.Pass = false;
                res.ErrorCode = ErrorCodes.DirBackwardFail;
                res.ErrorDetail = backward.Detail;
                _log.Write(LogLevel.Error, pair.Label, $"L3 反向 {pair.B}→{pair.A} 失败：{backward.Detail}");
                _log.Write(LogLevel.Warn, pair.Label,
                    "单向不通：治具为无源直连时，物理上只能是端口侧收发器/方向控制问题");
                return false;
            }
            _log.Write(LogLevel.Ok, pair.Label, $"Level3 反向 {pair.B}→{pair.A} OK");

            // ---------------- L4：RS485 深检（极性 / 浮空 / 轮转 / 长帧） ----------------
            if (_cfg.Mode.Equals("RS485", StringComparison.OrdinalIgnoreCase) && _cfg.Rs485DeepCheck)
            {
                if (!RunRs485DeepChecks(a, b, pair, res, ct)) return false;
            }
            return true;
        }
        finally
        {
            try { a?.Close(); } catch { }
            try { b?.Close(); } catch { }
            a?.Dispose();
            b?.Dispose();
        }
    }

    private sealed record DirResult(bool Ok, string Detail, double ElapsedMs);

    /// <summary>
    /// RS485 专属深检。四项依次跑，任一项失败即止。
    /// 1) 极性：发 0x55 收 0xAA 说明 A/B 对调
    /// 2) 浮空：静默期收到数据说明总线无偏置/有噪声
    /// 3) 轮转：交替收发，失败率高说明 DE 释放慢或常使能
    /// 4) 长帧：256 字节逐字节比对，检验终端电阻与线缆质量
    /// </summary>
    private bool RunRs485DeepChecks(IPortDevice a, IPortDevice b, PortPair pair, PortRunResult res, CancellationToken ct)
    {
        _obs.OnLevel(pair.Label, "L4 深检"); DemoPause();
        var sw = Stopwatch.StartNew();
        var notes = new List<string>();

        // ---- 1) 极性 ----
        var pattern = new byte[] { 0x55, 0xAA, 0x0F, 0xF0 };
        a.Purge();
        b.Purge();
        Thread.Sleep(10);
        try { a.Write(pattern); }
        catch (PortException ex)
        {
            return DeepFail(res, ErrorCodes.Rs485FrameError, $"极性检测发送失败：{ex.Message}", sw);
        }

        var got = ReadExact(b, pattern.Length, _cfg.ReadTimeoutMs, ct);
        if (got.Count == 0)
            return DeepFail(res, ErrorCodes.Rs485FrameError, "极性检测收不到数据（链路不通）", sw);

        var head = got.Take(Math.Min(got.Count, pattern.Length)).ToArray();
        var inverted = pattern.Select(x => (byte)~x).ToArray();
        if (head.SequenceEqual(inverted))
        {
            return DeepFail(res, ErrorCodes.Rs485PolarityReversed,
                $"A/B 对调：发送 {ToHex(pattern)}，收到反码 {ToHex(head)}", sw);
        }
        if (!head.SequenceEqual(pattern))
        {
            return DeepFail(res, ErrorCodes.Rs485FrameError,
                $"极性图样不一致：预期 {ToHex(pattern)}，实际 {ToHex(head)}", sw);
        }
        notes.Add("极性OK");

        // ---- 2) 总线浮空 / 噪声 ----
        a.Purge();
        b.Purge();
        Thread.Sleep(_cfg.Rs485IdleMs);
        var noise = ReadExact(b, 8, 30, ct);
        if (noise.Count > 0)
        {
            return DeepFail(res, ErrorCodes.Rs485BusFloating,
                $"静默 {_cfg.Rs485IdleMs} ms 内仍收到 {noise.Count} 字节噪声（{ToHex(noise.ToArray())}）——检查 A/B 偏置电阻与屏蔽", sw);
        }
        notes.Add("静默OK");

        // ---- 3) 乒乓轮转（方向切换时序） ----
        var rounds = Math.Max(1, _cfg.Rs485PingPongRounds);
        var forwardFail = 0;
        var backwardFail = 0;
        for (var i = 0; i < rounds; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (!PingPongOnce(a, b, ct)) forwardFail++;
            if (!PingPongOnce(b, a, ct)) backwardFail++;
        }
        var worst = Math.Max(forwardFail, backwardFail);
        var rate = worst / (double)rounds;
        if (rate > _cfg.Rs485PingPongMaxFailRate)
        {
            var side = forwardFail >= backwardFail ? $"{pair.A}→{pair.B}" : $"{pair.B}→{pair.A}";
            return DeepFail(res, ErrorCodes.Rs485DirectionTiming,
                $"轮转 {rounds} 轮，{side} 失败 {worst} 次（{rate:P0}）——该侧 DE 释放慢或一直被使能，总线被占用", sw);
        }
        notes.Add($"轮转OK({rounds}轮)");

        // ---- 4) 长帧误码 ----
        var len = Num.Clamp(_cfg.Rs485FrameBytes, 16, 2048);
        var frame = new byte[len];
        var seed = 0x1234u;
        for (var i = 0; i < len; i++)
        {
            seed = seed * 1664525u + 1013904223u;
            frame[i] = (byte)(seed >> 24);
        }

        a.Purge();
        b.Purge();
        Thread.Sleep(10);
        try { a.Write(frame); }
        catch (PortException ex)
        {
            return DeepFail(res, ErrorCodes.Rs485FrameError, $"长帧发送失败：{ex.Message}", sw);
        }

        var longGot = ReadExact(b, len, _cfg.ReadTimeoutMs, ct);
        if (longGot.Count != len)
        {
            return DeepFail(res, ErrorCodes.Rs485FrameError,
                $"长帧只收到 {longGot.Count}/{len} 字节——终端电阻缺失/线缆过长/干扰", sw);
        }
        for (var i = 0; i < len; i++)
        {
            if (longGot[i] == frame[i]) continue;
            return DeepFail(res, ErrorCodes.Rs485FrameError,
                $"长帧第 {i + 1} 字节不一致：预期 {frame[i]:X2}，实际 {longGot[i]:X2}——信号完整性问题", sw);
        }
        notes.Add($"长帧{len}B OK");

        sw.Stop();
        AddStep(res, "L4", "RS485 深检", true, null, string.Join(" / ", notes), sw.Elapsed.TotalMilliseconds);
        _log.Write(LogLevel.Ok, pair.Label, $"Level4 RS485 深检 OK（{string.Join(" / ", notes)}）");
        return true;
    }

    private bool DeepFail(PortRunResult res, string code, string detail, Stopwatch sw)
    {
        sw.Stop();
        res.Pass = false;
        res.ErrorCode = code;
        res.ErrorDetail = detail;
        AddStep(res, "L4", "RS485 深检", false, code, detail, sw.Elapsed.TotalMilliseconds);
        _log.Write(LogLevel.Error, res.Port, $"Level4 深检失败：{detail}");
        return false;
    }

    private bool PingPongOnce(IPortDevice tx, IPortDevice rx, CancellationToken ct)
    {
        var payload = new byte[] { 0x5A, 0xA5, 0x01, 0xFE };
        tx.Purge();
        rx.Purge();
        try { tx.Write(payload); }
        catch (PortException) { return false; }

        var got = ReadExact(rx, payload.Length, Math.Min(_cfg.ReadTimeoutMs, 120), ct);
        return got.SequenceEqual(payload);
    }

    private static List<byte> ReadExact(IPortDevice dev, int count, int timeoutMs, CancellationToken ct)
    {
        var got = new List<byte>(count);
        var buf = new byte[512];
        var deadline = Clock.Millis() + timeoutMs;
        while (got.Count < count && Clock.Millis() < deadline)
        {
            ct.ThrowIfCancellationRequested();
            var remain = (int)Math.Max(1, deadline - Clock.Millis());
            var n = dev.Read(buf, 0, Math.Min(buf.Length, count - got.Count), remain);
            if (n > 0) got.AddRange(buf.Take(n));
        }
        return got;
    }

    private DirResult OneDirection(IPortDevice tx, IPortDevice rx, string key, string from, string to,
        CancellationToken ct)
    {
        _obs.OnDirection(key, from, to, null);
        var r = OneDirectionCore(tx, rx, $"{from}→{to}", ct);
        _obs.OnDirection(key, from, to, r.Ok);
        return r;
    }

    private DirResult OneDirectionCore(IPortDevice tx, IPortDevice rx, string label, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var payload = Encoding.ASCII.GetBytes($"{_cfg.Payload}-{label}");

        tx.Purge();
        rx.Purge();
        Thread.Sleep(20);

        try
        {
            if (_cfg.RtsDirectionControl)
            {
                tx.SetRts(true);
                Thread.Sleep(1);
            }
            tx.Write(payload);
            _obs.OnData(key: rx.Name, tx: true, bytes: payload.Length);
            if (_cfg.RtsDirectionControl)
            {
                Thread.Sleep(_cfg.RtsHoldMs);
                tx.SetRts(false);
            }
        }
        catch (PortException ex)
        {
            return new DirResult(false, $"发送异常：{ex.Message}", sw.Elapsed.TotalMilliseconds);
        }

        _log.Write(LogLevel.Info, label, $"发送 {payload.Length} 字节 ({ToHex(payload)})");

        var got = new List<byte>();
        var buf = new byte[256];
        var deadline = Clock.Millis() + _cfg.ReadTimeoutMs;
        while (Clock.Millis() < deadline && got.Count < payload.Length)
        {
            ct.ThrowIfCancellationRequested();
            var remain = (int)Math.Max(1, deadline - Clock.Millis());
            var n = rx.Read(buf, 0, buf.Length, remain);
            if (n > 0) got.AddRange(buf.Take(n));
        }

        sw.Stop();
        if (got.Count > 0) _obs.OnData(key: tx.Name, tx: false, bytes: got.Count);
        if (got.Count == 0)
            return new DirResult(false, $"{_cfg.ReadTimeoutMs} ms 内未收到任何数据（发送端未驱动 / 接收端未接通 / 极性反）", sw.Elapsed.TotalMilliseconds);

        if (!got.SequenceEqual(payload))
            return new DirResult(false, $"数据不一致：预期 {ToHex(payload)}，实际 {ToHex(got.ToArray())}（{got.Count}/{payload.Length} 字节）", sw.Elapsed.TotalMilliseconds);

        _log.Write(LogLevel.Info, label, $"接收 {got.Count} 字节一致");
        return new DirResult(true, $"{got.Count} 字节一致", sw.Elapsed.TotalMilliseconds);
    }

    private static void AddStep(PortRunResult res, string level, string name, bool pass,
        string? code, string detail, double elapsedMs) =>
        res.Steps.Add(new StepResult(level, name, pass, code, detail, elapsedMs));

    private static string ToHex(byte[] data) => string.Join(" ", data.Select(b => b.ToString("X2")));
}

/// <summary>整板按"串口对"并发执行。</summary>
public sealed class PairBoardRunner
{
    /// <summary>压力测试重复跑时置 true：不再重复打印"开始测试"。</summary>
    public bool QuietStart { get; set; }

    private readonly TestConfig _cfg;
    private readonly ILogSink _log;

    private readonly ITestObserver _obs;

    public PairBoardRunner(TestConfig cfg, ILogSink log, ITestObserver? observer = null)
    {
        _cfg = cfg;
        _log = log;
        _obs = observer ?? NullObserver.Instance;
    }

    public async Task<BoardRunResult> RunAsync(
        string serialNumber,
        IReadOnlyList<PortPair> pairs,
        Func<PortPair, (IPortDevice A, IPortDevice B)> factory,
        IProgress<PortRunResult>? progress = null,
        CancellationToken ct = default)
    {
        var board = new BoardRunResult { SerialNumber = serialNumber, Model = _cfg.Model };
        if (!QuietStart)
            _log.Write(LogLevel.Info, "SYS",
                $"开始测试 SN={serialNumber}，机型={_cfg.Model}，{pairs.Count} 对串口并发，重试={_cfg.Retry}");

        var tasks = pairs.Select(pair => Task.Run(() =>
        {
            try
            {
                var engine = new PairTestEngine(_cfg, _log, _obs) { QuietStart = QuietStart };
                var r = engine.Run(pair, factory, ct);
                progress?.Report(r);
                return r;
            }
            catch (OperationCanceledException)
            {
                return new PortRunResult { Port = pair.Label, Mode = _cfg.Mode, Pass = false, ErrorCode = ErrorCodes.Cancelled, ErrorDetail = "已中止" };
            }
            catch (Exception ex)
            {
                return new PortRunResult { Port = pair.Label, Mode = _cfg.Mode, Pass = false, ErrorCode = ErrorCodes.InternalError, ErrorDetail = ex.Message };
            }
        }, ct)).ToArray();

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        board.Ports.AddRange(results);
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
}
