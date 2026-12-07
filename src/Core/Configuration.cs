#if NETFRAMEWORK
using System.Web.Script.Serialization;
#endif

namespace UniversalComTester.Core;

/// <summary>
/// 治具/被测板的实际接线（"现实"侧）。只用于模拟器，
/// 让"良品"和"故障板"都能在没有硬件时被造出来。
/// </summary>
public sealed class FixtureWiring
{
    /// <summary>dtr | inv-dtr | rts | inv-rts | dtr-and-rts | const0 | const1</summary>
    public string DcdSource { get; set; } = "dtr";
    public string DsrSource { get; set; } = "dtr";
    public string CtsSource { get; set; } = "rts";
    public string RiSource { get; set; } = "const0";
}

/// <summary>故障注入：对应 C123 连锡这类真实不良的模型。</summary>
public sealed class FixtureFaults
{
    public bool DcdStuckLow { get; set; }
    public bool DcdStuckHigh { get; set; }
    public bool DcdShortToDsr { get; set; }
    public bool DsrStuckLow { get; set; }
    public bool CtsStuckLow { get; set; }
    /// <summary>所有端口 TX 都不通（简单场景）。</summary>
    public bool TxOpen { get; set; }
    /// <summary>只让指定端口 TX 不通，用于复现"单向不通"（例如只有 COM4 发不出去）。</summary>
    public List<string> TxOpenOn { get; set; } = new();

    /// <summary>只让指定端口 DCD 短地（8 口混故障演示用）。</summary>
    public List<string> DcdStuckLowOn { get; set; } = new();
}

/// <summary>
/// 引脚真值表（"期望"侧，来自 ICD，独立于模拟器）。
/// 每一行 = 一次激励（DTR/RTS 组合）+ 期望读回的四个输入。
/// </summary>
public sealed class PinTruthTable
{
    public string Name { get; set; } = "";
    public int SettleMs { get; set; } = 12;
    public int Samples { get; set; } = 3;
    public int SampleGapMs { get; set; } = 4;
    public List<PinRow> Rows { get; set; } = new();

    public sealed class PinRow
    {
        public bool Dtr { get; set; }
        public bool Rts { get; set; }
        public bool Dcd { get; set; }
        public bool Dsr { get; set; }
        public bool Cts { get; set; }
        public bool Ri { get; set; }

        public PinState Expected => PinState.From(Dcd, Dsr, Cts, Ri);
        public string Stimulus => $"DTR={(Dtr ? 1 : 0)} RTS={(Rts ? 1 : 0)}";
    }

    public static PinTruthTable Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"真值表文件不存在：{path}");

        var text = File.ReadAllText(path);
        PinTruthTable? t;
#if NETFRAMEWORK
        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        t = ser.Deserialize<PinTruthTable>(Num.StripLineComments(text));
#else
        t = System.Text.Json.JsonSerializer.Deserialize<PinTruthTable>(text, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
#endif
        if (t is null)
            throw new InvalidDataException($"真值表解析失败：{path}");
        if (t.Rows.Count == 0)
            throw new InvalidDataException($"真值表没有任何行：{path}");
        return t;
    }
}

/// <summary>端口匹配规则：把逻辑端口名（配置里的 COM3）绑定到枚举到的物理串口。</summary>
public sealed class PortRule
{
    /// <summary>逻辑名（配置里用的名字，也是日志里显示的名字）。</summary>
    public string Role { get; set; } = "";
    /// <summary>VID:PID，如 "1A86:7523"（CH340）、"0403:6001"（FT232）。</summary>
    public string? VidPid { get; set; }
    /// <summary>USB 序列号包含的片段。</summary>
    public string? Serial { get; set; }
    /// <summary>物理位置包含的片段（如 "1-3"），用于按插口固定。</summary>
    public string? Location { get; set; }
}

/// <summary>etest 测试平台接入选项（对齐 docs/02 的 R&lt;json&gt;R 协议）。</summary>
public sealed class EtestOptions
{
    /// <summary>测试完成后倒计时秒数再关闭程序（平台一般传 --close 3）。</summary>
    public int CloseCountdownSeconds { get; set; } = 3;
    /// <summary>是否把结果行打到 stdout（平台靠这个判定）。</summary>
    public bool EmitResultToStdout { get; set; } = true;
    /// <summary>结果文件（对应平台 res_url，可为空）。</summary>
    public string? ResultFile { get; set; } = "result.txt";
    /// <summary>本轮日志文件（对应平台 extend_log，可为空）。</summary>
    public string? LogFile { get; set; } = "logs/etest-run.log";
    /// <summary>是否按 PortRules 自动匹配端口。</summary>
    public bool MatchPorts { get; set; } = true;
    /// <summary>演示模式：每层之间停顿的毫秒数（0=不启用）。</summary>
    public int DemoSlowMs { get; set; }

