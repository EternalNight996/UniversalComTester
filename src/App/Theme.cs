using System.Drawing;
using System.Windows.Forms;

namespace UniversalComTester.App;

/// <summary>
/// GitHub 浅色主题（Primer 调色板）。
/// 全部界面颜色集中在这里，改一处即可整体换肤。
/// </summary>
internal static class Theme
{
    // 背景层
    public static readonly Color Bg = Color.FromArgb(246, 248, 250);        // canvas subtle
    public static readonly Color Card = Color.White;                         // canvas default
    public static readonly Color Border = Color.FromArgb(208, 215, 222);     // border default
    public static readonly Color BorderMuted = Color.FromArgb(234, 238, 242); // border muted

    // 文字
    public static readonly Color Text = Color.FromArgb(31, 35, 40);          // fg default
    public static readonly Color TextMuted = Color.FromArgb(110, 119, 129);  // fg muted
    public static readonly Color TextOnEmphasis = Color.White;

    // 状态
    public static readonly Color Accent = Color.FromArgb(9, 105, 218);       // accent fg (blue)
    public static readonly Color AccentSubtle = Color.FromArgb(221, 233, 249);
    public static readonly Color Success = Color.FromArgb(26, 127, 55);      // success fg
    public static readonly Color SuccessSubtle = Color.FromArgb(220, 240, 224);
    public static readonly Color Danger = Color.FromArgb(207, 34, 46);       // danger fg
    public static readonly Color DangerSubtle = Color.FromArgb(255, 235, 233);
    public static readonly Color Attention = Color.FromArgb(154, 103, 0);    // attention fg
    public static readonly Color AttentionSubtle = Color.FromArgb(255, 248, 197);
    public static readonly Color Neutral = Color.FromArgb(154, 164, 174);    // fg subtle

    // 日志（暗色，GitHub dark 风格）
    public static readonly Color LogBg = Color.FromArgb(13, 17, 23);         // canvas default dark
    public static readonly Color LogText = Color.FromArgb(230, 237, 243);

    /// <summary>主按钮（开始测试）：绿色实心。</summary>
    public static void StylePrimary(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = Color.FromArgb(31, 136, 61);
        b.BackColor = Color.FromArgb(31, 136, 61);
        b.ForeColor = Color.White;
        b.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
    }

    /// <summary>次按钮：白底细边框，悬停浅灰。</summary>
    public static void StyleDefault(Button b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.BorderColor = Border;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 244, 246);
        b.BackColor = Card;
        b.ForeColor = Text;
        b.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
    }

    /// <summary>分组框：白底 + 深灰标题。</summary>
    public static void StyleGroup(GroupBox g)
    {
        g.BackColor = Card;
        g.ForeColor = Text;
        g.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
    }

    /// <summary>输入控件：白底、细边框。</summary>
    public static void StyleInput(Control c)
    {
        c.BackColor = Card;
        c.ForeColor = Text;
        c.Font = new Font("Microsoft YaHei UI", 9f);
    }
}
