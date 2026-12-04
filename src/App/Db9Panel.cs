using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 右侧栏的 DB9 母头实物视图：9 个引脚按实时电平点亮。
/// 数据收发时对应引脚（TXD / RXD / DCD）保持亮 250 ms，看起来是"持续亮灯"。
/// 一切尺寸按控件像素等比计算，不依赖 DPI 设置，防止被拉伸或挤压。
/// </summary>
public sealed class Db9Panel : Control
{
    private const int HoldMs = 250;

    private string _key = "";
    private string _level = "";
    private bool _pairMode;
    private string _pa = "", _pb = "";
    private long _atTxd, _atDtr, _atRts, _atFwd, _atRev;

    private const int FlowHoldMs = 700;
    private bool _dtr;
    private bool _rts;
    private PinState _pins;
    private long _txUntil;
    private long _rxUntil;

    private static readonly Color Bg = Theme.Bg;
    private static readonly Color Shell = Color.FromArgb(226, 226, 228);
    private static readonly Color ShellEdge = Color.FromArgb(150, 152, 156);
    private static readonly Color Face = Color.FromArgb(250, 250, 251);
    private static readonly Color Ink = Theme.Text;
    private static readonly Color Muted = Color.FromArgb(120, 128, 136);
    private static readonly Color LitOut = Color.FromArgb(9, 105, 218);
    private static readonly Color LitIn = Color.FromArgb(26, 127, 55);
    private static readonly Color LitGnd = Color.FromArgb(110, 119, 129);
    private static readonly Color Off = Color.FromArgb(232, 234, 237);
    private static readonly Color OffEdge = Color.FromArgb(180, 186, 192);
    private static readonly Color Halo = Color.FromArgb(120, 255, 193, 7);

    private readonly ToolTip _tip = new() { InitialDelay = 150, ReshowDelay = 80, AutoPopDelay = 15000 };
    private readonly List<(string name, RectangleF rect)> _hits = new();
    private string _hover = "";

    /// <summary>引脚白话说明（给不懂 DCD/DSR 的人看）。</summary>
    private static readonly Dictionary<string, string> PinHelp = new()
    {
        ["DCD"] = "DCD 载波检测（输入）\n外设告诉电脑：\"我在线，信号来了\"。\n举例：Modem 拨号连通后拉高；本程序用它判断连锡。",
        ["RXD"] = "RXD 接收数据（输入）\n电脑从这里收数据。\n举例：治具把 TXD 接到它，就能收回自己发出去的字节。",
        ["TXD"] = "TXD 发送数据（输出）\n电脑从这里发数据。\n举例：发 COMTEST! 时这根线在动。",
        ["DTR"] = "DTR 数据终端就绪（输出）\n电脑告诉外设：\"我准备好了\"。\n举例：本程序拉高它，看 DSR/DCD 跟不跟随。",
        ["GND"] = "GND 信号地\n所有信号的公共参考零电位，必须共地。\n举例：不接地时电平全飘，读什么都是乱的。",
        ["DSR"] = "DSR 数据装置就绪（输入）\n外设告诉电脑：\"我也准备好了\"。\n举例：外设上电自检完成才拉高。",
        ["RTS"] = "RTS 请求发送（输出）\n电脑请求占用发送权。\n举例：RS485 里常拿它控制收发方向（DE）。",
        ["CTS"] = "CTS 清除发送（输入）\n外设回应：\"你可以发\"。\n举例：打印机缓冲没满就拉高，允许电脑继续发。",
        ["RI"] = "RI 振铃指示（输入）\n外设有事找电脑（来电/事件）。\n举例：Modem 收到振铃脉冲；不是所有 USB 转串口都能读它。"
    };

