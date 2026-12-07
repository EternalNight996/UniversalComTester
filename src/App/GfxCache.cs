using System.Drawing;
using System.Drawing.Drawing2D;

namespace UniversalComTester.App;

/// <summary>
/// 绘制资源缓存：字体与发光贴图只创建一次，避免每帧 new Font / PathGradientBrush 导致动画卡顿。
/// 只在 UI 线程使用，无需加锁。
/// </summary>
internal static class GfxCache
{
    private static readonly Dictionary<(int size, FontStyle style), Font> Fonts = new();
    private static readonly Dictionary<(int r, int g, int b), Bitmap> Glows = new();

    /// <summary>按像素尺寸取字体（缓存）。</summary>
    public static Font Font(float pixelSize, FontStyle style)
    {
        var size = Math.Max(6, (int)Math.Round(pixelSize));
        if (!Fonts.TryGetValue((size, style), out var f))
        {
            f = new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Pixel);
            Fonts[(size, style)] = f;
        }
        return f;
    }

    /// <summary>取预渲染的径向发光贴图（按颜色缓存，尺寸固定 64，用时缩放）。</summary>
    public static Bitmap Glow(Color color, int size = 64)
    {
        var key = (color.R, color.G, color.B);
        if (Glows.TryGetValue(key, out var bmp)) return bmp;

        bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        using (var path = new GraphicsPath())
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            path.AddEllipse(0, 0, size - 1, size - 1);
            using var pb = new PathGradientBrush(path)
            {
                CenterColor = Color.FromArgb(235, color),
                SurroundColors = new[] { Color.FromArgb(0, color) }
            };
            pb.SetSigmaBellShape(0.45f);
            g.FillPath(pb, path);
        }
        Glows[key] = bmp;
        return bmp;
    }

    /// <summary>取一张纯白发光贴图（用于高光）。</summary>
    public static Bitmap WhiteGlow(int size = 48) => Glow(Color.White, size);
}
