namespace UniversalComTester.Core;

/// <summary>
/// 测试过程的实时观察者：把引擎内部的"正在驱动什么、刚读到什么"推给界面，
/// 用于实时图形化显示（引脚灯、方向箭头），不影响测试判定逻辑。
/// </summary>
public interface ITestObserver
{
    /// <summary>当前正在驱动哪两个输出（DTR / RTS）。</summary>
    void OnOutputs(string key, bool dtr, bool rts);

    /// <summary>刚采样到的四个输入引脚状态。</summary>
    void OnPins(string key, PinState pins);

    /// <summary>当前进入哪一层（L1 端口 / L2 数据 / L3 引脚 / L4 深检）。</summary>
    void OnLevel(string key, string level);

    /// <summary>有数据收发（用于 TXD/RXD/DCD 的活动灯）。tx=true 发送，false 接收。</summary>
    void OnData(string key, bool tx, int bytes);

    /// <summary>串口对方向：ok=null 表示开始，true/false 表示该方向结果。</summary>
    void OnDirection(string key, string from, string to, bool? ok);
}

public sealed class NullObserver : ITestObserver
{
    public static readonly NullObserver Instance = new();
    public void OnOutputs(string key, bool dtr, bool rts) { }
    public void OnPins(string key, PinState pins) { }
    public void OnLevel(string key, string level) { }
    public void OnData(string key, bool tx, int bytes) { }
    public void OnDirection(string key, string from, string to, bool? ok) { }
}
