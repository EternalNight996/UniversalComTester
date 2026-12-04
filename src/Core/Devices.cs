namespace UniversalComTester.Core;

/// <summary>按配置创建设备（真机 / 模拟对接）。</summary>
public static class DeviceFactory
{
    public static IPortDevice CreateSingle(string port, TestConfig cfg, bool simulated) =>
        simulated
            ? new SimulatedPort(port, cfg.Wiring, cfg.Faults)
            : new Win32SerialPort(port);

    /// <summary>创建一对互连的设备；模拟模式下把两端接成一条总线。</summary>
    public static (IPortDevice A, IPortDevice B) CreatePair(PortPair pair, TestConfig cfg, bool simulated)
    {
        if (!simulated)
            return (new Win32SerialPort(pair.A), new Win32SerialPort(pair.B));

        var a = new SimulatedPort(pair.A, cfg.Wiring, cfg.Faults);
        var b = new SimulatedPort(pair.B, cfg.Wiring, cfg.Faults);
        a.Peer = b;
        b.Peer = a;
        return (a, b);
    }
}
