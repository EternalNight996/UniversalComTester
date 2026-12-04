namespace UniversalComTester.Core;

/// <summary>
/// 串口设备抽象。测试引擎只依赖这个接口，
/// 真实口 / 模拟器 / 将来的 RJCP 实现都能互换。
/// </summary>
public interface IPortDevice : IDisposable
{
    string Name { get; }
    bool IsOpen { get; }
    void Open(int baud);
    void Close();
    void SetDtr(bool on);
    void SetRts(bool on);
    PinState ReadPins();
    void Write(byte[] data);
    /// <summary>读数据；超时返回 0。timeoutMs 为整体超时。</summary>
    int Read(byte[] buffer, int offset, int count, int timeoutMs);
    /// <summary>清空接收缓冲。</summary>
    void Purge();
}

/// <summary>串口层的异常，带上错误码，便于上层直接判定。</summary>
public sealed class PortException : Exception
{
    public string Code { get; }
    public PortException(string code, string message) : base(message) => Code = code;
}