    /// <summary>整轮超时（秒），超时按 FAIL 处理。</summary>
    public int TimeoutSeconds { get; set; } = 120;
}

/// <summary>精简配置：一个 comtest.json 说清"测哪些口、怎么连"。</summary>
public sealed class SimpleConfig
{
    public string? Model { get; set; }
    public string Mode { get; set; } = "RS232";
    public int Baud { get; set; } = 115200;
    public int Retry { get; set; } = 1;

    /// <summary>工站/站位标识（写进日志与结果文件）。</summary>
    public string? Station { get; set; }

    /// <summary>管理员密码（改配置要输，默认 admin）。</summary>

    /// <summary>管理员密码（改配置要输，默认 admin）。</summary>
    public string AdminPassword { get; set; } = "admin";

    /// <summary>压力测试时长（毫秒）；>0 时反复跑直到时间到。</summary>
    public int StressMs { get; set; }
    public int ReadTimeoutMs { get; set; } = 500;

    /// <summary>测试数据（不填按模式给默认值）。</summary>
    public string? Payload { get; set; }

    /// <summary>是否用仿真端口（治具自检演示可开）。</summary>
    public bool? Simulated { get; set; }

    /// <summary>单口回环：直接列端口。</summary>
    public List<string> Ports { get; set; } = new();

    /// <summary>串口对/串联：每项是一组互连的两个端口。</summary>
    public List<PortPairCfg> Groups { get; set; } = new();

    // 采样
    public int SettleMs { get; set; } = 12;
    public int Samples { get; set; } = 3;
    public int SampleGapMs { get; set; } = 4;

    // 接线激励源
    public string? DcdSource { get; set; }
    public string? DsrSource { get; set; }
    public string? CtsSource { get; set; }
    public string? RiSource { get; set; }

    // 方向控制 / RS485 深检
    public bool RtsDirectionControl { get; set; }
    public bool Rs485DeepCheck { get; set; } = true;
    public int Rs485PingPongRounds { get; set; } = 20;
    public int Rs485IdleMs { get; set; } = 120;
    public int Rs485FrameBytes { get; set; } = 256;
    public double Rs485MaxFailRate { get; set; }

    // 治具门禁
    public bool RequireFixtureCheck { get; set; }
    public int FixtureValidHours { get; set; } = 8;

    /// <summary>平台接入选项。</summary>
    public EtestOptions? Etest { get; set; }

    /// <summary>可选：自定义引脚真值表（不填用内置默认）。</summary>
    public PinTruthTable? Pins { get; set; }

    public sealed class PortPairCfg
    {
        /// <summary>该端口/该组的接口类型：RS232 / RS422 / RS485。</summary>
        public string? Type { get; set; }
        public string A { get; set; } = "";
        /// <summary>成对时填对端；单口回环留空。</summary>
        public string? B { get; set; }
    }
}

/// <summary>机型配置。</summary>
public sealed class TestConfig
{
    public string Model { get; set; } = "默认机型";
    public string Mode { get; set; } = "RS232";
    public int Baud { get; set; } = 115200;
    /// <summary>失败后重试次数（0 = 不重试）。</summary>
    public int Retry { get; set; } = 2;
    public int ReadTimeoutMs { get; set; } = 500;
    public string Payload { get; set; } = "COMTEST!";
    public string TruthTableFile { get; set; } = "pins-rs232-full.json";
    public List<string> Ports { get; set; } = new() { "COM3", "COM6", "COM14", "COM18" };
    public bool Simulated { get; set; } = true;
    /// <summary>端口自动匹配规则（etest 接入时按设备实例绑定，避免 COM 号漂移）。</summary>
    public List<PortRule> PortRules { get; set; } = new();

    /// <summary>etest 平台接入选项。</summary>
    /// <summary>工站/站位标识。</summary>
    public string Station { get; set; } = "";

    /// <summary>管理员密码（改配置要输，默认 admin）。</summary>

    /// <summary>管理员密码（改配置要输，默认 admin）。</summary>
    public string AdminPassword { get; set; } = "admin";

    /// <summary>压力测试时长（毫秒）；>0 时反复跑直到时间到。</summary>
    public int StressMs { get; set; }

    public EtestOptions Etest { get; set; } = new();

    public FixtureWiring Wiring { get; set; } = new();
    public FixtureFaults Faults { get; set; } = new();

    /// <summary>product = 测产品；fixture = 治具自检（金样回环）</summary>
    public string Role { get; set; } = "product";

