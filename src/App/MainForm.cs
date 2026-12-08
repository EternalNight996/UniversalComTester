using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using UniversalComTester.Core;

namespace UniversalComTester.App;

public sealed class MainForm : Form, ILogSink, ITestObserver
{
    private static readonly Color InkForGrid = Color.FromArgb(31, 35, 40);
    private static readonly Color CInfo = Color.FromArgb(212, 212, 212);
    private static readonly Color COk = Color.FromArgb(107, 212, 107);
    private static readonly Color CWarn = Color.FromArgb(255, 193, 77);
    private static readonly Color CErr = Color.FromArgb(255, 107, 107);
    private static readonly Color CDim = Color.FromArgb(150, 150, 150);

    private readonly string _configDir;
    private TestConfig _cfg = new();

    private readonly ComboBox _cbModel = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360 };
    private readonly ComboBox _cbMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _cbBaud = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly NumericUpDown _numRetry = new() { Minimum = 0, Maximum = 5, Value = 2, Width = 60 };
    private readonly TextBox _txtSn = new() { Width = 170 };
    private readonly CheckBox _chkSim = new() { Text = "🔒 模拟模式（需密码）", AutoSize = true, Checked = false };

    private readonly CheckedListBox _lstPorts = new() { CheckOnClick = true, Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Button _btnRefresh = new()
    { Text = "刷新端口", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(88, 30), Margin = new Padding(4, 2, 4, 2) };
    private readonly Button _btnAll = new()
    { Text = "全选", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(64, 30), Margin = new Padding(4, 2, 4, 2) };
    private readonly Button _btnNone = new()
    { Text = "全不选", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(70, 30), Margin = new Padding(4, 2, 4, 2) };
    private readonly Button _btnFixture = new()
    { Text = "● 治具自检", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(104, 36), Margin = new Padding(4, 2, 4, 2) };
    private readonly Button _btnCfgTable = new()
    { Text = "⚙ 配置表", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(92, 32), Margin = new Padding(4, 2, 4, 2) };
    private readonly Button _btnLock = new()
    { Text = "○ 锁定界面", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(84, 32), Margin = new Padding(4, 2, 4, 2) };
    private bool _simGuard;          // 程序内切换仿真时不弹密码
    private bool _adminUnlocked;     // 输过一次密码后，本次运行内不再询问
    private bool _logScrollPending;  // 日志待滚动（节流用）
    // 日志先入队，UI 线程每帧批量刷新（避免每条日志一次 BeginInvoke 把消息队列灌满）
    private readonly System.Collections.Concurrent.ConcurrentQueue<(LogLevel level, string port, string msg)> _logQueue = new();
    private bool _uiLocked;          // 界面锁定：只能开始/停止，模版与配置不可动
    private bool _envOk = true;      // 环境自检是否允许开始测试
    private string _db9Port = "";
    private bool _lastDtr, _lastRts;

    private readonly Label _lblCurrent = new()
    { AutoSize = true, Margin = new Padding(10, 9, 2, 0), ForeColor = Color.FromArgb(9, 105, 218) };
    private readonly Label _lblFixture = new()
    { AutoSize = true, Margin = new Padding(10, 9, 2, 0), ForeColor = Color.FromArgb(120, 128, 136) };
    private FixtureState _fixtureState = FixtureGate.Load();

    /// <summary>开始 / 停止 合一：未运行时绿色「▶ 开始测试」，运行中红色「■ 停止测试」。</summary>
    private readonly Button _btnRun = new()
    { Text = "▶ 开始测试", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(132, 38), Margin = new Padding(4, 2, 4, 2) };
    private readonly ProgressBar _progress = new() { Width = 260, Height = 18 };
    private readonly Label _lblStatus = new() { Text = "就绪", AutoSize = true, ForeColor = Color.FromArgb(90, 90, 90) };

    private readonly DataGridView _grid = new();
    private readonly DataGridView _resGrid = new();
    private readonly RichTextBox _log = new();
    private readonly VisualTestPanel _visual = new() { Dock = DockStyle.Fill };
    private readonly Db9Panel _db9 = new() { Dock = DockStyle.Fill };
    private readonly StatsPanel _stats = new() { Dock = DockStyle.Fill };
    private readonly Panel _banner = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(232, 232, 232) };
    private readonly Label _bannerText = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };

    private readonly Dictionary<string, int> _rowIndex = new();
    private readonly Dictionary<string, PortPair> _pairByLabel = new();
    private readonly HashSet<string> _counted = new();
    private int _statPassed, _statFailed, _statFirstPass;
    private double _statSumMs;
    private CancellationTokenSource? _cts;
    private bool _running;
    private readonly bool _autoRun;
    private readonly bool _guiRun;            // --gui：CLI 拉起界面并自动跑一轮
    private readonly bool _demo;              // --demo：慢速演示（每层停顿，整轮约 10 秒）
    private readonly string? _cliSn;
    private readonly string? _cliStation;
    private readonly string? _cliConfig;
    private readonly string? _cliMode;
    private readonly int _closeSeconds;       // >0 时结束后倒计时关闭窗口
    private readonly bool _emitResult;        // 是否输出 R<json>R
    private int _countdown;
    private readonly System.Windows.Forms.Timer _closeTimer = new() { Interval = 1000 };
    public int ExitCode { get; private set; }
    private readonly string? _configFilter;

    public MainForm(string[]? args = null)
    {
        args ??= Array.Empty<string>();
        _autoRun = args.Any(a => a.Equals("--autorun", StringComparison.OrdinalIgnoreCase));
        var ci = Array.FindIndex(args, a => a.Equals("--config", StringComparison.OrdinalIgnoreCase));
        _configFilter = ci >= 0 && ci + 1 < args.Length ? args[ci + 1] : null;

        _guiRun = args.Any(a => a.Equals("--gui", StringComparison.OrdinalIgnoreCase));
        _demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
        _cliSn = Arg(args, "--sn");
        _cliStation = Arg(args, "--station");
        _cliConfig = Arg(args, "--config");
        _cliMode = Arg(args, "--mode");
        _closeSeconds = int.TryParse(Arg(args, "--close"), out var cs) ? Math.Max(0, cs) : 3;
        _emitResult = _guiRun;
        if (_cliConfig is not null) _configFilter = _cliConfig;

        _configDir = Path.Combine(AppContext.BaseDirectory, "config");
        Text = $"Universal COM AutoTester {AppVersion.Full}  ·  产线串口全信号测试（C# / WinForms）";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1160, 780);
        MinimumSize = new Size(1000, 700);
        Font = new Font("Microsoft YaHei UI", 9f);
        BackColor = Color.FromArgb(243, 243, 243);
        // 运行时创建的窗体必须给基准尺寸，否则 WinForms 不做 DPI 缩放，200% 下会挤成一团
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        BuildUi();
        LoadModels();
        RunEnvironmentCheck();
        AppendLog(LogLevel.Ok, "VER", $"{AppVersion.Full}（构建 {AppVersion.BuildDate}）");
        AppendLog(LogLevel.Info, "SYS", $"配置目录：{_configDir}");
        AppendLog(LogLevel.Info, "SYS", "就绪。选模版后点『开始测试』；改配置在『⚙ 配置表』里（含存为模版/重载）。");
#if !NETFRAMEWORK

