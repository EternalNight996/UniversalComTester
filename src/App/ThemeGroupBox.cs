using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace UniversalComTester.App;

/// <summary>
/// GitHub 风格分组框（自绘边框和标题，**不重写 DisplayRectangle**）：
/// 圆角白卡 + 浅灰标题栏 + 左侧强调色条。
/// 子控件仍按原来的 Padding 摆放，避免上次 Card 方案的 GDI+ 崩溃。
/// </summary>
internal sealed class ThemeGroupBox : GroupBox
{
    /// <summary>标题栏高度（子控件需在此之下）；按 DPI 缩放。</summary>
    public int HeaderH => (int)(28 * DeviceDpi / 96f);

    /// <summary>标题左侧强调色条。</summary>
    public Color Accent { get; set; } = Theme.Accent;

    public ThemeGroupBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try { PaintSafe(e.Graphics); } catch { /* 绘制失败不影响功能 */ }
    }

    private void PaintSafe(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? Theme.Bg);

        if (Width < 24 || Height < HeaderH + 8) return;

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Round(r, 8);

        // 白底
        using (var b = new SolidBrush(Theme.Card))
            g.FillPath(b, path);

        // 标题栏浅灰（限制在圆角内）
        var head = new Rectangle(1, 1, Width - 2, HeaderH - 1);
        using (var hp = new GraphicsPath())
        {
            hp.AddArc(1, 1, 16, 16, 180, 90);
            hp.AddArc(Width - 17, 1, 16, 16, 270, 90);
            hp.AddLine(Width - 2, HeaderH, 1, HeaderH);
            hp.CloseFigure();
            using var hb = new SolidBrush(Theme.Bg);
            g.FillPath(hb, hp);
        }
        _ = head;

        // 标题栏下边线
        using (var p = new Pen(Theme.BorderMuted, 1f))
            g.DrawLine(p, 1, HeaderH, Width - 2, HeaderH);

        // 外边框
        using (var p = new Pen(Theme.Border, 1f))
            g.DrawPath(p, path);

        // 左侧强调条
        using (var ab = new SolidBrush(Accent))
            g.FillRectangle(ab, 1, 7, 3, HeaderH - 14);

        // 标题
        if (!string.IsNullOrEmpty(Text))
        {
            using var b = new SolidBrush(Theme.Text);
            var f = Font;
            // 用 Font.Height 定位，避免 MeasureString 在异常字体/尺寸下抛"参数无效"
            g.DrawString(Text, f, b, 10, (HeaderH - f.Height) / 2f);
        }
    }

    private static GraphicsPath Round(Rectangle r, int radius)
    {
        radius = Math.Max(1, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        var d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
