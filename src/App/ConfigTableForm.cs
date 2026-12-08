using System.Drawing;
using System.Text;
using System.Windows.Forms;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 配置表（三个页签，全部参数都能在界面里配，不用手写 JSON）：
///   ① 端口与连接 —— 工站、波特率、测试端口/模式/对端口
///   ② 测试参数   —— 数据、采样、激励源、RS485 深检、压力时长
///   ③ 平台接入   —— 超时、倒计时、结果/日志文件、治具门禁
/// 保存后写回 comtest.json，主界面立即生效。
/// </summary>
internal sealed class ConfigTableForm : Form
{
    private readonly DataGridView _grid = new();
    private readonly string _path;
    /// <summary>对端口下拉里代表"单口回环"的可见占位符（用户不用理解"留空"）。</summary>
    private const string PeerNone = "（单口回环）";

    private readonly List<PlatformPorts.PortInfo> _ports;

    // ① 基本
    private readonly TextBox _txtModel = new() { Width = 200 };
    private readonly TextBox _txtStation = new() { Width = 120 };
    private readonly ComboBox _cbBaud = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 90 };

    // ② 测试参数
    private readonly NumericUpDown _numReadTimeout = new() { Minimum = 50, Maximum = 5000, Value = 500, Width = 80, Increment = 50 };
    private readonly NumericUpDown _numRetry = new() { Minimum = 0, Maximum = 5, Value = 1, Width = 60 };
    private readonly TextBox _txtPayload = new() { Width = 140, Text = "COMTEST!" };
    private readonly NumericUpDown _numSettle = new() { Minimum = 0, Maximum = 500, Value = 12, Width = 70 };
    private readonly NumericUpDown _numSamples = new() { Minimum = 1, Maximum = 20, Value = 3, Width = 60 };
    private readonly NumericUpDown _numGap = new() { Minimum = 0, Maximum = 200, Value = 4, Width = 60 };
    private readonly ComboBox _cbDcd = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _cbDsr = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _cbCts = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _cbRi = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly CheckBox _chkRtsDe = new() { Text = "RTS 控制收发方向（DE）", AutoSize = true };
    private readonly CheckBox _chkDeep = new() { Text = "启用 RS485 深检（极性/浮空/轮转/长帧）", AutoSize = true, Checked = true };
    private readonly NumericUpDown _numRounds = new() { Minimum = 1, Maximum = 500, Value = 20, Width = 70 };
    private readonly NumericUpDown _numIdle = new() { Minimum = 0, Maximum = 2000, Value = 120, Width = 70, Increment = 20 };
    private readonly NumericUpDown _numFrame = new() { Minimum = 8, Maximum = 4096, Value = 256, Width = 80, Increment = 64 };
    private readonly NumericUpDown _numFailRate = new() { Minimum = 0, Maximum = 100, Value = 10, Width = 70, DecimalPlaces = 1 };
    private readonly NumericUpDown _numStress = new() { Minimum = 0, Maximum = 3600, Value = 0, Width = 80, Increment = 5 };

    // ③ 平台接入
    private readonly NumericUpDown _numRoundTimeout = new() { Minimum = 5, Maximum = 3600, Value = 120, Width = 80 };
    private readonly NumericUpDown _numClose = new() { Minimum = 0, Maximum = 60, Value = 3, Width = 70 };
    private readonly TextBox _txtResultFile = new() { Width = 160, Text = "result.txt" };
    private readonly TextBox _txtLogFile = new() { Width = 180, Text = "logs/etest-run.log" };
    private readonly CheckBox _chkMatchPorts = new() { Text = "按设备身份自动匹配端口", AutoSize = true };
    private readonly TextBox _txtAdminPwd = new() { Width = 140, UseSystemPasswordChar = true };
    private readonly CheckBox _chkRequireFixture = new() { Text = "测产品前必须做治具自检", AutoSize = true };
    private readonly NumericUpDown _numFixtureHours = new() { Minimum = 1, Maximum = 48, Value = 8, Width = 60 };

    /// <param name="configDir">config 目录。</param>
    /// <param name="editPath">
    /// 要编辑的模版文件；传 null 时编辑 comtest.json。
    /// 必须跟随主界面当前选中的模版，否则改了压力测试却存进 comtest.json。
    /// </param>
    public ConfigTableForm(string configDir, string? editPath = null)
    {
        var fallback = Path.Combine(configDir, "comtest.json");
        _path = !string.IsNullOrWhiteSpace(editPath) && File.Exists(editPath) ? editPath! : fallback;
        _ports = PlatformPorts.Discover().ToList();

        // 标题里写明在改哪个文件，避免改错地方
        Text = $"配置表 · {Path.GetFileName(_path)}";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 540);
        MinimumSize = new Size(640, 440);
        Font = new Font("Microsoft YaHei UI", 9f);

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
        tabs.TabPages.Add(BuildPortsTab());
        tabs.TabPages.Add(BuildParamsTab());
        tabs.TabPages.Add(BuildEtestTab());

        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            Padding = new Padding(10, 8, 10, 8)
        };
        var btnSave = new Button { Text = "保存并应用", AutoSize = true, MinimumSize = new Size(112, 32) };
        var btnSaveAs = new Button { Text = "💾 存为模版", AutoSize = true, MinimumSize = new Size(104, 32) };
        var btnReload = new Button { Text = "⟳ 重载", AutoSize = true, MinimumSize = new Size(84, 32) };
        var btnCancel = new Button { Text = "取消", AutoSize = true, MinimumSize = new Size(76, 32) };

        btnSave.Click += (_, _) => { if (Save()) { DialogResult = DialogResult.OK; Close(); } };
        btnSaveAs.Click += (_, _) => SaveAsTemplate();
        btnReload.Click += (_, _) =>
        {
            var ans = MessageBox.Show(this, "放弃当前未保存的修改，从磁盘重新读取？", "重载",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (ans != DialogResult.OK) return;
            Load_(_path);
            MessageBox.Show(this, $"已重新读取：\r\n{_path}", "重载", MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

        bar.Controls.Add(btnSave);
        bar.Controls.Add(btnSaveAs);
        bar.Controls.Add(btnReload);
        bar.Controls.Add(btnCancel);

        Controls.Add(tabs);
        Controls.Add(bar);

        Load_(_path);
    }

    // ------------------------------------------------------------ 页签 ①

    private TabPage BuildPortsTab()
    {
        var page = new TabPage("① 端口与连接") { Padding = new Padding(8) };

        var head = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 64, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        head.Controls.Add(new Label { Text = "模版名", AutoSize = true, Margin = new Padding(0, 8, 6, 0) });
        head.Controls.Add(_txtModel);
        head.Controls.Add(new Label { Text = "工站", AutoSize = true, Margin = new Padding(16, 8, 6, 0) });
        head.Controls.Add(_txtStation);
        head.Controls.Add(new Label { Text = "波特率", AutoSize = true, Margin = new Padding(12, 8, 6, 0) });
        _cbBaud.Items.AddRange(new object[] { "9600", "19200", "38400", "57600", "115200" });
        _cbBaud.SelectedIndex = 4;
        head.Controls.Add(_cbBaud);

        BuildGrid();

        var tip = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            Padding = new Padding(0, 8, 0, 0),
            AutoSize = false,
            Text = "一行 = 一个测试项。对端口选「（单口回环）」= 单口测（232）；选另一个口 = 两口互连（485/422）。红色行 = 端口被占用。",
            ForeColor = Color.FromArgb(90, 98, 106)
        };

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 38 };
        var btnAdd = new Button { Text = "＋ 加一行", AutoSize = true, MinimumSize = new Size(96, 30) };
        var btnDel = new Button { Text = "－ 删一行", AutoSize = true, MinimumSize = new Size(96, 30) };
        btnAdd.Click += (_, _) => _grid.Rows.Add(NextFreePort(), "RS232", PeerNone);
        btnDel.Click += (_, _) =>
        {
            if (_grid.CurrentRow is not null && !_grid.CurrentRow.IsNewRow) _grid.Rows.Remove(_grid.CurrentRow);
        };
        bar.Controls.Add(btnAdd);
        bar.Controls.Add(btnDel);

        page.Controls.Add(_grid);
        page.Controls.Add(tip);
        page.Controls.Add(bar);
        page.Controls.Add(head);
        return page;
    }

    // ------------------------------------------------------------ 页签 ②

    private TabPage BuildParamsTab()
    {
        var page = new TabPage("② 测试参数") { Padding = new Padding(8), AutoScroll = true };
        var t = MakeTable();

        AddRow(t, "读超时 (ms)", _numReadTimeout);
        AddRow(t, "失败重试次数", _numRetry);
        AddRow(t, "测试数据", _txtPayload);

        AddRow(t, "引脚稳定 (ms)", _numSettle);
        AddRow(t, "采样次数", _numSamples);
        AddRow(t, "采样间隔 (ms)", _numGap);

        _cbDcd.Items.AddRange(SourceItems()); _cbDcd.SelectedIndex = 0;
        _cbDsr.Items.AddRange(SourceItems()); _cbDsr.SelectedIndex = 0;
        _cbCts.Items.AddRange(SourceItems()); _cbCts.SelectedIndex = 2;
        _cbRi.Items.AddRange(SourceItems()); _cbRi.SelectedIndex = 5;
        AddRow(t, "DCD 由谁驱动", _cbDcd);
        AddRow(t, "DSR 由谁驱动", _cbDsr);
        AddRow(t, "CTS 由谁驱动", _cbCts);
        AddRow(t, "RI 由谁驱动", _cbRi);

        AddRow(t, "方向控制", _chkRtsDe);
        AddRow(t, "RS485 深检", _chkDeep);
        AddRow(t, "轮转次数", _numRounds);
        AddRow(t, "静默检测 (ms)", _numIdle);
        AddRow(t, "长帧字节数", _numFrame);
        AddRow(t, "允许失败率 (%)", _numFailRate);
        AddRow(t, "压力测试 (秒，0=不压)", _numStress);

        page.Controls.Add(t);
        return page;
    }

    private static string[] SourceItems() => new[]
    {
        "dtr", "inv-dtr", "rts", "inv-rts", "dtr-and-rts", "const0", "const1"
    };

    // ------------------------------------------------------------ 页签 ③

    private TabPage BuildEtestTab()
    {
        var page = new TabPage("③ 平台接入") { Padding = new Padding(8), AutoScroll = true };
        var t = MakeTable();

        AddRow(t, "整轮超时 (秒)", _numRoundTimeout);
        AddRow(t, "结束后倒计时 (秒)", _numClose);
        AddRow(t, "结果文件", _txtResultFile);
        AddRow(t, "日志文件", _txtLogFile);
        AddRow(t, "端口匹配", _chkMatchPorts);
        AddRow(t, "治具门禁", _chkRequireFixture);
        AddRow(t, "自检有效期 (小时)", _numFixtureHours);
        AddRow(t, "管理员密码", _txtAdminPwd);

        page.Controls.Add(t);
        return page;
    }

    // ------------------------------------------------------------ 工具

    private static TableLayoutPanel MakeTable()
    {
        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            Padding = new Padding(4)
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return t;
    }

    private static void AddRow(TableLayoutPanel t, string label, Control c)
    {
        t.RowCount += 1;
        var row = t.RowCount - 1;
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        var lbl = new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 6, 0) };
        c.Margin = new Padding(0, 4, 0, 4);
        t.Controls.Add(lbl, 0, row);
        t.Controls.Add(c, 1, row);
    }

    private List<string> PortNames()
    {
        var list = _ports.Where(p => p.Exists).Select(p => p.Name).ToList();
        if (list.Count == 0)
            for (var i = 1; i <= 16; i++) list.Add($"COM{i}");
        return list;
    }

    private string NextFreePort()
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DataGridViewRow r in _grid.Rows)
            if (r.Cells["port"].Value is string s) used.Add(s);
        return PortNames().FirstOrDefault(p => !used.Contains(p)) ?? "COM1";
    }

    private void BuildGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = false;
        _grid.ColumnHeadersHeight = 32;
        _grid.RowTemplate.Height = 30;
        _grid.BackgroundColor = Color.White;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.EditMode = DataGridViewEditMode.EditOnEnter;

        var portCol = new DataGridViewComboBoxColumn { Name = "port", HeaderText = "测试端口", FillWeight = 24, FlatStyle = FlatStyle.Flat };
        var peerCol = new DataGridViewComboBoxColumn { Name = "peer", HeaderText = "对端口", FillWeight = 32, FlatStyle = FlatStyle.Flat };
        foreach (var p in PortNames()) { portCol.Items.Add(p); peerCol.Items.Add(p); }
        peerCol.Items.Insert(0, PeerNone);   // 首项：单口回环（可见文字，不是空白）

        _grid.Columns.Add(portCol);
        _grid.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "mode", HeaderText = "接口模式", FillWeight = 20, FlatStyle = FlatStyle.Flat,
            Items = { "RS232", "RS485", "RS422" }
        });
        _grid.Columns.Add(peerCol);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "how", HeaderText = "测法", FillWeight = 16, ReadOnly = true });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "state", HeaderText = "占用", FillWeight = 12, ReadOnly = true });

        // 对端口不能选自己：选了也按单口回环处理，界面上直接清空更直观
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 &&
                _grid.Columns[e.ColumnIndex].Name == "peer")
            {
                var row = _grid.Rows[e.RowIndex];
                var p = row.Cells["port"].Value as string ?? "";
                var peer = row.Cells["peer"].Value as string ?? "";
                if (peer.Length > 0 && peer.Equals(p, StringComparison.OrdinalIgnoreCase))
                {
                    row.Cells["peer"].Value = PeerNone;
                    MessageBox.Show(this,
                        $"「对端口」不能选自己（{p}）。\r\n\r\n要测单口回环，选「{PeerNone}」即可。",
                        "配置表", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            RefreshStates();
        };
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
    }

    private void RefreshStates()
    {
        foreach (DataGridViewRow r in _grid.Rows)
        {
            if (r.IsNewRow) continue;
            var name = r.Cells["port"].Value as string ?? "";
            var info = _ports.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            var cell = r.Cells["state"];
            var busy = info?.Busy == true;
            var exists = info?.Exists ?? true;
            cell.Value = busy ? "占用" : exists ? "空闲" : "无此口";
            cell.Style.ForeColor = busy ? Color.White : exists ? Color.FromArgb(26, 127, 55) : Color.FromArgb(207, 34, 46);
            cell.Style.BackColor = busy ? Color.FromArgb(207, 34, 46) : Color.White;
            cell.Style.Font = new Font("Microsoft YaHei UI", 8.5f, busy ? FontStyle.Bold : FontStyle.Regular);

            // 「测法」列：一眼看出这一行是单口还是成对
            var peer = r.Cells["peer"].Value as string ?? PeerNone;
            var isPair = peer.Length > 0 && peer != PeerNone &&
                         !peer.Equals(name, StringComparison.OrdinalIgnoreCase);
            var howCell = r.Cells["how"];
            howCell.Value = isPair ? "串口对" : "单口回环";
            howCell.Style.ForeColor = isPair ? Color.FromArgb(9, 105, 218) : Color.FromArgb(110, 119, 129);
        }
    }

    /// <summary>当前正在编辑的配置文件全路径（命令行校验用）。</summary>
    public string EditingFile => _path;

    /// <summary>表格里有效的测试项行数（命令行校验用）。</summary>
    public int RowCount => CollectRows().Count;

    // ------------------------------------------------------------ 读写

    private void Load_(string path)
    {
        try
        {
            if (!File.Exists(path)) { LoadDefaults(); return; }
            var cfg = TestConfig.LoadAny(path);

            _txtModel.Text = cfg.Model;
            _txtStation.Text = cfg.Station;
            var baud = cfg.Baud.ToString();
            if (_cbBaud.Items.Contains(baud)) _cbBaud.SelectedItem = baud;
            _numReadTimeout.Value = Num.Clamp(cfg.ReadTimeoutMs, 50, 5000);
            _numRetry.Value = Num.Clamp(cfg.Retry, 0, 5);
            _txtPayload.Text = cfg.Payload;
            _numSettle.Value = Num.Clamp(cfg.Table?.SettleMs ?? 12, 0, 500);
            _numSamples.Value = Num.Clamp(cfg.Table?.Samples ?? 3, 1, 20);
            _numGap.Value = Num.Clamp(cfg.Table?.SampleGapMs ?? 4, 0, 200);

            SelectText(_cbDcd, cfg.Wiring.DcdSource);
            SelectText(_cbDsr, cfg.Wiring.DsrSource);
            SelectText(_cbCts, cfg.Wiring.CtsSource);
            SelectText(_cbRi, cfg.Wiring.RiSource);

            _chkRtsDe.Checked = cfg.RtsDirectionControl;
            _chkDeep.Checked = cfg.Rs485DeepCheck;
            _numRounds.Value = Num.Clamp(cfg.Rs485PingPongRounds, 1, 500);
            _numIdle.Value = Num.Clamp(cfg.Rs485IdleMs, 0, 2000);
            _numFrame.Value = Num.Clamp(cfg.Rs485FrameBytes, 8, 4096);
            var failPct = cfg.Rs485PingPongMaxFailRate * 100;
            if (failPct < 0) failPct = 0;
            if (failPct > 100) failPct = 100;
            _numFailRate.Value = (decimal)failPct;
            _numStress.Value = Num.Clamp(cfg.StressMs / 1000, 0, 3600);

            _numRoundTimeout.Value = Num.Clamp(cfg.Etest.TimeoutSeconds, 5, 3600);
            _numClose.Value = Num.Clamp(cfg.Etest.CloseCountdownSeconds, 0, 60);
            _txtResultFile.Text = cfg.Etest.ResultFile ?? "";
            _txtLogFile.Text = cfg.Etest.LogFile ?? "";
            _chkMatchPorts.Checked = cfg.Etest.MatchPorts;
            _chkRequireFixture.Checked = cfg.RequireFixtureCheck;
            _numFixtureHours.Value = Num.Clamp(cfg.FixtureValidHours, 1, 48);
            _txtAdminPwd.Text = cfg.AdminPassword;

            var paired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in cfg.Pairs)
            {
                _grid.Rows.Add(p.A, cfg.Mode, p.B);
                paired.Add(p.A); paired.Add(p.B);
            }
            foreach (var p in cfg.Ports)
                if (!paired.Contains(p)) _grid.Rows.Add(p, "RS232", PeerNone);
        }
        catch
        {
            LoadDefaults();
        }

        if (_grid.Rows.Count == 0) LoadDefaults();
        RefreshStates();
    }

    private void LoadDefaults()
    {
        _txtModel.Text = "自定义 · 3 项";
        _txtStation.Text = "STATION-01";
        _grid.Rows.Add("COM1", "RS485", "COM2");
        _grid.Rows.Add("COM3", "RS485", "COM4");
        _grid.Rows.Add("COM5", "RS232", "");
    }

    private static void SelectText(ComboBox cb, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var i = cb.Items.IndexOf(value);
        if (i >= 0) cb.SelectedIndex = i;
    }

    /// <summary>把当前表格内容另存成 config\\&lt;名称&gt;.json，不动 comtest.json。</summary>
    private void SaveAsTemplate()
    {
        var rows = CollectRows();
        if (rows.Count == 0)
        {
            MessageBox.Show(this, "表格是空的，没有可保存的内容。", "存为模版", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var prompt = new PromptForm("存为模版", "模版名称（存成 config\\<名称>.json）：", "我的模版");
        if (prompt.ShowDialog(this) != DialogResult.OK || prompt.Value.Trim().Length == 0) return;

        var name = string.Join("_", prompt.Value.Trim().Split(Path.GetInvalidFileNameChars()));
        var target = Path.Combine(Path.GetDirectoryName(_path)!, name + ".json");

        var model = _txtModel.Text.Trim();
        if (model.Length == 0) model = name;
        var json = BuildJson(rows, model);
        try
        {
            File.WriteAllText(target, json, new UTF8Encoding(false));
            MessageBox.Show(this, $"已存为模版：\r\n{target}\r\n\r\n回到主界面点『⟳ 重载』即可看到它。",
                "存为模版", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"保存模版失败：{ex.Message}", "存为模版", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>把表格里的有效行收集起来。</summary>
    private List<(string port, string mode, string peer)> CollectRows()
    {
        var rows = new List<(string port, string mode, string peer)>();
        foreach (DataGridViewRow r in _grid.Rows)
        {
            if (r.IsNewRow) continue;
            var port = (r.Cells["port"].Value as string ?? "").Trim();
            if (port.Length == 0) continue;
            rows.Add((port.ToUpperInvariant(),
                      (r.Cells["mode"].Value as string ?? "RS485").ToUpperInvariant(),
                      NormalizePeer(r.Cells["peer"].Value as string)));
        }
        return rows;
    }

    private bool Save()
    {
        var rows = CollectRows();

        if (rows.Count == 0)
        {
            MessageBox.Show(this, "至少要配一行测试项。", "配置表", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        var busy = rows.Select(x => x.port)
            .Where(p => _ports.Any(x => x.Name.Equals(p, StringComparison.OrdinalIgnoreCase) && x.Busy))
            .Distinct().ToList();
        if (busy.Count > 0)
        {
            var ans = MessageBox.Show(this,
                $"这些口正被占用：{string.Join("、", busy)}\n测的时候会打不开，确定保存吗？",
                "配置表", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ans != DialogResult.Yes) return false;
        }

        var sb = BuildJson(rows, _txtModel.Text);
        try
        {
            File.WriteAllText(_path, sb, new UTF8Encoding(false));
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"保存失败：{ex.Message}", "配置表", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private string BuildJson(List<(string port, string mode, string peer)> rows, string model)
    {
        var sb = new StringBuilder();
        sb.AppendLine("{");
        sb.AppendLine("  // 由界面『配置表』生成，也可以直接手改");
        sb.AppendLine($"  \"model\": \"{Esc(model)}\",");
        sb.AppendLine($"  \"station\": \"{Esc(_txtStation.Text)}\",");
        sb.AppendLine($"  \"baud\": {_cbBaud.SelectedItem},");
        sb.AppendLine($"  \"retry\": {_numRetry.Value},");
        sb.AppendLine($"  \"readTimeoutMs\": {_numReadTimeout.Value},");
        sb.AppendLine($"  \"payload\": \"{Esc(_txtPayload.Text)}\",");
        sb.AppendLine($"  \"settleMs\": {_numSettle.Value},");
        sb.AppendLine($"  \"samples\": {_numSamples.Value},");
        sb.AppendLine($"  \"sampleGapMs\": {_numGap.Value},");
        sb.AppendLine($"  \"dcdSource\": \"{_cbDcd.SelectedItem}\",");
        sb.AppendLine($"  \"dsrSource\": \"{_cbDsr.SelectedItem}\",");
        sb.AppendLine($"  \"ctsSource\": \"{_cbCts.SelectedItem}\",");
        sb.AppendLine($"  \"riSource\": \"{_cbRi.SelectedItem}\",");
        sb.AppendLine($"  \"rtsDirectionControl\": {Json(_chkRtsDe.Checked)},");
        sb.AppendLine($"  \"rs485DeepCheck\": {Json(_chkDeep.Checked)},");
        sb.AppendLine($"  \"rs485PingPongRounds\": {_numRounds.Value},");
        sb.AppendLine($"  \"rs485IdleMs\": {_numIdle.Value},");
        sb.AppendLine($"  \"rs485FrameBytes\": {_numFrame.Value},");
        sb.AppendLine($"  \"rs485MaxFailRate\": {(_numFailRate.Value / 100m).ToString(System.Globalization.CultureInfo.InvariantCulture)},");
        sb.AppendLine($"  \"stressMs\": {(int)_numStress.Value * 1000},");
        sb.AppendLine($"  \"requireFixtureCheck\": {Json(_chkRequireFixture.Checked)},");
        sb.AppendLine($"  \"fixtureValidHours\": {_numFixtureHours.Value},");
        sb.AppendLine($"  \"adminPassword\": \"{Esc(_txtAdminPwd.Text)}\",");
        sb.AppendLine("  \"etest\": {");
        sb.AppendLine($"    \"timeoutSeconds\": {_numRoundTimeout.Value},");
        sb.AppendLine($"    \"closeCountdownSeconds\": {_numClose.Value},");
        sb.AppendLine($"    \"resultFile\": \"{Esc(_txtResultFile.Text)}\",");
        sb.AppendLine($"    \"logFile\": \"{Esc(_txtLogFile.Text)}\",");
        sb.AppendLine($"    \"matchPorts\": {Json(_chkMatchPorts.Checked)}");
        sb.AppendLine("  },");
        sb.AppendLine("  \"groups\": [");
        for (var i = 0; i < rows.Count; i++)
        {
            var (port, mode, peer) = rows[i];
            var tail = peer.Length > 0 ? $", \"b\": \"{peer}\"" : "";
            sb.AppendLine($"    {{ \"type\": \"{mode}\", \"a\": \"{port}\"{tail} }}" + (i < rows.Count - 1 ? "," : ""));
        }
        sb.AppendLine("  ]");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>对端口归一：占位符或与自身相同都视为"无对端"（单口回环）。</summary>
    private static string NormalizePeer(string? peer)
    {
        var p = (peer ?? "").Trim();
        if (p.Length == 0 || p == PeerNone) return "";
        return p.ToUpperInvariant();
    }

    private static string Json(bool v) => v ? "true" : "false";

    private static string Esc(string? s) =>
        (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
}