    public Db9Panel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Bg;
    }

    // ------------------------------------------------------------------ API

    public void SetPort(string key)
    {
        if (_key == key) return;
        _key = key;
        _pins = default;
        _dtr = false;
        _rts = false;
        _txUntil = 0;
        _rxUntil = 0;
        Invalidate();
    }

    public void SetOutputs(bool dtr, bool rts)
    {
        _dtr = dtr;
        _rts = rts;
        Invalidate();
    }

    public void SetLevel(string level) { _level = level; Invalidate(); }

    public void SetPairMode(bool pair, string a, string b)
    {
        _pairMode = pair;
        _pa = a;
        _pb = b;
        Invalidate();
    }

    /// <summary>标记某条数据线刚有交互（txd / dtr / rts / fwd / rev）。</summary>
    public void MarkFlow(string chan)
    {
        var now = Clock.Millis();
        switch (chan)
        {
            case "txd": _atTxd = now; break;
            case "dtr": _atDtr = now; break;
            case "rts": _atRts = now; break;
            case "fwd": _atFwd = now; break;
            case "rev": _atRev = now; break;
        }
        Invalidate();
    }

    public bool HasFlow
    {
        get
        {
            var now = Clock.Millis();
            return now - _atTxd < FlowHoldMs || now - _atDtr < FlowHoldMs || now - _atRts < FlowHoldMs
                || now - _atFwd < FlowHoldMs || now - _atRev < FlowHoldMs;
        }
    }

    public void SetPins(PinState pins)
    {
        _pins = pins;
        Invalidate();
    }

    public void MarkTx(int bytes)
    {
        if (bytes <= 0) return;
        _txUntil = Clock.Millis() + HoldMs;
        Invalidate();
    }

    public void MarkRx(int bytes)
    {
        if (bytes <= 0) return;
        _rxUntil = Clock.Millis() + HoldMs;
        Invalidate();
    }

    public bool HasActivity => Clock.Millis() < _txUntil || Clock.Millis() < _rxUntil;

    // ---------------------------------------------------------------- 绘制

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Bg);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var W = (float)Width;
        var H = (float)Height;
        if (W < 80 || H < 80) return;

        _hits.Clear();
        var now = Clock.Millis();
        var txOn = now < _txUntil;
        var rxOn = now < _rxUntil;
        var busy = txOn || rxOn;

        using (var f = new Font("Microsoft YaHei UI", Math.Max(9f, W * 0.040f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Ink))
        {
            var title = string.IsNullOrEmpty(_key) ? "DB9 母头" : $"{_key} · DB9 母头";
            if (!string.IsNullOrEmpty(_level)) title += $"  [{_level}]";
            g.DrawString(title, f, b, 4, 0);
        }

        // ---- 连接器几何：底部留 58px 给"数据线动态箭头" ----
        var flowTop = H - 58f;
        var boxW = W - 16f;
        var boxH = Math.Max(70f, flowTop - 34f);
        if (boxH > boxW * 0.95f) boxH = boxW * 0.95f;
        var x0 = (W - boxW) / 2f;
        var x1 = x0 + boxW;
        var y0 = 34f;
        var y1 = y0 + boxH;
        var inset = boxW * 0.07f;

        var shellPts = new[]
        {
            new PointF(x0, y0), new PointF(x1, y0),
            new PointF(x1 - inset, y1), new PointF(x0 + inset, y1)
        };
        // 金属外壳：上亮下暗的线性渐变 + 边缘描边
        using (var b = new LinearGradientBrush(
                   new PointF(0, y0), new PointF(0, y1),
                   Color.FromArgb(252, 252, 254), Color.FromArgb(196, 200, 208)))
        {
            b.SetSigmaBellShape(0.35f);
            g.FillPolygon(b, shellPts);
        }
        using (var p = new Pen(ShellEdge, Math.Max(1.6f, W * 0.006f))) g.DrawPolygon(p, shellPts);
        using (var hi = new Pen(Color.FromArgb(230, 255, 255, 255), 1.2f))
            g.DrawLine(hi, shellPts[0].X + 2, shellPts[0].Y + 1.2f, shellPts[1].X - 2, shellPts[1].Y + 1.2f);

        // 四角螺丝
        DrawScrew(g, x0 + inset * 0.45f, y0 + boxH * 0.16f, Math.Max(3.2f, boxW * 0.018f));
        DrawScrew(g, x1 - inset * 0.45f, y0 + boxH * 0.16f, Math.Max(3.2f, boxW * 0.018f));
        DrawScrew(g, x0 + inset * 0.75f, y1 - boxH * 0.16f, Math.Max(3.2f, boxW * 0.018f));
        DrawScrew(g, x1 - inset * 0.75f, y1 - boxH * 0.16f, Math.Max(3.2f, boxW * 0.018f));

        var pad = Math.Max(6f, boxW * 0.035f);
        var facePts = new[]
        {
            new PointF(x0 + pad, y0 + pad), new PointF(x1 - pad, y0 + pad),
            new PointF(x1 - inset + pad * 0.4f, y1 - pad), new PointF(x0 + inset - pad * 0.4f, y1 - pad)
        };
        // 黑色胶芯：中心略亮的径向渐变
        using (var b = new SolidBrush(Face)) g.FillPolygon(b, facePts);
        var fx = (facePts[0].X + facePts[1].X) / 2f;
        var fy = (facePts[0].Y + facePts[2].Y) / 2f;
        var fr = Math.Max(8f, boxW * 0.55f);
        using (var rg = new GraphicsPath())
        {
            rg.AddEllipse(fx - fr, fy - fr * 0.7f, fr * 2, fr * 1.4f);
            using var pb = new PathGradientBrush(rg)
            {
                CenterColor = Color.FromArgb(58, 61, 66),
                SurroundColors = new[] { Face }
            };
            pb.SetBlendTriangularShape(0.4f);
            g.FillPolygon(pb, facePts);
        }
        using (var p = new Pen(OffEdge, 1.4f)) g.DrawPolygon(p, facePts);

        // ---- 引脚位置：上排 5，下排 4 ----
        var pitch = (boxW - inset * 2 - pad * 2) / 4f;
        var r = Math.Max(5f, pitch * 0.30f);
        var nameSize = Math.Max(6.5f, pitch * 0.26f);
        var numSize = Math.Max(6f, r * 1.05f);

        var topY = y0 + boxH * 0.42f;
        var botY = y0 + boxH * 0.74f;

        var topX = new float[5];
        var startTop = x0 + inset * 0.6f + pad + pitch * 0.5f;
        for (var i = 0; i < 5; i++) topX[i] = startTop + i * pitch;

        var botX = new float[4];
        var startBot = startTop + pitch * 0.5f;
        for (var i = 0; i < 4; i++) botX[i] = startBot + i * pitch;

        DrawPin(g, topX[0], topY, "1", "DCD", _pins.Dcd, LitIn, busy, true, r, nameSize, numSize);
        DrawPin(g, topX[1], topY, "2", "RXD", rxOn, LitIn, rxOn, true, r, nameSize, numSize);
        DrawPin(g, topX[2], topY, "3", "TXD", txOn, LitOut, txOn, true, r, nameSize, numSize);
        DrawPin(g, topX[3], topY, "4", "DTR", _dtr, LitOut, false, true, r, nameSize, numSize);
        DrawPin(g, topX[4], topY, "5", "GND", true, LitGnd, false, true, r, nameSize, numSize);

        DrawPin(g, botX[0], botY, "6", "DSR", _pins.Dsr, LitIn, false, false, r, nameSize, numSize);
        DrawPin(g, botX[1], botY, "7", "RTS", _rts, LitOut, false, false, r, nameSize, numSize);
        DrawPin(g, botX[2], botY, "8", "CTS", _pins.Cts, LitIn, false, false, r, nameSize, numSize);
        DrawPin(g, botX[3], botY, "9", "RI", _pins.Ri, LitIn, false, false, r, nameSize, numSize);

        // ---- 状态行（放标题下，别压住引脚名） ----
        var statusY = 19f;
        var status = _pins == default && !_dtr && !_rts
            ? "等待采样…"
            : $"DCD={B(_pins.Dcd)} DSR={B(_pins.Dsr)} CTS={B(_pins.Cts)} RI={B(_pins.Ri)}  DTR={B(_dtr)} RTS={B(_rts)}";

        using (var f = new Font("Microsoft YaHei UI", Math.Max(8f, W * 0.032f), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Muted))
            g.DrawString(status, f, b, new RectangleF(4, statusY, W - 8, 40));

        // ---- 底部：数据线动态箭头（指向接收方 = 交互源发出的方向） ----
        DrawFlow(g, W, flowTop);

        if (busy)
        {
            using var f = new Font("Microsoft YaHei UI", Math.Max(7.5f, W * 0.030f), FontStyle.Bold, GraphicsUnit.Pixel);
            using var b = new SolidBrush(Color.FromArgb(176, 126, 0));
            g.DrawString(txOn ? "▲ 发送中" : "▼ 接收中", f, b, W - 62, 2);
        }
    }

    /// <summary>连接器四角的十字螺丝。</summary>
    private void DrawScrew(Graphics g, float cx, float cy, float r)
    {
        using (var b = new LinearGradientBrush(
                   new PointF(cx - r, cy - r), new PointF(cx + r, cy + r),
                   Color.FromArgb(238, 240, 244), Color.FromArgb(150, 154, 162)))
            g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        using (var p = new Pen(Color.FromArgb(120, 124, 132), 1f))
            g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
        using (var p = new Pen(Color.FromArgb(110, 114, 122), Math.Max(1f, r * 0.22f)))
        {
            var d = r * 0.55f;
            g.DrawLine(p, cx - d, cy, cx + d, cy);
            g.DrawLine(p, cx, cy - d, cx, cy + d);
        }
    }

    private static string B(bool v) => v ? "1" : "0";

    /// <summary>数据线上的动态箭头：亮起来说明这一刻有交互，箭头指向接收方。</summary>
    private void DrawFlow(Graphics g, float W, float top)
    {
        var phase = (Clock.Millis() % 900) / 900f;
        var rowH = 15f;

        if (!_pairMode)
        {
            DrawFlowRow(g, W, top + rowH * 0, "3 TXD", "2 RXD", Clock.Millis() - _atTxd);
            DrawFlowRow(g, W, top + rowH * 1, "4 DTR", "6 DSR / 1 DCD", Clock.Millis() - _atDtr);
            DrawFlowRow(g, W, top + rowH * 2, "7 RTS", "8 CTS", Clock.Millis() - _atRts);
        }
        else
        {
            DrawFlowRow(g, W, top + rowH * 0, _pa, _pb, Clock.Millis() - _atFwd);
            DrawFlowRow(g, W, top + rowH * 1, _pb, _pa, Clock.Millis() - _atRev);
        }
    }

    private void DrawFlowRow(Graphics g, float W, float y, string from, string to, long ageMs)
    {
        var active = ageMs < FlowHoldMs;
        var color = active ? Color.FromArgb(9, 105, 218) : Color.FromArgb(190, 196, 202);

        using (var f = new Font("Microsoft YaHei UI", 7.5f * 96f / 72f, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(active ? Color.FromArgb(31, 35, 40) : Muted))
        {
            g.DrawString(from, f, b, 4, y);
        }

        var lx0 = 4 + 58f;
        var lx1 = W - 96f;
        using (var p = new Pen(color, active ? 2f : 1f))
            g.DrawLine(p, lx0, y + 6, lx1, y + 6);

        // 箭头尖
        using (var b = new SolidBrush(color))
            g.FillPolygon(b, new[]
            {
                new PointF(lx1 + 6, y + 6),
                new PointF(lx1 - 2, y + 2),
                new PointF(lx1 - 2, y + 10)
            });

        // 动态流动：三颗小三角沿箭头移动
        if (active)
        {
            var phase = (Clock.Millis() % 900) / 900f;
            var span = lx1 - lx0;
            for (var i = 0; i < 3; i++)
            {
                var t = (phase + i / 3f) % 1f;
                var x = lx0 + span * t;
                using var b = new SolidBrush(color);
                g.FillPolygon(b, new[]
                {
                    new PointF(x + 4, y + 6),
                    new PointF(x - 2, y + 2),
                    new PointF(x - 2, y + 10)
                });
            }
        }

        using (var f = new Font("Microsoft YaHei UI", 7.5f * 96f / 72f,
                   active ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(active ? color : Muted))
        {
            var sz = g.MeasureString(to, f);
            g.DrawString(to, f, b, W - sz.Width - 4, y);
        }
    }

    private void DrawPin(Graphics g, float cx, float cy, string number, string name,
        bool lit, Color litColor, bool halo, bool nameAbove, float r, float nameSize, float numSize)
    {
        // 外发光：点亮时用径向渐变做光晕，亮度随时间轻微呼吸
        if (lit || halo)
        {
            var pulse = 0.85f + 0.15f * (float)Math.Sin(Clock.Millis() / 180.0);
            var gr = r * (halo ? 2.6f : 1.95f) * pulse;
            using var gp = new GraphicsPath();
            gp.AddEllipse(cx - gr, cy - gr, gr * 2, gr * 2);
            using var pb = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(halo ? 150 : 110, litColor),
                SurroundColors = new[] { Color.FromArgb(0, litColor) }
            };
            g.FillEllipse(pb, cx - gr, cy - gr, gr * 2, gr * 2);
        }

        // 金属插针：未点亮是亮银灰，点亮是状态色
        using (var b = new LinearGradientBrush(
                   new PointF(cx - r, cy - r), new PointF(cx + r, cy + r),
                   lit ? Color.White : Color.FromArgb(226, 229, 234),
                   lit ? Color.FromArgb(190, (int)(litColor.R * 0.55), (int)(litColor.G * 0.55), (int)(litColor.B * 0.55))
                       : Color.FromArgb(158, 163, 171)))
            g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
        using (var p = new Pen(lit ? litColor : Color.FromArgb(120, 126, 134), Math.Max(1.2f, r * 0.16f)))
            g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
        using (var hi = new Pen(Color.FromArgb(lit ? 160 : 90, 255, 255, 255), 1f))
        {
            g.DrawArc(hi, cx - r + 1, cy - r + 1, r * 2 - 2, r * 2 - 2, 200, 120);
        }

        DrawCentered(g, number, cx, cy, numSize, lit ? Color.White : Color.FromArgb(60, 64, 70), FontStyle.Bold);
        _hits.Add((name, new RectangleF(cx - r - 6, cy - r - 10, (r + 6) * 2, (r + 6) * 2)));
        var ny = nameAbove ? cy - r - nameSize * 1.55f : cy + r + nameSize * 0.35f;
        DrawCentered(g, name, cx, ny, nameSize, lit ? litColor : Color.FromArgb(206, 210, 218), FontStyle.Bold);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = _hits.FirstOrDefault(h => h.rect.Contains(e.X, e.Y));
        if (hit.name is null)
        {
            if (_hover != "") { _tip.Hide(this); _hover = ""; }
            return;
        }
        if (hit.name == _hover) return;
        _hover = hit.name;
        var txt = PinHelp.TryGetValue(hit.name, out var help) ? help : hit.name;
        _tip.Show(txt, this, e.X + 16, e.Y + 16, 12000);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _tip.Hide(this);
        _hover = "";
    }

    private static void DrawCentered(Graphics g, string s, float cx, float y, float px, Color color, FontStyle style)
    {
        using var f = new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        var size = g.MeasureString(s, f);
        g.DrawString(s, f, b, cx - size.Width / 2f, y);
    }
}
