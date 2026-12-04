namespace UniversalComTester.Core;

/// <summary>
/// 模拟串口：按"治具接线 + 故障注入"计算引脚电平，并把写出的数据回环到接收缓冲。
/// 用途：无硬件时跑通全流程、做 CI 回归、演示故障拦截。
/// </summary>
public sealed class SimulatedPort : IPortDevice
{
    private readonly FixtureWiring _wiring;
    private readonly FixtureFaults _faults;
    private readonly Queue<byte> _rx = new();
    private bool _dtr;
    private bool _rts;
    private bool _open;

    /// <summary>模拟 USB 转串口的 MSR 刷新延迟（毫秒），默认 0 表示立即生效。</summary>
    public int PinLatencyMs { get; set; }

    /// <summary>成对测试时的对端：写到本口的数据会出现在对端接收缓冲。</summary>
    public SimulatedPort? Peer { get; set; }

    public string Name { get; }
    public bool IsOpen => _open;
    public PinState LastPins { get; private set; }

    private bool TxBroken =>
        _faults.TxOpen ||
        _faults.TxOpenOn.Any(p => string.Equals(p, Name, StringComparison.OrdinalIgnoreCase));

    public SimulatedPort(string name, FixtureWiring wiring, FixtureFaults faults)
    {
        Name = name;
        _wiring = wiring;
        _faults = faults;
    }

    public void Open(int baud)
    {
        if (_open) return;
        _open = true;
        _dtr = false;
        _rts = false;
        _rx.Clear();
    }

    public void Close()
    {
        _open = false;
        _dtr = false;
        _rts = false;
    }

    public void Dispose() => Close();

    public void SetDtr(bool on)
    {
        EnsureOpen();
        _dtr = on;
    }

    public void SetRts(bool on)
    {
        EnsureOpen();
        _rts = on;
    }

    public PinState ReadPins()
    {
        EnsureOpen();
        LastPins = Compute();
        return LastPins;
    }

    private PinState Compute()
    {
        var dsr = Source(_wiring.DsrSource);
        var cts = Source(_wiring.CtsSource);
        var dcd = Source(_wiring.DcdSource);
        var ri = Source(_wiring.RiSource);

        // 故障注入
        if (_faults.DsrStuckLow) dsr = false;
        if (_faults.CtsStuckLow) cts = false;
        if (_faults.DcdShortToDsr) dcd = dsr;   // 连锡：DCD 跟着 DSR 走
        if (_faults.DcdStuckHigh) dcd = true;
        if (_faults.DcdStuckLow) dcd = false;   // 短地优先，最后覆盖
        if (_faults.DcdStuckLowOn.Any(p => string.Equals(p, Name, StringComparison.OrdinalIgnoreCase)))
            dcd = false;

        return PinState.From(dcd, dsr, cts, ri);
    }

    private bool Source(string src) => src.ToLowerInvariant() switch
    {
        "dtr" => _dtr,
        "inv-dtr" => !_dtr,
        "rts" => _rts,
        "inv-rts" => !_rts,
        "dtr-and-rts" => _dtr && _rts,
        "const1" => true,
        _ => false
    };

    public void Write(byte[] data)
    {
        EnsureOpen();
        if (TxBroken) return; // TXD 断线：对方收不到
        if (Peer is not null)
        {
            foreach (var b in data) Peer._rx.Enqueue(b);
            return;
        }
        foreach (var b in data) _rx.Enqueue(b); // 单口回环
    }

    public int Read(byte[] buffer, int offset, int count, int timeoutMs)
    {
        EnsureOpen();
        var n = Math.Min(count, _rx.Count);
        for (var i = 0; i < n; i++) buffer[offset + i] = _rx.Dequeue();
        return n;
    }

    public void Purge() => _rx.Clear();

    private void EnsureOpen()
    {
        if (!_open) throw new PortException(ErrorCodes.PortOpenFailed, $"[{Name}] 端口未打开");
    }
}
