using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UniversalComTester.App;

/// <summary>右侧栏的实时统计：总数 / 通过 / 失败 / 首检合格率 / 平均耗时。</summary>
public sealed class StatsPanel : Control
{
    private int _total;
    private int _passed;
    private int _failed;
    private int _firstPass;
    private double _avgMs;

    private static readonly Color Bg = Color.FromArgb(246, 247, 249);
    private static readonly Color CardBg = Theme.Card;
    private static readonly Color Border = Theme.Border;
    private static readonly Color Ink = Theme.Text;
    private static readonly Color Muted = Theme.TextMuted;
    private static readonly Color Pass = Color.FromArgb(26, 127, 55);
    private static readonly Color Fail = Color.FromArgb(207, 34, 46);
    private static readonly Color Accent = Color.FromArgb(9, 105, 218);

    public StatsPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Bg;
    }

    public void SetData(int total, int passed, int failed, int firstPass, double avgMs)
    {
        _total = total;
        _passed = passed;
        _failed = failed;
        _firstPass = firstPass;
        _avgMs = avgMs;
        Invalidate();
    }

    public void Reset(int total)
    {
        _total = total;
        _passed = 0;
        _failed = 0;
        _firstPass = 0;
        _avgMs = 0;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Bg);

        var W = (float)Width;
        var H = (float)Height;
        if (W < 60 || H < 40) return;

        var fpy = _total > 0 ? _firstPass * 100.0 / _total : 0;

        // 3 列 × 2 行
        var gap = Math.Max(3f, W * 0.015f);
        var cw = (W - gap * 4) / 3f;
        var ch = (H - gap * 3) / 2f;

        DrawBlock(g, gap, gap, cw, ch, "总数", _total.ToString(), Ink);
        DrawBlock(g, gap * 2 + cw, gap, cw, ch, "通过", _passed.ToString(), Pass);
        DrawBlock(g, gap * 3 + cw * 2, gap, cw, ch, "失败", _failed.ToString(), _failed > 0 ? Fail : Muted);
        DrawBlock(g, gap, gap * 2 + ch, cw, ch, "首检合格率", $"{fpy:F0}%", fpy >= 95 ? Pass : fpy >= 80 ? Color.FromArgb(176, 126, 0) : Fail);
        DrawBlock(g, gap * 2 + cw, gap * 2 + ch, cw, ch, "平均耗时", $"{_avgMs:F0}ms", Accent);
        DrawBlock(g, gap * 3 + cw * 2, gap * 2 + ch, cw, ch, "首检通过", _firstPass.ToString(), Pass);
    }

    private void DrawBlock(Graphics g, float x, float y, float w, float h, string label, string value, Color valueColor)
    {
        var rect = new RectangleF(x, y, w, h);

        // 投影
        using (var sh = Rounded(new RectangleF(x + 0.5f, y + 1.6f, w, h), 7))
        using (var sb = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
            g.FillPath(sb, sh);

        // 渐变卡片 + 左侧色条
        using (var path = Rounded(rect, 7))
        using (var fill = new LinearGradientBrush(
                   new PointF(x, y), new PointF(x, y + h),
                   Color.FromArgb(255, CardBg), Color.FromArgb(255, ControlPaint.Light(CardBg, 0.25f))))
        using (var pen = new Pen(Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        using (var bar = Rounded(new RectangleF(x + 2, y + h * 0.22f, 3, h * 0.56f), 1.5f))
        using (var bb = new SolidBrush(valueColor))
            g.FillPath(bb, bar);

        var vsize = Math.Max(11f, Math.Min(h * 0.40f, w * 0.26f));
        var lsize = Math.Max(6.5f, Math.Min(h * 0.20f, w * 0.14f));
        using (var f = new Font("Microsoft YaHei UI", vsize, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(valueColor))
        {
            var sz = g.MeasureString(value, f);
            g.DrawString(value, f, b, x + (w - sz.Width) / 2f, y + h * 0.12f);
        }
        using (var f = new Font("Microsoft YaHei UI", lsize, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var b = new SolidBrush(Muted))
        {
            var sz = g.MeasureString(label, f);
            g.DrawString(label, f, b, x + (w - sz.Width) / 2f, y + h * 0.62f);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        if (r.Width < 2 || r.Height < 2) return new GraphicsPath();
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
