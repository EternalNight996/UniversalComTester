using System.Runtime.InteropServices;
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

        if (args.Any(a => a.Equals("--cfgtest", StringComparison.OrdinalIgnoreCase)))
        {
            // 构造配置表对话框做冒烟测试（不显示、不写盘）
            try
            {
                using var f2 = new ConfigTableForm(configDir);
                Console.WriteLine("[OK] 配置表对话框构建成功（三个页签）");
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[FAIL] 配置表构建异常：{ex}");
                return 1;
            }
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
        HideConsoleIfGui();
        var form = new MainForm(args);
        Application.Run(form);
        return form.ExitCode;
    }
}
