// Universal COM AutoTester - UI Demo (C# / WinForms, .NET 8)
// 用途：与 Python(Tkinter) / Rust(egui) 同规格对比。
// 无硬件可跑：内置模拟器，勾选“模拟 DCD 短路”可复现 C123 类故障。
// 运行：dotnet run --project . -- --autorun

using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace ComAutoTesterDemo;

internal static class Program
{
    internal static readonly Stopwatch Boot = Stopwatch.StartNew();

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--autorun")));
    }
}

internal sealed class MainForm : Form
{
    private static readonly string[] Pins = { "DCD", "DSR", "CTS", "RI" };
    private static readonly Color CInfo = Color.FromArgb(212, 212, 212);
    private static readonly Color CWarn = Color.FromArgb(255, 193, 77);
    private static readonly Color CErr = Color.FromArgb(255, 107, 107);
    private static readonly Color COk = Color.FromArgb(107, 212, 107);

    private readonly Dictionary<string, Label> _pinLabels = new();
    private readonly Dictionary<string, int> _pins = new();
    private readonly ComboBox _cbPort = new();
    private readonly ComboBox _cbBaud = new();
    private readonly ComboBox _cbMode = new();
    private readonly CheckBox _chkFault = new();
    private readonly Button _btnOpen = new();
    private readonly Button _btnDtr = new();
    private readonly Button _btnRts = new();
    private readonly ProgressBar _progress = new();
    private readonly Label _lblStatus = new();
    private readonly Panel _banner = new();
    private readonly Label _bannerText = new();
    private readonly RichTextBox _log = new();
    private readonly System.Windows.Forms.Timer _timer = new();

    private int _dtr;
    private int _rts;
    private bool _running;
    private List<(int delay, Action act)> _seq = new();
    private int _idx;
    private Action? _pending;

    public MainForm(bool autorun)
    {
        foreach (var p in Pins) _pins[p] = 0;

        Text = "Universal COM AutoTester - UI Demo  |  C# / WinForms (.NET 8)";
        ClientSize = new Size(980, 680);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(243, 243, 243);
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(920, 640);

        BuildUi();
        RefreshPorts();
        UpdatePins();

        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            var a = _pending;
            _pending = null;
            a?.Invoke();
            NextStep();
        };

