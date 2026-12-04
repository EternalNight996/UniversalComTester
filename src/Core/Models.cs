namespace UniversalComTester.Core;

/// <summary>DB9 四个输入引脚的一次采样结果。</summary>
public readonly record struct PinState(bool Dcd, bool Dsr, bool Cts, bool Ri)
{
    public static PinState From(bool dcd, bool dsr, bool cts, bool ri) => new(dcd, dsr, cts, ri);

    public bool Get(string pin) => pin.ToLowerInvariant() switch
    {
        "dcd" => Dcd,
        "dsr" => Dsr,
        "cts" => Cts,
        "ri" => Ri,
        _ => false
    };

    public override string ToString() =>
        $"DCD={(Dcd ? 1 : 0)} DSR={(Dsr ? 1 : 0)} CTS={(Cts ? 1 : 0)} RI={(Ri ? 1 : 0)}";

    /// <summary>逐位比较，返回不一致的引脚说明（空串表示一致）。</summary>
    public string Diff(PinState expected)
    {
        var parts = new List<string>();
        if (Dcd != expected.Dcd) parts.Add($"DCD 预期{(expected.Dcd ? 1 : 0)} 实际{(Dcd ? 1 : 0)}");
        if (Dsr != expected.Dsr) parts.Add($"DSR 预期{(expected.Dsr ? 1 : 0)} 实际{(Dsr ? 1 : 0)}");
        if (Cts != expected.Cts) parts.Add($"CTS 预期{(expected.Cts ? 1 : 0)} 实际{(Cts ? 1 : 0)}");
        if (Ri != expected.Ri) parts.Add($"RI 预期{(expected.Ri ? 1 : 0)} 实际{(Ri ? 1 : 0)}");
        return string.Join("；", parts);
    }
}

public enum LogLevel
{
    Info,
    Ok,
    Warn,
    Error
}

/// <summary>日志接收端（UI / 文件 / 汇总）。</summary>
public interface ILogSink
{
    void Write(LogLevel level, string port, string message);
}

public sealed class NullLogSink : ILogSink
{
    public static readonly NullLogSink Instance = new();
    public void Write(LogLevel level, string port, string message) { }
}

/// <summary>单个测试步骤的结果。</summary>
public sealed record StepResult(string Level, string Name, bool Pass, string? ErrorCode, string Detail, double ElapsedMs);

/// <summary>单个端口的完整测试结果。</summary>
public sealed class PortRunResult
{
    public required string Port { get; init; }
    public required string Mode { get; init; }
    public bool Pass { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorDetail { get; set; }
    public double ElapsedMs { get; set; }
    public int Attempts { get; set; }
    public bool PassedAfterRetry => Pass && Attempts > 1;
    public List<StepResult> Steps { get; } = new();

    public string StepSummary()
    {
        var l1 = Steps.FirstOrDefault(s => s.Level == "L1");
        var l2 = Steps.FirstOrDefault(s => s.Level == "L2");
        var l3 = Steps.FirstOrDefault(s => s.Level == "L3");
        return $"{(l1 is null ? "-" : l1.Pass ? "OK" : "NG")} / " +
               $"{(l2 is null ? "-" : l2.Pass ? "OK" : "NG")} / " +
               $"{(l3 is null ? "-" : l3.Pass ? "OK" : "NG")}";
    }
}

/// <summary>整板一次运行的结果（多端口聚合）。</summary>
public sealed class BoardRunResult
{
    public required string SerialNumber { get; init; }
    public required string Model { get; init; }
    public DateTime StartTime { get; init; } = DateTime.Now;
    public DateTime EndTime { get; set; }
    public List<PortRunResult> Ports { get; } = new();

    /// <summary>压力测试轮次（0 = 非压力模式）。</summary>
    public int StressRounds { get; set; }

    /// <summary>压力测试失败轮次。</summary>
    public int StressFails { get; set; }
    public bool Pass => Ports.Count > 0 && Ports.All(p => p.Pass);
    public double ElapsedMs => (EndTime - StartTime).TotalMilliseconds;

    public PortRunResult? FirstFailure => Ports.FirstOrDefault(p => !p.Pass);
}
