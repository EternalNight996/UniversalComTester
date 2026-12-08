using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace UniversalComTester.App;

internal static class Program
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>GUI 模式下把控制台窗口藏掉（双击启动时不会有黑框）。</summary>
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    /// <summary>进程启动即声明 DPI 感知，否则 Console 子系统下 WinForms 不缩放。</summary>
    private static void EnsureDpiAware()
    {
        try
        {
#if NETFRAMEWORK
            SetProcessDPIAware();
#else
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
#endif
        }
        catch { }
    }

    /// <summary>兜住未处理异常：写 logs/crash-*.txt，界面上给可读提示，避免白屏崩溃。</summary>
    private static void InstallCrashHandlers()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportCrash(e.Exception, "UI线程");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ReportCrash(e.ExceptionObject as Exception, "后台线程");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ReportCrash(e.Exception, "任务");
            e.SetObserved();
        };
    }

    private static void ReportCrash(Exception? ex, string source)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "logs");
        var file = Path.Combine(dir, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(file,
                $"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}\r\n来源：{source}\r\n" +
                $"进程：{(Environment.Is64BitProcess ? "x64" : "x86")}  DPI：{Environment.GetEnvironmentVariable("__dpi")}\r\n\r\n" +
                $"{ex}\r\n", new UTF8Encoding(false));
        }
        catch { }

        try
        {
            MessageBox.Show(
                $"程序遇到一个内部错误，已记录到：\n{file}\n\n" +
                $"错误：{ex?.Message}\n\n" +
                "界面仍可继续操作；如果反复出现，请把上面的日志发给开发者。",
                "出现内部错误（已记录）", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch { }
    }

    private static void HideConsoleIfGui()
    {
        var h = GetConsoleWindow();
        if (h != IntPtr.Zero) ShowWindow(h, 0);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        var configDir = Path.Combine(AppContext.BaseDirectory, "config");
        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
        {
            return CliSelfTest.Run(configDir);
        }

        if (args.Any(a => a.Equals("--probe", StringComparison.OrdinalIgnoreCase)))
        {
            return CliProbe.Run(args);
        }

        if (args.Any(a => a.Equals("--perftest", StringComparison.OrdinalIgnoreCase)))
        {
            return PerfTest.Run();
        }

        if (args.Any(a => a.Equals("--cfgtest", StringComparison.OrdinalIgnoreCase)))
        {
            // 构造配置表对话框做冒烟测试（不显示、不写盘）
            try
            {
                // --cfgtest 后可跟一个模版文件名，验证配置表打开的是不是那个文件
                var ci = Array.FindIndex(args, a => a.Equals("--cfgtest", StringComparison.OrdinalIgnoreCase));
                var probe = ci >= 0 && ci + 1 < args.Length ? args[ci + 1] : null;
                var editPath = probe is null ? null : Path.Combine(configDir, probe);
                using var f2 = new ConfigTableForm(configDir, editPath);
                Console.WriteLine($"[OK] 配置表对话框构建成功（三个页签）");
                Console.WriteLine($"[文件] {f2.EditingFile}");
                Console.WriteLine($"[行数] {f2.RowCount}");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] 配置表构建异常：{ex}");
                return 1;
            }
        }

        if (args.Any(a => a.Equals("--diagnose", StringComparison.OrdinalIgnoreCase)))
        {
            return CliDiagnose.Run(args);
        }

        if (args.Any(a => a.Equals("--list-ports", StringComparison.OrdinalIgnoreCase)))
        {
            return CliEtest.ListPorts();
        }

        if (args.Any(a => a.Equals("--etest", StringComparison.OrdinalIgnoreCase)))
        {
            return CliEtest.Run(args, configDir);
        }

        if (args.Any(a => a.Equals("--fixture", StringComparison.OrdinalIgnoreCase)))
        {
            return CliFixture.Run(configDir);
        }

        if (args.Any(a => a.Equals("--judge", StringComparison.OrdinalIgnoreCase)))
        {
            return CliJudge.Run(args);
        }

        if (args.Any(a => a.Equals("--pair", StringComparison.OrdinalIgnoreCase)))
        {
            return CliPair.Run(args);
        }

#if NETFRAMEWORK
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
#else
        ApplicationConfiguration.Initialize();
#endif
        EnsureDpiAware();
        InstallCrashHandlers();
        HideConsoleIfGui();
        var form = new MainForm(args);
        Application.Run(form);
        return form.ExitCode;
    }
}