#endif

        var uiTimer = new System.Windows.Forms.Timer { Interval = 33 };   // 30fps
        var perfTick = 0;
        uiTimer.Tick += (_, _) =>
        {
            DrainLogQueue();
            // 日志滚动节流：每 200ms 最多滚一次（原来每行都滚）
            if (_logScrollPending)
            {
                _logScrollPending = false;
                if (!_log.IsDisposed)
                {
                    _log.SelectionStart = _log.TextLength;
                    _log.SelectionLength = 0;
                    _log.ScrollToCaret();
                }
            }
            if (++perfTick % 15 == 0 && _running && VisualTestPanel.LastFrameUs > 0)
                AppendLog(LogLevel.Info, "PERF", $"拓扑单帧 {VisualTestPanel.LastFrameUs / 1000.0:F2} ms");
        };
        uiTimer.Tick += (_, _) =>
        {
            // 只重绘需要动的区域：有引脚活动刷整块，仅数据流动时只刷底部箭头区
            if (_db9.HasActivity) _db9.Invalidate();
            else if (_db9.HasFlow)
                _db9.Invalidate(new Rectangle(0, Math.Max(0, _db9.Height - (int)(90 * (DeviceDpi / 96f))),
                    _db9.Width, (int)(90 * (DeviceDpi / 96f))));
            if (_visual.HasAnim) _visual.Invalidate();
        };
        uiTimer.Start();

        if (_guiRun)
        {
            Shown += (_, _) =>
            {
                if (Environment.GetCommandLineArgs().Any(a => a.Equals("--sim", StringComparison.OrdinalIgnoreCase)))
                {
                    SetSimSilently(true);
                    AppendLog(LogLevel.Warn, "SYS", "仿真模式（--sim）：不打开真实串口");
                }
                if (!string.IsNullOrWhiteSpace(_cliMode))
                {
                    var m = _cliMode!.Trim().ToUpperInvariant();
                    if (_cbMode.Items.Contains(m)) _cbMode.SelectedItem = m;
                }
                AppendLog(LogLevel.Info, "SYS", $"CLI 驱动界面：工站={_cliStation ?? "-"}（SN/MES 由平台负责，这里不取 SN）");
                BeginInvoke(new Action(() => OnStart(this, EventArgs.Empty)));
            };
        }
        else if (_autoRun)
        {
            Shown += (_, _) =>
            {
                if (args.Any(a => a.Equals("--sim", StringComparison.OrdinalIgnoreCase)))
                {
                    SetSimSilently(true);
                    AppendLog(LogLevel.Warn, "SYS", "仿真模式（--sim）");
                }
                BeginInvoke(new Action(() => OnStart(this, EventArgs.Empty)));
            };
        }
        else if (_demo)
        {
            SetSimSilently(true);
            Shown += (_, _) => BeginInvoke(new Action(() => OnStart(this, EventArgs.Empty)));
        }
        else if (args.Any(a => a.Equals("--cfgtable", StringComparison.OrdinalIgnoreCase)))
        {
            Shown += (_, _) => BeginInvoke(new Action(() =>
            {
                try
                {
                    var target = (_cbModel.SelectedItem as ModelItem)?.Path;
                    using var dlg = new ConfigTableForm(_configDir, target);
                    dlg.ShowDialog(this);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, $"配置表打开失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }));
        }
        else if (args.Any(a => a.Equals("--autofixture", StringComparison.OrdinalIgnoreCase)))
        {
            Shown += (_, _) => BeginInvoke(new Action(() => OnFixtureCheck(this, EventArgs.Empty)));
        }
    }

    // ------------------------------------------------------------------ UI

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(10),
            BackColor = Theme.Bg
        };
        var dpi = DeviceDpi / 96f;
        // 5 行：参数(自适) / 操作(自适) / 横幅(固定) / 拓扑(62%) / 日志(38%)
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, (int)(56 * dpi)));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
        // 右侧栏：DB9 引脚 / 结果输出 / 实时统计
        var side = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 30));

        var gbDb9 = new ThemeGroupBox { Text = " DB9 实时引脚 ", Dock = DockStyle.Fill, Padding = new Padding(4) };
        Theme.StyleGroup(gbDb9);
        gbDb9.Controls.Add(PadWrap(_db9, (int)(30 * dpi)));
        side.Controls.Add(gbDb9, 0, 0);

        var gbResult = new ThemeGroupBox { Text = " 结果输出 ", Dock = DockStyle.Fill, Padding = new Padding(4) };
        Theme.StyleGroup(gbResult);
        SetupResultGrid();
        SetupGrid();          // 隐藏的明细表仍要建列，否则回填行会抛异常
        gbResult.Controls.Add(PadWrap(_resGrid, (int)(28 * dpi)));
        side.Controls.Add(gbResult, 0, 1);

        var gbStats = new ThemeGroupBox { Text = " 实时统计 ", Dock = DockStyle.Fill, Padding = new Padding(4) };
        Theme.StyleGroup(gbStats);
        gbStats.Controls.Add(_stats);
        side.Controls.Add(gbStats, 0, 2);

        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
        outer.Controls.Add(root, 0, 0);
        outer.Controls.Add(side, 1, 0);
        Controls.Add(outer);

        // ---- 参数区 ----
        var gbParam = new ThemeGroupBox { Text = " 模版与参数 ", Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        gbParam.Padding = new Padding(8, gbParam.HeaderH + 6, 8, 8);
        Theme.StyleGroup(gbParam);
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        flow.Controls.Add(MkLabel("模版"));
        flow.Controls.Add(_cbModel);
        flow.Controls.Add(_chkSim);
        gbParam.Controls.Add(flow);
        root.Controls.Add(gbParam, 0, 0);

        // ---- 操作栏（无端口列表：测哪些口由 comtest.json 决定） ----
        var gbPort = new ThemeGroupBox { Text = " 操作 ", Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        gbPort.Padding = new Padding(8, gbPort.HeaderH + 6, 8, 8);
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true
        };
        right.Controls.Add(_btnRun);
        right.Controls.Add(_btnRefresh);
        right.Controls.Add(_btnCfgTable);
        right.Controls.Add(_btnFixture);
        right.Controls.Add(_btnLock);
        right.Controls.Add(_progress);
        right.Controls.Add(_lblStatus);
        right.Controls.Add(_lblCurrent);
        right.Controls.Add(_lblFixture);
        gbPort.Controls.Add(right);
        root.Controls.Add(gbPort, 0, 1);

        // ---- 结果横幅 ----
        _bannerText.Text = "等待测试";
        _bannerText.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
        _bannerText.ForeColor = Color.FromArgb(60, 60, 60);
        _banner.Controls.Add(_bannerText);
        _banner.Resize += (_, _) => _banner.Region = RoundedRegion(_banner.Width, _banner.Height, 8);
        root.Controls.Add(_banner, 0, 2);

        // ---- 主区：实时拓扑视图（程序一打开就画出来） ----
        var gbTopo = new ThemeGroupBox { Text = " 实时测试视图（端口连接拓扑） ", Dock = DockStyle.Fill, Padding = new Padding(6) };
        Theme.StyleGroup(gbTopo);
        _visual.Dock = DockStyle.Fill;
        gbTopo.Controls.Add(_visual);
        root.Controls.Add(gbTopo, 0, 3);

        // ---- 日志 ----
        var gbLog = new ThemeGroupBox { Text = " 日志（毫秒级 / 分级 / 带端口方向） ", Dock = DockStyle.Fill, Padding = new Padding(6) };
        Theme.StyleGroup(gbLog);

        _log.Dock = DockStyle.Fill;
        _log.BackColor = Theme.LogBg;
        _log.ForeColor = Theme.LogText;
        _log.Font = new Font("Consolas", 9f);
        _log.BorderStyle = BorderStyle.None;
        _log.ReadOnly = true;
        _log.WordWrap = false;
        _log.ScrollBars = RichTextBoxScrollBars.Vertical;
        gbLog.Controls.Add(PadWrap(_log, (int)(30 * dpi)));
        root.Controls.Add(gbLog, 0, 4);

        // GitHub 主题按钮
        StyleRunButton(false);
        foreach (var b in new[] { _btnRefresh, _btnFixture, _btnCfgTable, _btnLock })
            Theme.StyleDefault(b);

        // 事件
        _btnRefresh.Click += (_, _) => RefreshPorts();
        _btnAll.Click += (_, _) => SetAllPorts(true);
        _btnNone.Click += (_, _) => SetAllPorts(false);
        _chkSim.CheckedChanged += (_, _) =>
        {
            if (_simGuard) return;
            if (AskAdmin())
            {
                AppendLog(LogLevel.Info, "CFG", _chkSim.Checked
                    ? "已启用仿真模式（不打开真实串口）"
                    : "已关闭仿真模式");
                return;
            }
            _simGuard = true;
            _chkSim.Checked = !_chkSim.Checked;
            _simGuard = false;
        };
        // 开始 / 停止 合一
        _btnRun.Click += (_, _) =>
        {
            if (_running)
            {
                AppendLog(LogLevel.Warn, "SYS", "操作员请求停止…");
                _cts?.Cancel();
            }
            else OnStart(null, EventArgs.Empty);
        };
        _btnFixture.Click += OnFixtureCheck;
        _btnCfgTable.Click += (_, _) =>
        {
            if (_uiLocked)
            {
                MessageBox.Show(this, "界面已锁定，不能修改配置。\r\n点『● 解锁界面』并输入密码后可操作。",
                    "已锁定", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!AskAdmin()) return;

            // 编辑的必须是「当前选中的模版」，否则改了压力测试却写进 comtest.json
            var current = (_cbModel.SelectedItem as ModelItem)?.Path;
            var keepName = current is null ? null : Path.GetFileName(current);
            if (current is not null)
                AppendLog(LogLevel.Info, "CFG", $"打开配置表，正在编辑：{current}");

            using var dlg = new ConfigTableForm(_configDir, current);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            // 配置表内可能存过新模版，重新扫一遍，并把选中项恢复到刚才那个
            LoadModels();
            if (keepName is not null)
            {
                for (var i = 0; i < _cbModel.Items.Count; i++)
                {
                    if (_cbModel.Items[i] is ModelItem mi &&
                        Path.GetFileName(mi.Path).Equals(keepName, StringComparison.OrdinalIgnoreCase))
                    { _cbModel.SelectedIndex = i; break; }
                }
            }
            AppendLog(LogLevel.Ok, "CFG", $"配置表已保存到 {Path.GetFileName(current ?? "comtest.json")}，拓扑已刷新");
        };
        _btnLock.Click += (_, _) => ToggleLock();
        _visual.PortClicked += key =>
        {
            // 没有「跟随最新」按钮了：点卡片锁定，再点同一张取消回到自动跟随
            if (_db9Port == key)
            {
                SetDb9Port("");
                _visual.SetSelected("");
                AppendLog(LogLevel.Info, "UI", "已恢复自动跟随最新端口");
            }
            else
            {
                _visual.SetSelected(key);
                SetDb9Port(key);
                AppendLog(LogLevel.Info, "UI", $"已锁定 {key} 的引脚详情（再点一次取消）");
            }
        };
        _cbModel.SelectedIndexChanged += (_, _) => ApplyConfig(_cbModel.SelectedIndex);
        ApplyLockState();
    }

    /// <summary>右侧栏的结果输出：端口 / 结果 / 错误码，一行一个。</summary>
    private void SetupResultGrid()
    {
        _resGrid.Dock = DockStyle.Fill;
        _resGrid.ReadOnly = true;
        _resGrid.AllowUserToAddRows = false;
        _resGrid.AllowUserToResizeRows = false;
        _resGrid.RowHeadersVisible = false;
        _resGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _resGrid.MultiSelect = false;
        _resGrid.BorderStyle = BorderStyle.None;
        _resGrid.BackgroundColor = Color.White;
        _resGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _resGrid.ColumnHeadersHeight = 26;
        _resGrid.RowTemplate.Height = 24;
        _resGrid.Font = new Font("Microsoft YaHei UI", 8.5f);
        _resGrid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold);
        _resGrid.Columns.Clear();
        _resGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "port", HeaderText = "端口", FillWeight = 42 });
        _resGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "res", HeaderText = "结果", FillWeight = 28 });
        _resGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "code", HeaderText = "错误码", FillWeight = 30 });

        // 右侧栏美化：浅色表头、无网格线、隔行底纹
        _resGrid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(250, 251, 252);
        _resGrid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        _resGrid.GridColor = Color.FromArgb(235, 238, 242);
        _resGrid.EnableHeadersVisualStyles = false;
        _resGrid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(244, 246, 249);
        _resGrid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(70, 78, 88);
        _resGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 246, 249);
        _resGrid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(226, 236, 250);
        _resGrid.DefaultCellStyle.SelectionForeColor = InkForGrid;
    }

    private void AddResultRow(string port, bool pass, string? code)
    {
        // 先查后加：同一端口/端口对只保留一行
        for (var k = 0; k < _resGrid.Rows.Count; k++)
        {
            if (_resGrid.Rows[k].Cells[0].Value as string != port) continue;
            _resGrid.Rows[k].Cells[1].Value = pass ? "PASS" : "FAIL";
            _resGrid.Rows[k].Cells[2].Value = code ?? "";
            StyleResultRow(_resGrid.Rows[k], pass);
            return;
        }
        var i = _resGrid.Rows.Add(port, pass ? "PASS" : "FAIL", code ?? "");
        StyleResultRow(_resGrid.Rows[i], pass);
        var row = _resGrid.Rows[i];
        try { _resGrid.FirstDisplayedScrollingRowIndex = i; } catch { }
    }

    private static void StyleResultRow(DataGridViewRow row, bool pass)
    {
        row.DefaultCellStyle.BackColor = pass ? Color.FromArgb(236, 253, 243) : Color.FromArgb(253, 236, 235);
        row.DefaultCellStyle.ForeColor = pass ? Color.FromArgb(26, 127, 55) : Color.FromArgb(207, 34, 46);
    }

    private void SetupGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.ReadOnly = true;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.BackgroundColor = Color.White;
        _grid.BorderStyle = BorderStyle.None;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        _grid.ColumnHeadersHeight = 40;
        _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
        _grid.ColumnHeadersDefaultCellStyle.Font =
            new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
        _grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.DefaultCellStyle.Font = new Font("Microsoft YaHei UI", 9f);
        _grid.RowTemplate.Height = 28;
        _grid.Columns.Add("port", "端口");
        _grid.Columns.Add("l1", "L1 端口");
        _grid.Columns.Add("l2", "L2 正向");
        _grid.Columns.Add("l3", "L3 反向");
        _grid.Columns.Add("l4", "L4 深检");
        _grid.Columns.Add("result", "结果");
        _grid.Columns.Add("ms", "耗时ms");
        _grid.Columns.Add("code", "错误码");
        _grid.Columns.Add("detail", "说明");
        foreach (DataGridViewColumn c in _grid.Columns)
        {
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
        }
        _grid.Columns["port"]!.FillWeight = 12;
        _grid.Columns["l1"]!.FillWeight = 9;
        _grid.Columns["l2"]!.FillWeight = 9;
        _grid.Columns["l3"]!.FillWeight = 9;
        _grid.Columns["l4"]!.FillWeight = 9;
        _grid.Columns["result"]!.FillWeight = 7;
        _grid.Columns["ms"]!.FillWeight = 8;
        _grid.Columns["code"]!.FillWeight = 9;
        _grid.Columns["detail"]!.FillWeight = 30;
    }

    /// <summary>把控件放进带顶部内边距的容器，避免被 GroupBox 标题压住。</summary>
    private static Control PadWrap(Control child, int topPad)
    {
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, topPad, 4, 4) };
        child.Dock = DockStyle.Fill;
        panel.Controls.Add(child);
        return panel;
    }

    private static string? Arg(string[] args, string key)
    {
        var i = Array.FindIndex(args, a => a.Equals(key, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    /// <summary>结束后倒计时关闭窗口（CLI 驱动 GUI 时用）。</summary>
    private void StartAutoClose()
    {
        _countdown = _closeSeconds;
        if (_countdown <= 0) { Close(); return; }
        var baseText = _bannerText.Text;
        _closeTimer.Tick += (_, _) =>
        {
            _countdown--;
            if (_countdown <= 0) { _closeTimer.Stop(); Close(); return; }
            _bannerText.Text = $"{baseText}   （{_countdown} 秒后自动关闭）";
        };
        _bannerText.Text = $"{baseText}   （{_countdown} 秒后自动关闭）";
        _closeTimer.Start();
    }

    private static string Trim(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s!.Replace("\r", " ").Replace("\n", " ");
        return s.Length <= max ? s : s.Substring(0, max) + "…";
    }

    /// <summary>圆角裁剪区域（横幅用），尺寸太小直接返回 null。</summary>
    private static Region? RoundedRegion(int w, int h, int radius)
    {
        if (w <= 2 || h <= 2) return null;
        radius = Math.Max(1, Math.Min(radius, Math.Min(w, h) / 2));
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        var d = radius * 2;
        path.AddArc(0, 0, d, d, 180, 90);
        path.AddArc(w - d, 0, d, d, 270, 90);
        path.AddArc(w - d, h - d, d, d, 0, 90);
        path.AddArc(0, h - d, d, d, 90, 90);
        path.CloseFigure();
        return new Region(path);
    }

    private static Label MkLabel(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 6, 2, 0) };

    // ------------------------------------------------------------- 配置/端口

    private sealed record ModelItem(string Display, string Path)
    {
        public override string ToString() => Display;
    }

    private void LoadModels()
    {
        _cbModel.Items.Clear();
        if (Directory.Exists(_configDir))
        {
            // 主配置优先（comtest.json），历史机型仍在 samples 里可选
            var files = Directory.GetFiles(_configDir, "*.json")
                .Where(f => !Path.GetFileName(f).StartsWith("pins", StringComparison.OrdinalIgnoreCase)
                            && !Path.GetFileName(f).StartsWith("fixture", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f).Equals("comtest.json", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(f => f)
                .ToList();


            foreach (var file in files)
            {
                try
                {
                    var cfg = TestConfig.LoadAny(file);
                    _cbModel.Items.Add(new ModelItem($"{cfg.Model}  [{Path.GetFileName(file)}]", file));
                }
                catch (Exception ex)
                {
                    AppendLog(LogLevel.Warn, "SYS", $"配置 {Path.GetFileName(file)} 载入失败：{ex.Message}");
                }
            }
        }
        if (_cbModel.Items.Count == 0)
        {
            AppendLog(LogLevel.Warn, "SYS", $"未找到配置文件（{_configDir}），使用内置默认值");
            _cfg = new TestConfig();
            _ctlFallback();
            return;
        }
        _cbModel.SelectedIndex = 0;

        if (_configFilter is not null)
        {
            for (var i = 0; i < _cbModel.Items.Count; i++)
            {
                if (_cbModel.Items[i] is ModelItem mi &&
                    Path.GetFileName(mi.Path).Equals(Path.GetFileName(_configFilter), StringComparison.OrdinalIgnoreCase))
                {
                    _cbModel.SelectedIndex = i;
                    break;
                }
            }
        }
    }

    private void _ctlFallback()
    {
        _cbMode.SelectedIndex = 0;
        _cbBaud.SelectedIndex = 4;
        _numRetry.Value = 2;
        _lstPorts.Items.Clear();
        foreach (var p in _cfg.Ports) _lstPorts.Items.Add(p, true);
    }

    private void ApplyConfig(int index)
    {
        if (index < 0 || index >= _cbModel.Items.Count) return;
        var item = (ModelItem)_cbModel.Items[index]!;
        try
        {
            _cfg = TestConfig.LoadAny(item.Path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"配置载入失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        _cbMode.SelectedItem = _cbMode.Items.Contains(_cfg.Mode) ? _cfg.Mode : "RS232";
        var baud = _cfg.Baud.ToString();
        _cbBaud.SelectedItem = _cbBaud.Items.Contains(baud) ? baud : "115200";
        _numRetry.Value = Num.Clamp(_cfg.Retry, 0, 5);
        SetSimSilently(_cfg.Simulated);
        RefreshPorts();
        _db9.SetPairMode(_cfg.IsPairMode, _cfg.Pairs.Count > 0 ? _cfg.Pairs[0].A : "A",
            _cfg.Pairs.Count > 0 ? _cfg.Pairs[0].B : "B");

        RefreshTopologyPreview();
        _fixtureState = FixtureGate.Load(_cfg.FixtureValidHours);
        UpdateFixtureLabel();
        AppendLog(LogLevel.Ok, "CFG", $"已载入模版「{_cfg.Model}」← {item.Path}");
        var parts = new List<string>();
        if (_cfg.Pairs.Count > 0) parts.Add($"{_cfg.Pairs.Count} 对串口");
        var singleN = SingleCount();
        if (singleN > 0) parts.Add($"{singleN} 个单口");
        AppendLog(LogLevel.Info, "SYS",
            $"配置内容：{(parts.Count > 0 ? string.Join(" + ", parts) : "（空）")}，模式 {_cfg.Mode}，真值表「{_cfg.Table?.Name}」");
    }

    /// <summary>配置里"单口回环"项的个数（已排除成对端口）。</summary>
    private int SingleCount()
    {
        var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _cfg.Pairs) { paired.Add(p.A); paired.Add(p.B); }
        return _cfg.Ports.Count(p => !paired.Contains(p));
    }

    private void RefreshPorts()
    {
        _lstPorts.Items.Clear();
        _pairByLabel.Clear();

        if (_cfg.IsPairMode)
        {
            foreach (var p in _cfg.Pairs)
            {
                _pairByLabel[p.Label] = p;
                _lstPorts.Items.Add(p.Label, true);
            }
            AppendLog(LogLevel.Info, "SYS",
                $"串口对模式：{_cfg.Pairs.Count} 对 {string.Join(", ", _cfg.Pairs.Select(p => p.Label))}" +
                (_cfg.RtsDirectionControl ? $"，RS485 方向控制 RTS/DE 保持 {_cfg.RtsHoldMs} ms" : ""));
            return;
        }

        // 这是单口模式：只打印配置要测的口；本机有哪些口仅作提示，不参与"要测哪些口"的判定
        foreach (var p in _cfg.Ports) _lstPorts.Items.Add(p, true);
        AppendLog(LogLevel.Info, "SYS",
            $"{(_chkSim.Checked ? "模拟模式" : "真实模式")}：配置要测 {_cfg.Ports.Count} 个口 {string.Join(", ", _cfg.Ports)}");
        if (!_chkSim.Checked)
        {
            var discovered = PlatformPorts.Discover();
            var configPorts = new HashSet<string>(_cfg.Ports, StringComparer.OrdinalIgnoreCase);
            var missing = _cfg.Ports.Where(p => discovered.All(d => !d.Name.Equals(p, StringComparison.OrdinalIgnoreCase))).ToList();
            AppendLog(LogLevel.Info, "SYS",
                $"本机枚举到 {discovered.Count} 个串口：{(discovered.Count == 0 ? "（无）" : string.Join(", ", discovered.Select(d => d.Name)))}");
            if (missing.Count > 0)
                AppendLog(LogLevel.Warn, "SYS",
                    $"配置里的 {string.Join(", ", missing)} 本机不存在 —— 检查 USB/驱动，或改配置");
        }
    }

    private void SetAllPorts(bool check)
    {
        for (var i = 0; i < _lstPorts.Items.Count; i++) _lstPorts.SetItemChecked(i, check);
    }

    /// <summary>
    /// 要测哪些口，**只以当前配置为准**。
    /// 旧实现会去读隐藏的 _lstPorts.CheckedItems，而真实模式下那里装的是「本机枚举到的串口」
    /// 且默认不勾选 → 换模版/改配置都不生效，还会报"配置里没有任何端口"。这是必须避免的坑。
    /// </summary>
    private List<string> SelectedPorts()
    {
        var list = new List<string>();
        var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _cfg.Pairs)
        {
            list.Add(p.Label);
            paired.Add(p.A);
            paired.Add(p.B);
        }
        foreach (var p in _cfg.Ports)
            if (!paired.Contains(p)) list.Add(p);
        return list;
    }

    // ------------------------------------------------------------- 测试流程

    private async void OnStart(object? sender, EventArgs e)
    {
        if (_running) return;
        var ports = SelectedPorts();
        if (ports.Count == 0)
        {
            MessageBox.Show(this, "配置里没有任何端口，请检查 comtest.json 的 groups。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (_cfg.RequireFixtureCheck && !_fixtureState.IsValid())
        {
            var ans = MessageBox.Show(this,
                $"治具自检未通过或已过期。\n\n当前状态：{_fixtureState.Summary()}\n\n" +
                "未自检就测产品，治具问题会被误判成产品不良。\n仍然继续吗？",
                "治具自检提示", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ans != DialogResult.Yes) return;
        }

        // 不需要 SN：平台负责 SN/MES，这里只用时间戳给日志起名
        var sn = "RUN-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");

        if (_demo)
        {
            _cfg.Etest.DemoSlowMs = 3000;   // 每层停 3 秒，整轮约 10 秒
            SetSimSilently(true);
            AppendLog(LogLevel.Warn, "DEMO", "演示模式：每层停顿 3 秒，用于观察界面动态");
        }

        _running = true;
        StyleRunButton(true);          // 变红「■ 停止测试」
        ApplyLockState();              // 运行时禁止改模版/配置
        _progress.Value = 0;
        _grid.Rows.Clear();
        _resGrid.Rows.Clear();
        _rowIndex.Clear();
        foreach (var p in ports) AddRow(p);

        var paired2 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _cfg.Pairs) { paired2.Add(p.A); paired2.Add(p.B); }
        var cards = new List<(string key, string a, string b, bool pair)>();
        foreach (var p in _cfg.Pairs) cards.Add((p.Label, p.A, p.B, true));
        foreach (var p in _cfg.Ports)
            if (!paired2.Contains(p)) cards.Add((p, p, "", false));
        _visual.Reset($"{_cfg.Mode} · {cards.Count} 项", cards);
        _visual.SetHint($"{_cfg.Model}  ·  运行中…");
        _counted.Clear();
        _statPassed = _statFailed = _statFirstPass = 0;
        _statSumMs = 0;
        _stats.Reset(cards.Count);
        _lastCurrent = "";
        _lblCurrent.Text = $"测试中：{cards.Count} 项并发…";
        _lblCurrent.ForeColor = Color.FromArgb(9, 105, 218);
        foreach (var cd in cards) _visual.SetState(cd.key, CardState.Testing);
        SetBanner("测试运行中…", Color.FromArgb(255, 244, 206), Color.FromArgb(92, 68, 0));
        _lblStatus.Text = "运行中";

        _cts = new CancellationTokenSource();
        var logDir = Path.Combine(AppContext.BaseDirectory, "logs");
        using var fileSink = new FileLogSink(logDir, sn);
        var sink = new MultiSink(this, fileSink);
        AppendLog(LogLevel.Info, "SYS", $"日志文件：{fileSink.FilePath}");

        try
        {
            var progress = new Progress<PortRunResult>(UpdateRow);

            // 混装板：先跑成对组（RS485/422），再跑单口组（RS232），最后合并
            var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in _cfg.Pairs) { paired.Add(p.A); paired.Add(p.B); }
            var pairList = _cfg.Pairs.ToList();
            var singleList = _cfg.Ports.Where(p => !paired.Contains(p)).ToList();

            var all = new List<PortRunResult>();
            var stressMs = _cfg.StressMs;
            var deadline = stressMs > 0 ? DateTime.Now.AddMilliseconds(stressMs) : DateTime.MinValue;
            var rounds = 0;
            var failRounds = 0;
            var consecutiveFail = 0;
            var started = DateTime.Now;
            var board = new BoardRunResult { SerialNumber = sn, Model = _cfg.Model, StartTime = started };

            do
            {
                all.Clear();
                if (pairList.Count > 0)
                {
                    var pairRunner = new PairBoardRunner(_cfg, sink, this) { QuietStart = rounds > 0 };
                    var r = await pairRunner.RunAsync(sn, pairList,
                        p => DeviceFactory.CreatePair(p, _cfg, _chkSim.Checked), progress, _cts.Token);
                    all.AddRange(r.Ports);
                }
                if (singleList.Count > 0)
                {
                    var runner = new BoardRunner(_cfg, sink, this) { QuietStart = rounds > 0 };
                    var r = await runner.RunAsync(sn, singleList, CreateDevice, progress, _cts.Token);
                    all.AddRange(r.Ports);
                }
                rounds++;
                var roundOk = all.All(p => p.Pass);
                if (!roundOk) failRounds++;
                if (stressMs > 0)
                {
                    _lblCurrent.Text = $"压力测试：第 {rounds} 轮，失败 {failRounds} 轮";
                    AppendLog(roundOk ? LogLevel.Ok : LogLevel.Warn, "STRESS",
                        $"第 {rounds} 轮：{(roundOk ? "全部通过" : "有失败")}");

                    // 连续 3 轮全失败：硬件根本不通，再跑没有意义
                    if (roundOk) consecutiveFail = 0; else consecutiveFail++;
                    if (consecutiveFail >= 3)
                    {
                        AppendLog(LogLevel.Error, "STRESS",
                            $"连续 {consecutiveFail} 轮全部失败，提前结束压力测试（先排查接线/治具，别再空跑）");
                        break;
                    }
                }
            } while (stressMs > 0 && DateTime.Now < deadline && !_cts.IsCancellationRequested);

            board.Ports.AddRange(all);
            board.EndTime = DateTime.Now;

            if (stressMs > 0)
            {
                AppendLog(failRounds == 0 ? LogLevel.Ok : LogLevel.Error, "STRESS",
                    $"压力测试结束：{rounds} 轮，失败 {failRounds} 轮，用时 {board.ElapsedMs:F0} ms");
                SetBanner($"压力测试  {rounds} 轮  ·  失败 {failRounds} 轮  ·  {board.ElapsedMs / 1000:F1} s",
                    failRounds == 0 ? Color.FromArgb(223, 246, 221) : Color.FromArgb(253, 231, 233),
                    failRounds == 0 ? Color.FromArgb(14, 107, 14) : Color.FromArgb(164, 38, 44));
                _progress.Value = 100;
                UpdateRowDone(board.Ports);
                return;
            }

            _progress.Value = 100;
            UpdateRowDone(board.Ports);
            ShowBoardResult(board);
        }
        catch (OperationCanceledException)
        {
            SetBanner("ABORTED   操作员已中止", Color.FromArgb(240, 240, 240), Color.FromArgb(80, 80, 80));
            AppendLog(LogLevel.Warn, "SYS", "测试已被操作员中止");
        }
        catch (Exception ex)
        {
            SetBanner($"ERROR   {ex.Message}", Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            AppendLog(LogLevel.Error, "SYS", $"运行异常：{ex}");
            if (_guiRun)
            {
                ExitCode = 1;
                EtestOutput.Emit(false, $"运行异常：{ex.Message}");
                StartAutoClose();
            }
        }
        finally
        {
            DrainLogQueue();          // 收尾：把队列里剩下的日志刷完
            _running = false;
            StyleRunButton(false);     // 变回绿「▶ 开始测试」
            ApplyLockState();
            _cts?.Dispose();
            _cts = null;
        }
    }

    private IPortDevice CreateDevice(string port) =>
        _chkSim.Checked
            ? new SimulatedPort(port, _cfg.Wiring, _cfg.Faults)
            : new Win32SerialPort(port);

    private void AddRow(string port)
    {
        var i = _grid.Rows.Add(port, "-", "-", "-", "-", "等待", "", "", "");
        _rowIndex[port] = i;
        _grid.Rows[i].DefaultCellStyle.ForeColor = Color.FromArgb(90, 90, 90);
    }

    private void UpdateRow(PortRunResult r)
    {
        if (!_rowIndex.TryGetValue(r.Port, out var i)) return;
        AddResultRow(r.Port, r.Pass, r.ErrorCode);
        var row = _grid.Rows[i];
        var steps = r.Steps;
        string Mark(string level)
        {
            var s = steps.FirstOrDefault(x => x.Level == level);
            return s is null ? "-" : s.Pass ? "OK" : "NG";
        }
        row.Cells["l1"].Value = Mark("L1");
        row.Cells["l2"].Value = Mark("L2");
        row.Cells["l3"].Value = Mark("L3");
        row.Cells["l4"].Value = Mark("L4");
        row.Cells["result"].Value = r.Pass ? "PASS" : "FAIL";
        row.Cells["ms"].Value = r.ElapsedMs.ToString("F0");
        row.Cells["code"].Value = r.ErrorCode ?? "";
        row.Cells["detail"].Value = r.Pass
            ? (r.PassedAfterRetry ? $"重试 {r.Attempts - 1} 次后通过" : "首次通过")
            : r.ErrorDetail ?? "";
        row.DefaultCellStyle.ForeColor = r.Pass ? Color.FromArgb(14, 107, 14) : Color.FromArgb(164, 38, 44);
        row.DefaultCellStyle.BackColor = r.Pass ? Color.FromArgb(240, 250, 240) : Color.FromArgb(253, 235, 237);
        _visual.SetResult(r.Port, r.Pass, r.ErrorCode, r.PassedAfterRetry);
        if (_counted.Add(r.Port))
        {
            _statSumMs += r.ElapsedMs;
            if (r.Pass)
            {
                _statPassed++;
                if (!r.PassedAfterRetry) _statFirstPass++;
            }
            else _statFailed++;
            _stats.SetData(_counted.Count, _statPassed, _statFailed, _statFirstPass,
                _counted.Count > 0 ? _statSumMs / _counted.Count : 0);
        }
        var done = _rowIndex.Values.Count(v => _grid.Rows[v].Cells["result"].Value is "PASS" or "FAIL");
        _progress.Value = Math.Min(100, done * 100 / Math.Max(1, _rowIndex.Count));
    }

    private void UpdateRowDone(IEnumerable<PortRunResult> results)
    {
        foreach (var r in results) UpdateRow(r);
    }

    // ----------------------------------------------------- 治具自检（金样回环）

    private async void OnFixtureCheck(object? sender, EventArgs e)
    {
        if (_running) return;

        var fileName = _cfg.IsPairMode ? "fixture-pair.json" : "fixture-rs232.json";
        var path = Path.Combine(_configDir, fileName);
        if (!File.Exists(path)) path = Path.Combine(_configDir, "selftest", fileName);
        if (!File.Exists(path))
        {
            MessageBox.Show(this, $"缺少治具自检配置：{fileName}", "治具自检", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        TestConfig fcfg;
        try
        {
            fcfg = TestConfig.LoadAny(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"治具自检配置载入失败：{ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _running = true;
        _btnRun.Enabled = false;
        _btnFixture.Enabled = false;
        SetBanner("治具自检中…（金样回环，勿插产品）", Color.FromArgb(255, 244, 206), Color.FromArgb(92, 68, 0));
        AppendLog(LogLevel.Info, "FIXTURE", $"开始治具自检：{fcfg.Model}");

        var dir = Path.Combine(AppContext.BaseDirectory, "logs", "fixture");
        // 配置里写了 simulated:true 也要生效（没有实机时做治具自检演示）
        var simulated = _chkSim.Checked || fcfg.Simulated;
        if (fcfg.Simulated && !_chkSim.Checked)
            AppendLog(LogLevel.Info, "FIXTURE", "配置指定 simulated=true，本次治具自检走仿真端口");

        try
        {
            using var fileSink = new FileLogSink(dir, "FIXTURE-" + DateTime.Now.ToString("HHmmss"));
            var sink = new MultiSink(this, fileSink);
            BoardRunResult board;

            if (fcfg.IsPairMode)
            {
                var runner = new PairBoardRunner(fcfg, sink, this);
                board = await runner.RunAsync("FIXTURE", fcfg.Pairs,
                    p => DeviceFactory.CreatePair(p, fcfg, simulated));
            }
            else
            {
                var runner = new BoardRunner(fcfg, sink, this);
                board = await runner.RunAsync("FIXTURE", fcfg.Ports,
                    p => DeviceFactory.CreateSingle(p, fcfg, simulated));
            }

            var hours = Math.Max(1, fcfg.FixtureValidHours);
            if (board.Pass)
            {
                _fixtureState = FixtureGate.MarkPass(fcfg.Model, $"全部通过，{board.ElapsedMs:F0} ms", hours);
                SetBanner($"治具自检 PASS   {board.Ports.Count} 项通过   {board.ElapsedMs:F0} ms   {hours} 小时内有效",
                    Color.FromArgb(223, 246, 221), Color.FromArgb(14, 107, 14));
                AppendLog(LogLevel.Ok, "FIXTURE", "治具自检通过，可以开始测产品");
            }
            else
            {
                var f = board.FirstFailure!;
                _fixtureState = FixtureGate.MarkFail(fcfg.Model, $"{f.Port} {f.ErrorCode}: {f.ErrorDetail}", hours);
                SetBanner($"治具自检 FAIL   {f.Port} {f.ErrorCode} —— 先修治具/端口，不要测产品",
                    Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
                AppendLog(LogLevel.Error, "FIXTURE", $"自检失败：{f.Port} {f.ErrorCode} {f.ErrorDetail}");
                AppendLog(LogLevel.Warn, "FIXTURE", "排查顺序：回环头/治具接线 → 串口是否被占用 → 换一个口交叉验证");
            }
        }
        catch (Exception ex)
        {
            SetBanner($"治具自检异常：{ex.Message}", Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            AppendLog(LogLevel.Error, "FIXTURE", $"自检异常：{ex.Message}");
        }
        finally
        {
            DrainLogQueue();          // 收尾：把队列里剩下的日志刷完
            _running = false;
            _btnRun.Enabled = true;
            _btnFixture.Enabled = true;
            UpdateFixtureLabel();
        }
    }

    private void UpdateFixtureLabel()
    {
        _lblFixture.Text = _fixtureState.Summary();
        _lblFixture.ForeColor = _fixtureState.IsValid()
            ? Color.FromArgb(26, 127, 55)
            : Color.FromArgb(176, 126, 0);
    }
    private void ShowBoardResult(BoardRunResult board)
    {
        _visual.SetHint(board.Pass
            ? $"{board.Ports.Count} 项全部通过  ·  {board.ElapsedMs:F0} ms"
            : $"失败 {board.FirstFailure?.Port} {board.FirstFailure?.ErrorCode}");

        if (board.Pass)
        {
            SetBanner($"PASS   {board.Ports.Count} 项全部通过   用时 {board.ElapsedMs:F0} ms",
                Color.FromArgb(223, 246, 221), Color.FromArgb(14, 107, 14));
            _lblStatus.Text = "PASS";
        }
        else
        {
            var f0 = board.FirstFailure!;
            SetBanner($"FAIL   {f0.Port} 失败：{f0.ErrorCode}  {f0.ErrorDetail}",
                Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            _lblStatus.Text = "FAIL";

            // 把「下一步该查什么」直接写进日志，操作员不用猜
            if (!string.IsNullOrEmpty(f0.ErrorCode))
            {
                AppendLog(LogLevel.Warn, "HINT", $"排查建议（{f0.ErrorCode}）：{ErrorCodes.Hint(f0.ErrorCode!)}");
                _lblCurrent.Text = $"已失败：{f0.ErrorCode} —— 排查建议见日志 HINT 行";
                _lblCurrent.ForeColor = Color.FromArgb(176, 111, 0);
            }
        }

        _lblCurrent.Text = board.Pass ? "已完成：全部通过" : "已完成：有失败项";
        _lblCurrent.ForeColor = board.Pass ? Color.FromArgb(26, 127, 55) : Color.FromArgb(207, 34, 46);

        // CLI 驱动 GUI：结果出来后输出 R<json>R，再倒计时关闭窗口
        if (_guiRun)
        {
            var content = board.Pass
                ? "PASS"
                : $"FAIL: {board.FirstFailure!.Port} {board.FirstFailure.ErrorCode} {Trim(board.FirstFailure.ErrorDetail, 60)}";
            ExitCode = board.Pass ? 0 : 1;
            EtestOutput.Emit(board.Pass, content);
            EtestOutput.WriteFile(_cfg.Etest.ResultFile, "PLATFORM",
                _cliStation ?? _cfg.Station, _cfg.Model, _cfg.Mode, board.Pass, content);
            StartAutoClose();
        }
    }

    private void SetBanner(string text, Color bg, Color fg)
    {
        _banner.BackColor = bg;
        _bannerText.Text = text;
        _bannerText.ForeColor = fg;
    }

    // ------------------------------------------------------------- 环境自检 / 日志

    private void RunEnvironmentCheck()
    {
        var items = EnvironmentCheck.Run();
        foreach (var it in items)
        {
            var level = it.Ok ? LogLevel.Ok : it.Blocking ? LogLevel.Error : LogLevel.Warn;
            AppendLog(level, "ENV", $"{it.Name}：{it.Detail}");
        }
        if (items.Any(i => !i.Ok && i.Blocking))
        {
            SetBanner("环境自检未通过，禁止开始测试", Color.FromArgb(253, 231, 233), Color.FromArgb(164, 38, 44));
            _envOk = false;
            _btnRun.Enabled = false;
        }
    }

    // ----------------------------------------------------- ITestObserver（实时视图）
    public void OnOutputs(string key, bool dtr, bool rts) => Ui(() =>
    {
        MarkCurrent(key);
        _visual.SetOutputs(key, dtr, rts);
        if (string.IsNullOrEmpty(_db9Port)) SetDb9Port(key);
        if (key == _db9Port)
        {
            if (dtr != _lastDtr) { _db9.MarkFlow("dtr"); _lastDtr = dtr; }
            if (rts != _lastRts) { _db9.MarkFlow("rts"); _lastRts = rts; }
        }
        if (key == _db9Port) _db9.SetOutputs(dtr, rts);
    });

    public void OnPins(string key, PinState pins) => Ui(() =>
    {
        MarkCurrent(key);
        _visual.SetPins(key, pins);
        if (string.IsNullOrEmpty(_db9Port)) SetDb9Port(key);
        if (key == _db9Port) _db9.SetPins(pins);
    });

    public void OnData(string key, bool tx, int bytes) => Ui(() =>
    {
        MarkCurrent(key);
        _visual.MarkData(key, tx, bytes);
        if (string.IsNullOrEmpty(_db9Port)) SetDb9Port(key);
        if (key == _db9Port) _db9.MarkFlow("txd");
        if (key == _db9Port) { if (tx) _db9.MarkTx(bytes); else _db9.MarkRx(bytes); }
    });

    public void OnLevel(string key, string level) => Ui(() =>
    {
        _visual.SetLevel(key, level);
        if (string.IsNullOrEmpty(_db9Port)) _db9.SetLevel(level);
    });

    private void SetDb9Port(string key)
    {
        _db9Port = key;
        _db9.SetPort(key);
    }

    /// <summary>按当前配置重画拓扑（打开程序、切换机型/模式、保存配置表时调用）。</summary>
    private void RefreshTopologyPreview()
    {
        if (_cfg is null) return;
        var preview = new List<(string key, string a, string b, bool pair)>();
        var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in _cfg.Pairs)
        {
            preview.Add((p.Label, p.A, p.B, true));
            paired.Add(p.A); paired.Add(p.B);
        }
        foreach (var p in _cfg.Ports)
            if (!paired.Contains(p)) preview.Add((p, p, "", false));

        _visual.Reset($"{_cfg.Mode} · {preview.Count} 项", preview);
        _visual.SetHint(_cfg.Pairs.Count > 0 && paired.Count < _cfg.Ports.Count
            ? $"待测 {preview.Count} 项（{_cfg.Pairs.Count} 组成对 + {_cfg.Ports.Count - paired.Count} 个单口）"
            : $"待测 {preview.Count} 项  ·  点『开始测试』");
    }

    private void SetSimSilently(bool on)
    {
        _simGuard = true;
        _chkSim.Checked = on;
        _simGuard = false;
    }

    /// <summary>作业员不能改配置：打开配置表/存模版前必须输管理员密码。</summary>
    private bool AskAdmin()
    {
        if (_adminUnlocked) return true;      // 本次已解锁，后续不再问

        var expected = string.IsNullOrWhiteSpace(_cfg.AdminPassword) ? "admin" : _cfg.AdminPassword;
        using var prompt = new PromptForm("需要管理员密码", "修改配置需要管理员密码：", "", password: true);
        if (prompt.ShowDialog(this) != DialogResult.OK) return false;
        if (prompt.Value == expected)
        {
            _adminUnlocked = true;
            AppendLog(LogLevel.Info, "CFG", "管理员密码验证通过，本次运行已解锁（退出程序后失效）");
            return true;
        }
        AppendLog(LogLevel.Warn, "CFG", "管理员密码错误，拒绝修改配置");
        MessageBox.Show(this, "密码错误，无法修改配置。", "权限", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    /// <summary>开始/停止合一按钮的两种外观。</summary>
    private void StyleRunButton(bool running)
    {
        if (running)
        {
            _btnRun.Text = "■ 停止测试";
            _btnRun.BackColor = Color.FromArgb(207, 34, 46);      // 红
            _btnRun.ForeColor = Color.White;
            _btnRun.FlatAppearance.BorderColor = Color.FromArgb(164, 38, 44);
            _btnRun.FlatAppearance.MouseOverBackColor = Color.FromArgb(180, 24, 36);
        }
        else
        {
            _btnRun.Text = "▶ 开始测试";
            _btnRun.BackColor = Color.FromArgb(26, 127, 55);      // 绿
            _btnRun.ForeColor = Color.White;
            _btnRun.FlatAppearance.BorderColor = Color.FromArgb(16, 100, 42);
            _btnRun.FlatAppearance.MouseOverBackColor = Color.FromArgb(20, 110, 47);
        }
        _btnRun.FlatStyle = FlatStyle.Flat;
        _btnRun.FlatAppearance.BorderSize = 1;
        _btnRun.UseVisualStyleBackColor = false;
        _btnRun.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
        // 运行中保持可点（用来停止）；空闲时看环境自检是否放行
        _btnRun.Enabled = running || _envOk;
    }

    /// <summary>锁定界面：锁上后模版、配置表、治具自检都不可动，只能开始/停止。</summary>
    private void ToggleLock()
    {
        if (!_uiLocked)
        {
            _uiLocked = true;
            ApplyLockState();
            _btnLock.Text = "● 解锁界面";
            AppendLog(LogLevel.Warn, "UI", "界面已锁定：作业员只能开始/停止，不能切换模版或改配置");
            return;
        }

        // 解锁要密码
        var expected = string.IsNullOrWhiteSpace(_cfg.AdminPassword) ? "admin" : _cfg.AdminPassword;
        using var prompt = new PromptForm("解锁界面", "输入管理员密码：", "", password: true);
        if (prompt.ShowDialog(this) != DialogResult.OK || prompt.Value != expected)
        {
            AppendLog(LogLevel.Warn, "UI", "解锁失败：密码错误");
            return;
        }
        _uiLocked = false;
        ApplyLockState();
        _btnLock.Text = "○ 锁定界面";
        AppendLog(LogLevel.Ok, "UI", "界面已解锁：可以切换模版与修改配置");
    }

    /// <summary>按 _uiLocked / _running 刷新各控件的可用性。</summary>
    private void ApplyLockState()
    {
        var frozen = _uiLocked || _running;
        _cbModel.Enabled = !frozen;
        _btnCfgTable.Enabled = !frozen;
        _btnFixture.Enabled = !frozen;
        _btnRefresh.Enabled = !_uiLocked;
        _btnLock.Enabled = !_running;
        _btnLock.Text = _uiLocked ? "● 解锁界面" : "○ 锁定界面";
        _btnLock.ForeColor = _uiLocked ? Color.FromArgb(207, 34, 46) : Color.FromArgb(110, 119, 129);

        // 锁定时把模版下拉也变灰，视觉上明确"不能切"
        _cbModel.BackColor = frozen ? Color.FromArgb(240, 240, 240) : Color.White;
        _cbModel.ForeColor = frozen ? Color.FromArgb(120, 120, 120) : Color.FromArgb(31, 35, 40);
    }

    public void OnDirection(string key, string from, string to, bool? ok) => Ui(() =>
    {
        MarkCurrent(key);
        _visual.SetDirection(key, from, to, ok);
        if (key == _db9Port && _pairByLabel.TryGetValue(key, out var pp))
            _db9.MarkFlow(from == pp.A ? "fwd" : "rev");
    });

    private string _lastCurrent = "";

    /// <summary>把"当前正在测哪个端口"显式展示出来，并把它置为测试中（蓝色）。</summary>
    private void MarkCurrent(string key)
    {
        _visual.MarkTesting(key);
        if (key == _lastCurrent) return;
        _lastCurrent = key;
        _lblCurrent.Text = $"正在测：{key}   {DateTime.Now:HH:mm:ss.fff}";
        _lblCurrent.ForeColor = Color.FromArgb(9, 105, 218);
    }

    private void Ui(Action action)
    {
        if (!IsHandleCreated || IsDisposed) return;
        try { BeginInvoke(action); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
    }

    public void Write(LogLevel level, string port, string message)
    {
        if (IsDisposed) return;
        // 只入队，绝不碰 UI：调用方可能是引擎线程，每帧由定时器统一排空
        if (_logQueue.Count < 20000) _logQueue.Enqueue((level, port, message));
    }

    /// <summary>把队列里的日志一次性刷进 RichTextBox（每帧最多一批）。</summary>
    private void DrainLogQueue()
    {
        if (_log.IsDisposed || _logQueue.IsEmpty) return;

        var max = 400;   // 单帧上限，防止一次卡太久
        while (max-- > 0 && _logQueue.TryDequeue(out var e))
            AppendLogCore(e.level, e.port, e.msg);
    }

    private void AppendLog(LogLevel level, string port, string message) => AppendLogCore(level, port, message);

    private void AppendLogCore(LogLevel level, string port, string message)
    {
        if (_log.IsDisposed) return;
        var color = level switch
        {
            LogLevel.Ok => COk,
            LogLevel.Warn => CWarn,
            LogLevel.Error => CErr,
            _ => CInfo
        };
        // 一行只做 2 次 AppendText（原来 4 次），滚动交给定时器节流
        if (_log.Lines.Length > 6000)
        {
            // 太长会越来越慢：一次性砍掉前半
            var keep = string.Join(Environment.NewLine, _log.Lines, _log.Lines.Length - 3000, 3000);
            _log.Text = "…（较早日志已省略）" + Environment.NewLine + keep;
        }
        _log.SelectionStart = _log.TextLength;
        _log.SelectionLength = 0;
        _log.SelectionColor = CDim;
        _log.AppendText($"{DateTime.Now:HH:mm:ss.fff} {level.ToString().ToUpperInvariant(),-5} {port,-6} ");
        _log.SelectionColor = color;
        _log.AppendText(message + Environment.NewLine);
        _logScrollPending = true;
    }
}
