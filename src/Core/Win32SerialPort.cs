using System.ComponentModel;
using System.Runtime.InteropServices;

namespace UniversalComTester.Core;

/// <summary>
/// 直接用 Win32 通信 API 实现的串口，零第三方依赖。
/// 相比 System.IO.Ports：可控 DTR/RTS、可直接读 MSR 的 DCD/DSR/CTS/RI、
/// 没有 DataReceived 丢字节与 Close 死锁的坑。
/// </summary>
public sealed class Win32SerialPort : IPortDevice
{
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint OpenExisting = 3;
    private const uint PurgeTxAbort = 0x0001;
    private const uint PurgeRxAbort = 0x0002;
    private const uint PurgeTxClear = 0x0004;
    private const uint PurgeRxClear = 0x0008;

    private const uint EscSetRts = 3, EscClearRts = 4, EscSetDtr = 5, EscClearDtr = 6;

    private const uint MsCtsOn = 0x0010;
    private const uint MsDsrOn = 0x0020;
    private const uint MsRingOn = 0x0040;
    private const uint MsRlsdOn = 0x0080;

    private IntPtr _handle = InvalidHandle;
    private static readonly IntPtr InvalidHandle = new(-1);

    public string Name { get; }
    public bool IsOpen => _handle != InvalidHandle;

    public Win32SerialPort(string name)
    {
        Name = name.Trim();
    }