    /// <summary>产品测试前是否必须做治具自检。</summary>
    public bool RequireFixtureCheck { get; set; }

    /// <summary>治具自检有效期（小时）。</summary>
    public int FixtureValidHours { get; set; } = 8;

    /// <summary>loopback = 单口回环（TXD↔RXD 短接）；pair = 成对互连（COM1↔COM2）</summary>
    public string Topology { get; set; } = "loopback";

    /// <summary>成对互连时的端口对清单（topology=pair 时使用）。</summary>
    public List<PortPair> Pairs { get; set; } = new();

    /// <summary>RS485 半双工：写前拉 RTS(DE)，写完保持 RtsHoldMs 再释放。</summary>
    public bool RtsDirectionControl { get; set; }
    public int RtsHoldMs { get; set; } = 2;

    // ---- RS485 深检（仅 mode=RS485 且 topology=pair 时生效） ----
    /// <summary>是否跑极性/浮空/轮转/长帧四项深检。</summary>
    public bool Rs485DeepCheck { get; set; } = true;
    /// <summary>乒乓轮转轮数：交替 A→B、B→A，检测 DE 释放时序。</summary>
    public int Rs485PingPongRounds { get; set; } = 20;
    /// <summary>静默观察时长（ms）：判断总线是否浮空/有噪声。</summary>
    public int Rs485IdleMs { get; set; } = 120;
    /// <summary>长帧字节数：检验终端电阻与线缆质量。</summary>
    public int Rs485FrameBytes { get; set; } = 256;
    /// <summary>轮转允许的失败率上限（0~1）。</summary>
    public double Rs485PingPongMaxFailRate { get; set; } = 0.1;

    public bool IsPairMode => Topology.Equals("pair", StringComparison.OrdinalIgnoreCase);

    /// <summary>真值表（载入后填充；作为字段而非属性，两个序列化器都不会碰它）。</summary>
    public PinTruthTable? Table;

    /// <summary>内置 RS232 默认真值表（不依赖外部文件，精简配置用）。</summary>
    public static PinTruthTable DefaultPins() => new()
    {
        Name = "RS232 默认（DTR 驱动 DSR/DCD，RTS 驱动 CTS）",
        Rows = new List<PinTruthTable.PinRow>
        {
            new PinTruthTable.PinRow { Dtr = true,  Rts = false, Dcd = true,  Dsr = true,  Cts = false, Ri = false },
            new PinTruthTable.PinRow { Dtr = false, Rts = true,  Dcd = false, Dsr = false, Cts = true,  Ri = false },
            new PinTruthTable.PinRow { Dtr = true,  Rts = true,  Dcd = true,  Dsr = true,  Cts = true,  Ri = false },
            new PinTruthTable.PinRow { Dtr = false, Rts = false, Dcd = false, Dsr = false, Cts = false, Ri = false }
        }
    };

