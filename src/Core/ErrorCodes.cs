namespace UniversalComTester.Core;

/// <summary>
/// 错误码体系：维修与 MES 都按这个键聚合。
/// E1xxx 端口/环境　E2xxx 数据链路　E3xxx 控制信号　E9xxx 内部异常
/// </summary>
public static class ErrorCodes
{
    public const string EnvOsUnsupported = "E1000";
    public const string EnvTempNotWritable = "E1001";
    public const string PortNotFound = "E1100";
    public const string PortBusy = "E1101";
    public const string PortOpenFailed = "E1102";
    public const string PortLostDuringTest = "E1103";

    public const string RxTimeout = "E2001";
    public const string RxDataMismatch = "E2002";
    public const string TxFailed = "E2003";

    public const string PinMismatch = "E3001";
    public const string PinStuck = "E3002";
    public const string PinNotFollowing = "E3003";

    /// <summary>串口对正向 A→B 不通。</summary>
    public const string DirForwardFail = "E2401";
    /// <summary>串口对反向 B→A 不通（单向故障 → 优先查发送端的 DE/收发器）。</summary>
    public const string DirBackwardFail = "E2402";
    /// <summary>RS485 极性反接（A/B 对调）。</summary>
    public const string Rs485PolarityReversed = "E2410";
    /// <summary>RS485 总线浮空/噪声：静默期仍有数据进来。</summary>
    public const string Rs485BusFloating = "E2411";
    /// <summary>RS485 方向切换异常：乒乓轮转时成功率骤降（DE 释放慢或常使能）。</summary>
    public const string Rs485DirectionTiming = "E2412";
    /// <summary>RS485 长帧误码（终端电阻/反射/线缆质量）。</summary>
    public const string Rs485FrameError = "E2413";

    public const string InternalError = "E9000";
    public const string Cancelled = "E9001";

    public static string Describe(string code) => code switch
    {
        EnvOsUnsupported => "操作系统/架构不受支持",
        EnvTempNotWritable => "%TEMP% 不可写（日志与单文件解包会失败）",
        PortNotFound => "串口不存在",
        PortBusy => "串口被占用",
        PortOpenFailed => "串口打开失败",
        PortLostDuringTest => "测试中串口消失（USB 掉线）",
        RxTimeout => "接收超时，未收到数据",
        RxDataMismatch => "收到的数据与预期不符",
        TxFailed => "发送失败",
        PinMismatch => "引脚电平与真值表不符",
        PinStuck => "引脚状态不随激励变化（疑似短路/断线）",
        PinNotFollowing => "引脚未跟随对应的控制输出",
        DirForwardFail => "串口对正向（A→B）不通",
        DirBackwardFail => "串口对反向（B→A）不通",
        Rs485PolarityReversed => "RS485 极性反接（A/B 对调）",
        Rs485BusFloating => "RS485 总线浮空或有噪声（静默期仍收到数据）",
        Rs485DirectionTiming => "RS485 方向切换异常（DE 释放慢或常使能）",
        Rs485FrameError => "RS485 长帧误码（终端/线缆质量）",
        InternalError => "内部异常",
        Cancelled => "操作员中止",
        _ => "未知错误"
    };
}