    public void Open(int baud)
    {
        if (IsOpen) return;
        var path = @"\\.\" + Name;
        _handle = CreateFile(path, GenericRead | GenericWrite, 0, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (_handle == InvalidHandle)
        {
            var err = Marshal.GetLastWin32Error();
            _handle = InvalidHandle;
            throw err switch
            {
                2 => new PortException(ErrorCodes.PortNotFound, $"[{Name}] 串口不存在"),
                5 => new PortException(ErrorCodes.PortBusy, $"[{Name}] 串口被其他程序占用"),
                32 => new PortException(ErrorCodes.PortBusy, $"[{Name}] 串口被占用（共享冲突）"),
                _ => new PortException(ErrorCodes.PortOpenFailed, $"[{Name}] 打开失败，Win32 错误 {err}")
            };
        }

        SetupComm(_handle, 8192, 8192);

        if (!GetCommState(_handle, out var dcb))
            throw Fail(ErrorCodes.PortOpenFailed, "GetCommState 失败");
        dcb.DCBlength = (uint)Marshal.SizeOf<Dcb>();
        dcb.BaudRate = (uint)baud;
        dcb.ByteSize = 8;
        dcb.Parity = 0;   // NOPARITY
        dcb.StopBits = 0; // ONESTOPBIT
        // fBinary | DTR enable | RTS enable | TXContinueOnXoff | fAbortOnError=0
        dcb.Flags = (1u << 0) | (1u << 4) | (1u << 7) | (1u << 12);
        if (!SetCommState(_handle, ref dcb))
            throw Fail(ErrorCodes.PortOpenFailed, "SetCommState 失败");

        SetTimeouts(50);
        Purge();
        // 上电静态：DTR/RTS 都拉低，避免和被测板对顶
        SetDtr(false);
        SetRts(false);
    }

    public void Close()
    {
        if (!IsOpen) return;
        try { SetDtr(false); SetRts(false); } catch { /* 关闭路径忽略 */ }
        CloseHandle(_handle);
        _handle = InvalidHandle;
    }

    public void Dispose() => Close();

    public void SetDtr(bool on) => Escape(on ? EscSetDtr : EscClearDtr);

    public void SetRts(bool on) => Escape(on ? EscSetRts : EscClearRts);

    private void Escape(uint func)
    {
        EnsureOpen();
        if (!EscapeCommFunction(_handle, func))
            throw Fail(ErrorCodes.TxFailed, "EscapeCommFunction 失败");
    }

    public PinState ReadPins()
    {
        EnsureOpen();
        if (!GetCommModemStatus(_handle, out var status))
            throw Fail(ErrorCodes.PinMismatch, "GetCommModemStatus 失败");
        return PinState.From(
            (status & MsRlsdOn) != 0,
            (status & MsDsrOn) != 0,
            (status & MsCtsOn) != 0,
            (status & MsRingOn) != 0);
    }

    public void Write(byte[] data)
    {
        EnsureOpen();
        if (!WriteFile(_handle, data, data.Length, out var written, IntPtr.Zero) || written != data.Length)
            throw Fail(ErrorCodes.TxFailed, "WriteFile 失败");
    }

    public int Read(byte[] buffer, int offset, int count, int timeoutMs)
    {
        EnsureOpen();
        SetTimeouts(timeoutMs);
        var chunk = buffer;
        var tmp = new byte[count];
        if (!ReadFile(_handle, tmp, count, out var read, IntPtr.Zero))
        {
            var err = Marshal.GetLastWin32Error();
            if (err == 121 /*ERROR_SEM_TIMEOUT*/ || err == 0) return 0;
            throw Fail(ErrorCodes.PortLostDuringTest, $"ReadFile 失败，Win32 错误 {err}");
        }
        if (read > 0) Buffer.BlockCopy(tmp, 0, chunk, offset, read);
        return read;
    }

    public void Purge()
    {
        if (!IsOpen) return;
        PurgeComm(_handle, PurgeRxClear | PurgeTxClear | PurgeRxAbort | PurgeTxAbort);
    }

    private void SetTimeouts(int readTimeoutMs)
    {
        var t = new CommTimeouts
        {
            ReadIntervalTimeout = 0,
            ReadTotalTimeoutMultiplier = 0,
            ReadTotalTimeoutConstant = (uint)Math.Max(1, readTimeoutMs),
            WriteTotalTimeoutMultiplier = 0,
            WriteTotalTimeoutConstant = 2000
        };
        SetCommTimeouts(_handle, ref t);
    }

    private void EnsureOpen()
    {
        if (!IsOpen) throw new PortException(ErrorCodes.PortOpenFailed, $"[{Name}] 端口未打开");
    }

    private PortException Fail(string code, string what) =>
        new(code, $"[{Name}] {what}，Win32 错误 {Marshal.GetLastWin32Error()}");

    // ---------------- Win32 ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct Dcb
    {
        public uint DCBlength;
        public uint BaudRate;
        public uint Flags;
        public ushort wReserved;
        public ushort XonLim;
        public ushort XoffLim;
        public byte ByteSize;
        public byte Parity;
        public byte StopBits;
        public sbyte XonChar;
        public sbyte XoffChar;
        public sbyte ErrorChar;
        public sbyte EofChar;
        public sbyte EvtChar;
        public ushort wReserved1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CommTimeouts
    {
        public uint ReadIntervalTimeout;
        public uint ReadTotalTimeoutMultiplier;
        public uint ReadTotalTimeoutConstant;
        public uint WriteTotalTimeoutMultiplier;
        public uint WriteTotalTimeoutConstant;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa,
        uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetupComm(IntPtr h, int inQueue, int outQueue);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetCommState(IntPtr h, out Dcb dcb);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetCommState(IntPtr h, ref Dcb dcb);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetCommTimeouts(IntPtr h, ref CommTimeouts timeouts);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool PurgeComm(IntPtr h, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool EscapeCommFunction(IntPtr h, uint func);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetCommModemStatus(IntPtr h, out uint status);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr h, byte[] buffer, int count, out int read, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr h, byte[] buffer, int count, out int written, IntPtr overlapped);
}

/// <summary>不用 System.IO.Ports 的端口枚举：COM1..COM64 逐个探测。</summary>
public static class PlatformPorts
{
    public sealed record PortInfo(string Name, bool Exists, bool Busy);

    public static IReadOnlyList<PortInfo> Discover(int max = 64)
    {
        var list = new List<PortInfo>();
        for (var i = 1; i <= max; i++)
        {
            var name = $"COM{i}";
            var h = CreateFile(@"\\.\" + name, 0x80000000 | 0x40000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h != new IntPtr(-1))
            {
                CloseHandle(h);
                list.Add(new PortInfo(name, true, false));
                continue;
            }

            var err = Marshal.GetLastWin32Error();
            if (err == 5 || err == 32)
                list.Add(new PortInfo(name, true, true)); // 存在但被占用
        }
        return list;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa,
        uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