        Shown += (_, _) =>
        {
            if (autorun) BeginInvoke(new Action(() => RunSelfTest()));
        };
    }

    private void BuildUi()
    {
        var title = new Label
        {
            Text = "Universal COM AutoTester",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(14, 10)
        };
        var sub = new Label
        {
            Text = "UI Demo · 模拟模式（无需硬件）",
            ForeColor = Color.FromArgb(102, 102, 102),
            AutoSize = true,
            Location = new Point(300, 22)
        };
        Controls.Add(title);
        Controls.Add(sub);

        // ---- 端口与模式 ----
        var g1 = new GroupBox { Text = " 端口与模式 ", Location = new Point(14, 50), Size = new Size(952, 88) };
        Controls.Add(g1);

        g1.Controls.Add(MkLabel("串口", 12, 20));
        _cbPort.Location = new Point(12, 40);
        _cbPort.Width = 108;
        _cbPort.DropDownStyle = ComboBoxStyle.DropDownList;
        g1.Controls.Add(_cbPort);

        var btnRefresh = new Button { Text = "刷新", Location = new Point(128, 39), Size = new Size(58, 27) };
        btnRefresh.Click += (_, _) => RefreshPorts();
        g1.Controls.Add(btnRefresh);

        _btnOpen.Text = "打开端口";
        _btnOpen.Location = new Point(192, 39);
        _btnOpen.Size = new Size(84, 27);
        _btnOpen.Click += (_, _) => TogglePort();
        g1.Controls.Add(_btnOpen);

        g1.Controls.Add(MkLabel("波特率", 292, 20));
        _cbBaud.Location = new Point(292, 40);
        _cbBaud.Width = 96;
        _cbBaud.DropDownStyle = ComboBoxStyle.DropDownList;
        _cbBaud.Items.AddRange(new object[] { "9600", "19200", "38400", "57600", "115200" });
        _cbBaud.SelectedIndex = 4;
        g1.Controls.Add(_cbBaud);

        g1.Controls.Add(MkLabel("测试模式", 404, 20));
        _cbMode.Location = new Point(404, 40);
        _cbMode.Width = 88;
        _cbMode.DropDownStyle = ComboBoxStyle.DropDownList;
        _cbMode.Items.AddRange(new object[] { "RS232", "RS422", "RS485" });
        _cbMode.SelectedIndex = 0;
        g1.Controls.Add(_cbMode);

        _chkFault.Text = "模拟 DCD 短路（故障注入）";
        _chkFault.AutoSize = true;
        _chkFault.Location = new Point(512, 42);
        _chkFault.CheckedChanged += (_, _) => UpdatePins();
        g1.Controls.Add(_chkFault);

        // ---- 引脚状态 ----
        var g2 = new GroupBox
        {
            Text = " 引脚状态（DTR / RTS 输出 → DSR / DCD / CTS 输入） ",
            Location = new Point(14, 146),
            Size = new Size(952, 84)
        };
        Controls.Add(g2);

        for (var i = 0; i < Pins.Length; i++)
        {
            var x = 14 + i * 140;
            var name = Pins[i];
            var lblName = new Label
            {
                Text = name,
                Font = new Font("Consolas", 9.5f, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(x, 34)
            };
            var lblVal = new Label
            {
                Text = "● 0",
                Font = new Font("Segoe UI", 13f),
                ForeColor = Color.FromArgb(192, 0, 0),
                AutoSize = true,
                Location = new Point(x + 44, 29)
            };
            g2.Controls.Add(lblName);
            g2.Controls.Add(lblVal);
            _pinLabels[name] = lblVal;
        }

        g2.Controls.Add(MkLabel("输出控制：", 592, 34));
        _btnDtr.Text = "DTR = 0";
        _btnDtr.Location = new Point(668, 30);
        _btnDtr.Size = new Size(92, 27);
        _btnDtr.Click += (_, _) => ToggleOut("dtr");
        g2.Controls.Add(_btnDtr);

        _btnRts.Text = "RTS = 0";
        _btnRts.Location = new Point(766, 30);
        _btnRts.Size = new Size(92, 27);
        _btnRts.Click += (_, _) => ToggleOut("rts");
        g2.Controls.Add(_btnRts);

        // ---- 操作区 ----
        var btnRun = new Button
        {
            Text = "▶ 运行全检",
            Location = new Point(14, 240),
            Size = new Size(122, 30)
        };
        btnRun.Click += (_, _) => RunSelfTest();
        Controls.Add(btnRun);

        var btnStop = new Button { Text = "停止", Location = new Point(142, 240), Size = new Size(80, 30) };
        btnStop.Click += (_, _) => Stop();
        Controls.Add(btnStop);

        _progress.Location = new Point(234, 246);
        _progress.Size = new Size(340, 18);
        _progress.Maximum = 100;
        Controls.Add(_progress);

        _lblStatus.Text = "就绪";
        _lblStatus.ForeColor = Color.FromArgb(85, 85, 85);
        _lblStatus.AutoSize = true;
        _lblStatus.Location = new Point(586, 249);
        Controls.Add(_lblStatus);

        // ---- 结果横幅 ----
        _banner.Location = new Point(14, 282);
        _banner.Size = new Size(952, 56);
        _banner.BackColor = Color.FromArgb(232, 232, 232);
        _bannerText.Dock = DockStyle.Fill;
        _bannerText.TextAlign = ContentAlignment.MiddleCenter;
        _bannerText.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
        _bannerText.Text = "等待测试";
        _bannerText.ForeColor = Color.FromArgb(51, 51, 51);
        _banner.Controls.Add(_bannerText);
        Controls.Add(_banner);

        // ---- 日志 ----
        var g3 = new GroupBox { Text = " 日志（毫秒级、分级、带方向） ", Location = new Point(14, 346), Size = new Size(952, 320) };
        Controls.Add(g3);

        _log.Dock = DockStyle.Fill;
        _log.BorderStyle = BorderStyle.None;
        _log.BackColor = Color.FromArgb(30, 30, 30);
        _log.ForeColor = CInfo;
        _log.Font = new Font("Consolas", 9f);
        _log.ReadOnly = true;
        _log.WordWrap = false;
        _log.ScrollBars = RichTextBoxScrollBars.Vertical;
        g3.Controls.Add(_log);
    }

    private static Label MkLabel(string text, int x, int y) =>
        new() { Text = text, AutoSize = true, Location = new Point(x, y) };

    // ---------- 动作 ----------
    private void RefreshPorts()
    {
        var ports = new[] { "COM1", "COM3", "COM6", "COM14", "COM18" };
        _cbPort.Items.Clear();
        _cbPort.Items.AddRange(ports);
        _cbPort.SelectedIndex = 1;
        Log("INFO", $"枚举到 {ports.Length} 个串口：{string.Join(", ", ports)}");
    }

    private void TogglePort()
    {
        if (_btnOpen.Text == "打开端口")
        {
            _btnOpen.Text = "关闭端口";
            Log("INFO", $"[{_cbPort.Text}] 端口打开成功 @ {_cbBaud.Text}");
        }
        else
        {
            _btnOpen.Text = "打开端口";
            Log("INFO", $"[{_cbPort.Text}] 端口已关闭");
        }
    }

    private void ToggleOut(string which)
    {
        if (which == "dtr") { _dtr ^= 1; _btnDtr.Text = $"DTR = {_dtr}"; }
        else { _rts ^= 1; _btnRts.Text = $"RTS = {_rts}"; }
        UpdatePins();
        Log("WARN", $"引脚状态读取: DCD={_pins["DCD"]}, DSR={_pins["DSR"]}, CTS={_pins["CTS"]}, RI={_pins["RI"]}");
    }

    private void UpdatePins()
    {
        var fault = _chkFault.Checked;
        _pins["DSR"] = _dtr;
        _pins["DCD"] = fault && _dtr == 1 ? 0 : _dtr;
        _pins["CTS"] = _rts;
        _pins["RI"] = 0;

        foreach (var (name, lbl) in _pinLabels)
        {
            var v = _pins[name];
            lbl.Text = $"● {v}";
            lbl.ForeColor = v == 1 ? Color.FromArgb(16, 124, 16) : Color.FromArgb(192, 0, 0);
        }
    }

    private void SetBanner(string text, Color bg, Color fg)
    {
        _banner.BackColor = bg;
        _bannerText.Text = text;
        _bannerText.ForeColor = fg;
    }

    private void Log(string level, string msg)
    {
        var now = DateTime.Now;
        var ts = now.ToString("HH:mm:ss") + $".{now.Millisecond:000}";
        var color = level switch
        {
            "WARN" => CWarn,
            "ERROR" => CErr,
            "OK" => COk,
            _ => CInfo
        };
        _log.SelectionStart = _log.TextLength;
        _log.SelectionLength = 0;
        _log.SelectionColor = color;
        _log.AppendText($"{ts} {level,-5} {msg}{Environment.NewLine}");
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    // ---------- 测试序列 ----------
    private void RunSelfTest()
    {
        if (_running) return;
        _running = true;
        _dtr = 0;
        _rts = 0;
        _btnDtr.Text = "DTR = 0";
        _btnRts.Text = "RTS = 0";
        _progress.Value = 0;
        UpdatePins();
        _log.Clear();
        SetBanner("测试运行中…", Color.FromArgb(255, 244, 206), Color.FromArgb(92, 68, 0));

        _seq = BuildSequence();
        _idx = 0;
        NextStep();
    }

    private List<(int, Action)> BuildSequence()
    {
        var port = _cbPort.Text;
        return new List<(int, Action)>
        {
            (0, () => { _lblStatus.Text = "Level 1 端口通信"; Log("INFO", $"[{port}] 打开端口 @ {_cbBaud.Text} 8-N-1"); }),
            (140, () => { SetProgress(8); Log("OK", $"[{port}] Level 1 端口通信 OK"); }),
            (80, () => { SetProgress(18); Log("INFO", $"[{port}] 发送: COMTEST!  (hex 43 4F 4D 54 45 53 54 21)"); }),
            (150, () => { SetProgress(30); Log("INFO", $"[{port}] 接收: COMTEST!"); }),
            (60, () => { SetProgress(38); Log("OK", $"[{port}] Level 2 数据链路 OK  (RTT 148 ms)"); }),
            (80, () => { _lblStatus.Text = "Level 3 控制信号"; Log("INFO", $"[{port}] 控制 DTR=1，等待 10 ms"); }),
            (0, () => { _dtr = 1; UpdatePins(); }),
            (80, () => CheckDcd(port)),
            (80, () => Rest(port))
        };
    }

    private void CheckDcd(string port)
    {
        SetProgress(50);
        Log("WARN", $"[{port}] 引脚状态读取: DCD={_pins["DCD"]}, DSR={_pins["DSR"]}, CTS={_pins["CTS"]}, RI={_pins["RI"]}");
        if (_pins["DCD"] != 1)
        {
            Log("ERROR", $"[{port}] DCD 信号异常（预期 High，实际 Low）—— 检查是否短路");
            Log("ERROR", $"[{port}] 判定失败: DCD 引脚短路 / 未跟随 DTR");
            SetBanner($"FAIL   {port}：DCD 信号异常（预期 High，实际 Low）", Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            _lblStatus.Text = "FAIL";
            SetProgress(100);
            _running = false;
            return;
        }
        Log("OK", $"[{port}] DCD 跟随 DTR 正常");
    }

    private void Rest(string port)
    {
        if (!_running) return;
        SetProgress(66);
        Log("INFO", $"[{port}] 控制 RTS=1，等待 10 ms");
        _rts = 1;
        UpdatePins();
        Log("WARN", $"[{port}] 引脚状态读取: DCD={_pins["DCD"]}, DSR={_pins["DSR"]}, CTS={_pins["CTS"]}, RI={_pins["RI"]}");
        if (_pins["CTS"] != 1)
        {
            Log("ERROR", $"[{port}] CTS 信号异常（预期 High，实际 Low）");
            SetBanner($"FAIL   {port}：CTS 信号异常", Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            _running = false;
            return;
        }
        Log("OK", $"[{port}] CTS 跟随 RTS 正常");
        SetProgress(82);
        Log("INFO", $"[{port}] 返回静态：DTR=0, RTS=0");
        _dtr = 0;
        _rts = 0;
        UpdatePins();
        SetProgress(94);
        Log("OK", $"[{port}] Level 3 控制信号 OK（DTR/DSR、RTS/CTS、DCD 三项全通过）");
        SetProgress(100);
        SetBanner("PASS   全部 3 层通过（Level1 端口 / Level2 数据 / Level3 控制信号）",
            Color.FromArgb(223, 246, 221), Color.FromArgb(14, 107, 14));
        _lblStatus.Text = "PASS";
        _running = false;
    }

    private void SetProgress(int v) => _progress.Value = Math.Clamp(v, 0, 100);

    private void NextStep()
    {
        if (!_running || _idx >= _seq.Count) return;
        var (delay, act) = _seq[_idx++];
        if (delay > 0)
        {
            _pending = act;
            _timer.Interval = delay;
            _timer.Start();
        }
        else
        {
            act();
            NextStep();
        }
    }

    private void Stop()
    {
        _running = false;
        _timer.Stop();
        _lblStatus.Text = "已停止";
        SetBanner("ABORTED   操作员已停止", Color.FromArgb(242, 242, 242), Color.FromArgb(85, 85, 85));
        Log("WARN", "操作员中止测试");
    }
}