    /// <summary>
    /// 精简配置加载：comtest.json 只有 mode/baud/groups/ports，别的都用默认值。
    /// 这样客户改配置只需要改几行。
    /// </summary>
    public static TestConfig LoadSimple(string path)
    {
        var simple = JsonIo.Deserialize<SimpleConfig>(File.ReadAllText(path))
                     ?? throw new InvalidOperationException("配置为空");

        var cfg = new TestConfig
        {
            Model = simple.Model ?? $"串口测试 · {simple.Mode}",
            Mode = simple.Mode.ToUpperInvariant(),
            Baud = simple.Baud,
            Retry = simple.Retry,
            Station = simple.Station ?? "",
            StressMs = simple.StressMs,
            AdminPassword = string.IsNullOrWhiteSpace(simple.AdminPassword) ? "admin" : simple.AdminPassword!,
            RtsDirectionControl = simple.RtsDirectionControl,
            Rs485DeepCheck = simple.Rs485DeepCheck,
            Rs485PingPongRounds = simple.Rs485PingPongRounds,
            Rs485IdleMs = simple.Rs485IdleMs,
            Rs485FrameBytes = simple.Rs485FrameBytes,
            Rs485PingPongMaxFailRate = simple.Rs485MaxFailRate,
            RequireFixtureCheck = simple.RequireFixtureCheck,
            FixtureValidHours = simple.FixtureValidHours,
            Etest = simple.Etest ?? new EtestOptions(),
            ReadTimeoutMs = simple.ReadTimeoutMs,
            Payload = simple.Payload ??
                      (simple.Mode.Equals("RS232", StringComparison.OrdinalIgnoreCase) ? "COMTEST!" : "PAIRTEST"),
            Simulated = simple.Simulated ?? false,
            Table = simple.Pins ?? DefaultPins()
        };

        // 关键：a 与 b 相同 → 按单口回环处理。
        // 作业员理解"回环=自己接自己"，很容易两个格都填同一个口；
        // 若当成串口对会把同一口打开两次，报出误导性的 E1101「串口被占用」。
        var pairGroups = simple.Groups
            .Where(g => !string.IsNullOrWhiteSpace(g.B) &&
                        !string.Equals(g.A, g.B, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var singleGroups = simple.Groups
            .Where(g => string.IsNullOrWhiteSpace(g.B) ||
                        string.Equals(g.A, g.B, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // 同组可混 232 单口与 485 成对：pairs 走串口对引擎，ports 走单口回环引擎
        cfg.Pairs = pairGroups.Select(g => new PortPair { A = g.A, B = g.B! }).ToList();
        cfg.Ports = singleGroups.Select(g => g.A).Concat(pairGroups.SelectMany(g => new[] { g.A, g.B! }))
            .Distinct().ToList();

        cfg.Topology = cfg.Pairs.Count > 0 && singleGroups.Count > 0 ? "mixed"
            : cfg.Pairs.Count > 0 ? "pair" : "loopback";

        // 有 485 组就按 485 深度检查（232 组不会走 L4）
        var types = simple.Groups.Select(g => (g.Type ?? simple.Mode).ToUpperInvariant()).ToList();
        if (types.Any(t => t == "RS485")) cfg.Mode = "RS485";
        else if (types.Any(t => t == "RS422")) cfg.Mode = "RS422";
        else cfg.Mode = "RS232";

        if (cfg.Pairs.Count == 0 && cfg.Ports.Count == 0)
            cfg.Ports = simple.Ports.ToList();

        // 接线激励源（治具接法不同时由用户指定）
        if (simple.DcdSource is not null || simple.DsrSource is not null ||
            simple.CtsSource is not null || simple.RiSource is not null)
        {
            cfg.Wiring = new FixtureWiring
            {
                DcdSource = simple.DcdSource ?? cfg.Wiring.DcdSource,
                DsrSource = simple.DsrSource ?? cfg.Wiring.DsrSource,
                CtsSource = simple.CtsSource ?? cfg.Wiring.CtsSource,
                RiSource = simple.RiSource ?? cfg.Wiring.RiSource
            };
        }

        // 采样参数
        cfg.Table.SettleMs = simple.SettleMs;
        cfg.Table.Samples = simple.Samples;
        cfg.Table.SampleGapMs = simple.SampleGapMs;

        if (simple.ReadTimeoutMs > 0) cfg.ReadTimeoutMs = simple.ReadTimeoutMs;
        if (!string.IsNullOrWhiteSpace(simple.Payload)) cfg.Payload = simple.Payload!;

        return cfg;
    }
    /// <summary>自动识别：comtest.json（精简）或旧机型配置。</summary>
    public static TestConfig LoadAny(string path)
    {
        var text = File.ReadAllText(path);
        // 精简配置的特征：有 groups，或有 ports 且不含旧格式的任何高级字段
        var simple = text.Contains("\"groups\"") ||
                     (text.Contains("\"ports\"") &&
                      !text.Contains("\"topology\"") &&
                      !text.Contains("\"wiring\"") &&
                      !text.Contains("\"faults\"") &&
                      !text.Contains("\"truthTableFile\""));
        return simple ? LoadSimple(path) : Load(path);
    }

    public static TestConfig Load(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"配置文件不存在：{path}");

        var text = File.ReadAllText(path);
        TestConfig? cfg;
#if NETFRAMEWORK
        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        cfg = ser.Deserialize<TestConfig>(Num.StripLineComments(text));
#else
        cfg = System.Text.Json.JsonSerializer.Deserialize<TestConfig>(text, new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
#endif
        if (cfg is null) throw new InvalidDataException($"配置解析失败：{path}");

        var dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var tablePath = Path.IsPathRooted(cfg.TruthTableFile)
            ? cfg.TruthTableFile
            : Path.Combine(dir, cfg.TruthTableFile);
        // 配置被收进 samples 子目录时，真值表也跟着在 samples 里
        if (!File.Exists(tablePath) && File.Exists(Path.Combine(dir, "samples", cfg.TruthTableFile)))
            tablePath = Path.Combine(dir, "samples", cfg.TruthTableFile);
        cfg.Table = File.Exists(tablePath) ? PinTruthTable.Load(tablePath) : DefaultPins();
        return cfg;
    }

    private static readonly string[] KnownPins = { "dcd", "dsr", "cts", "ri" };
    public static bool IsPin(string name) => KnownPins.Contains(name.ToLowerInvariant());
}
