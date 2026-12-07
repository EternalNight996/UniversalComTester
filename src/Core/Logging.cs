using System.Runtime.InteropServices;
using System.Text;

namespace UniversalComTester.Core;

/// <summary>按 SN 落盘的日志，产线留证用（追加写、带毫秒、不可被操作员随手改）。</summary>
public sealed class FileLogSink : ILogSink, IDisposable
{
    private readonly StreamWriter _writer;
    private readonly object _gate = new();
    public string FilePath { get; }

    public FileLogSink(string directory, string serialNumber)
    {
        Directory.CreateDirectory(directory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var safe = string.Join("_", serialNumber.Split(Path.GetInvalidFileNameChars()));
        // SN 已带时间戳（RUN-20261207-152418）时不再拼第二次，避免文件名重复冗长
        var alreadyStamped = safe.StartsWith("RUN-", StringComparison.OrdinalIgnoreCase)
                          || safe.StartsWith("FIXTURE-", StringComparison.OrdinalIgnoreCase);
        var fileName = alreadyStamped ? $"{safe}.log" : $"{safe}_{stamp}.log";
        FilePath = Path.Combine(directory, fileName);
        var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
        // 不逐行 flush：测试时每秒几十行，同步刷盘会卡住 UI 线程
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = false };
        _writer.WriteLine($"# Universal COM AutoTester  SN={serialNumber}  开始 {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    }

    private int _pending;

    public void Write(LogLevel level, string port, string message)
    {
        lock (_gate)
        {
            _writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} {port,-8} {message}");
            if (++_pending >= 20) { _writer.Flush(); _pending = 0; }   // 每 20 行落盘一次
        }
    }

    public void Flush()
    {
        lock (_gate) { try { _writer.Flush(); _pending = 0; } catch { } }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer.WriteLine($"# 结束 {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            _writer.Dispose();
        }
    }
}

/// <summary>同时写多个接收端（UI + 文件）。</summary>
public sealed class MultiSink : ILogSink
{
    private readonly ILogSink[] _sinks;
    public MultiSink(params ILogSink[] sinks) => _sinks = sinks;

    public void Write(LogLevel level, string port, string message)
    {
        foreach (var sink in _sinks)
        {
            try { sink.Write(level, port, message); }
            catch { /* 单个 sink 失败不影响测试 */ }
        }
    }
}

/// <summary>启动时的环境自检：架构、OS、TEMP 可写（仅警告）（日志/解包依赖）、串口可见性。</summary>
public static class EnvironmentCheck
{
    public sealed record Item(string Name, bool Ok, string Detail, bool Blocking);

    public static List<Item> Run()
    {
        var items = new List<Item>();
        var os = Environment.OSVersion.Version;

        // Win7 判定：6.1 = Win7/2008R2
        var isWin7 = os.Major == 6 && os.Minor == 1;
        items.Add(new Item("操作系统", !isWin7,
            isWin7
                ? "Windows 7 已不再受 .NET 8 支持，请改用 .NET Framework 4.8 版本"
                : $"{Environment.OSVersion.VersionString}（{Environment.OSVersion.Platform}）",
            isWin7));

#if NETFRAMEWORK
        items.Add(new Item("进程架构", true,
            $"{(Environment.Is64BitProcess ? "AMD64" : "x86")}，{(Environment.Is64BitProcess ? "64 位" : "32 位")}进程",
            false));
        items.Add(new Item(".NET 运行时", true, ".NET Framework " + Environment.Version, false));
#else
        items.Add(new Item("进程架构", true,
            $"{RuntimeInformation.ProcessArchitecture}，{(Environment.Is64BitProcess ? "64 位" : "32 位")}进程",
            false));
        items.Add(new Item(".NET 运行时", true, RuntimeInformation.FrameworkDescription, false));
#endif

        // TEMP 可写（仅警告）：日志、系统对话框、单文件解包都依赖
        var tempOk = true;
        var tempDetail = "";
        try
        {
            var probe = Path.Combine(Path.GetTempPath(), $"uct_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            tempDetail = $"可写：{Path.GetTempPath()}";
        }
        catch (Exception ex)
        {
            tempOk = false;
            tempDetail = $"不可写（{ex.GetType().Name}）—— 日志与系统对话框可能失败";
        }
        items.Add(new Item("TEMP 可写（仅警告）", tempOk, tempDetail, false));

        var ports = PlatformPorts.Discover();
        var free = ports.Count(p => p.Exists && !p.Busy);
        var busy = ports.Count(p => p.Busy);
        items.Add(new Item("串口枚举", true, $"共 {ports.Count} 个（空闲 {free}，占用 {busy}）", false));

        return items;
    }
}
