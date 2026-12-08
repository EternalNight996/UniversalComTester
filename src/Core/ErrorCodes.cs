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

    /// <summary>
    /// 排查指引：按错误码给出「下一步该量哪里 / 查什么」的人话步骤。
    /// 产线操作员看到 FAIL 时不用猜，照着做即可。
    /// </summary>
    public static string Hint(string code) => code switch
    {
        EnvOsUnsupported => "换用 Windows 7 SP1 以上；32 位系统请用 net48 版。",

        EnvTempNotWritable => "把 %TEMP% 指到可写目录，或用管理员身份运行。",

        PortNotFound => "① 设备管理器确认该 COM 号存在；② USB 转串口是否插好、驱动是否装；"
                      + "③ 换一个 USB 口再看编号；④ 用 --list-ports 列出本机实际串口。",

        PortBusy => "① 关掉串口助手等占用程序；② 检查是否同一口在配置里出现两次；"
                  + "③ 之前测试异常退出可能没释放，重启程序或拔插一次。",

        PortOpenFailed => "① 波特率/数据位是否与设备匹配；② 换线或换 USB 口；③ 用另一个串口工具试能否打开。",

        PortLostDuringTest => "USB 接触不良或供电不足：换带屏蔽的短线、插主板后置 USB、加独立供电 HUB。",

        RxTimeout => "发得出去收不回来，按顺序查：① 治具是否把 TXD 短接到 RXD（232 的 2-3）；"
                   + "② 回环头/短接线是否插牢；③ 用万用表量 TXD-RXD 通断；④ 换一个确认好的回环头复测。",

        RxDataMismatch => "收到数据但内容不对：① 波特率是否一致；② 校验位/停止位是否匹配；"
                        + "③ 线太长或干扰大，降低波特率复测。",

        TxFailed => "① 串口是否被拔掉；② 是否有别的程序抢写；③ 换口复测。",

        PinMismatch => "引脚电平与期望不符：① 检查治具该针是否接对（看 DB9 说明）；"
                     + "② 量该针对地电压；③ 确认激励源配置（dcdSource 等）与治具实际接法一致；"
                     + "④ 换一片良品板验证是板子还是治具。",

        PinStuck => "引脚不随激励变化：① 该针可能对地短路或对电源短路；② 治具探针是否压到位；"
                  + "③ 量 DTR 翻转时该针有无变化；④ 检查是否与其他针连锡。",

        PinNotFollowing => "引脚未跟随控制线：① 确认治具把该针接到了对应的输出（如 DTR→DSR）；"
                         + "② 若治具是反相接法，把配置里的激励源改成 inv-* 形式；③ 量通断。",

        DirForwardFail => "A 发 B 收不到：① RS485 是否 A-A / B-B 直连（不是交叉）；"
                        + "② 万用表量 A-A、B-B 通断；③ A/B 是否接反（可先跑一次极性检测）；"
                        + "④ 若用 RTS 控 DE，确认极性（rtsDirectionControl）。",

        DirBackwardFail => "反向不通（单向故障）：无源治具不会单向坏，优先查发送端的收发器/DE 控制；"
                         + "用 --judge A,B --passive 可直接判定是端口还是治具。",

        Rs485PolarityReversed => "A/B 接反：把治具上 A、B 两根线对调即可。",

        Rs485BusFloating => "总线静默时仍有数据：① 加/确认 120Ω 终端电阻；② 加偏置电阻（A 上拉、B 下拉）；"
                          + "③ 检查屏蔽层接地。",

        Rs485DirectionTiming => "方向切换异常：① DE 释放太慢——缩短保持时间；"
                              + "② DE 常使能——确认 RTS 控制逻辑；③ 换收发器或降低波特率复测。",

        Rs485FrameError => "长帧误码：① 缺终端电阻（线路两端各 120Ω）；② 线太长/无屏蔽；"
                         + "③ 降低波特率复测；④ 检查共地。",

        InternalError => "程序内部异常，日志目录下 crash-*.txt 有堆栈，把它发给开发者。",

        Cancelled => "操作员中止，不是故障。",

        _ => "查看完整日志定位具体端口与层级。"
    };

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
