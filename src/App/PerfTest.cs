using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 拓扑绘制性能基准：不依赖窗口消息循环，直接统计单帧耗时。
/// 用法：UniversalComTester.exe --perftest
/// </summary>
internal static class PerfTest
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    public static int Run()
    {
        if (!Console.IsOutputRedirected) AttachConsole(-1);
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }

        Console.WriteLine("=== 实时测试图谱绘制基准 ===");

        foreach (var (w, h, dpi, label) in new[]
        {
            (1450, 560, 96f,  "96 DPI  (100% 缩放)"),
            (1450, 560, 192f, "192 DPI (200% 缩放)")
        })
        {
            using var panel = new VisualTestPanel();
            panel.Size = new Size(w, h);
            panel.Reset("RS485 · 4 项", new (string, string, string, bool)[]
            {
                ("COM1↔COM2", "COM1", "COM2", true),
                ("COM3↔COM4", "COM3", "COM4", true),
                ("COM5", "COM5", "", false),
                ("COM6", "COM6", "", false)
            });

            // 模拟测试中 + 有数据（最能代表卡顿场景）
            foreach (var k in new[] { "COM1↔COM2", "COM3↔COM4", "COM5", "COM6" })
            {
                panel.SetState(k, CardState.Testing);
                panel.SetLevel(k, "L3 引脚");
            }
            panel.SetDirection("COM1↔COM2", "COM1", "COM2", null);
            panel.SetDirection("COM3↔COM4", "COM4", "COM3", null);
            panel.MarkData("COM5", true, 18);
            panel.MarkData("COM6", true, 18);

            var pxW = (int)(w * dpi / 96f);
            var pxH = (int)(h * dpi / 96f);

            using var bmp = new Bitmap(pxW, pxH);
            using var g = Graphics.FromImage(bmp);
            // 让 Graphics 报告目标 DPI
            g.PageUnit = GraphicsUnit.Pixel;

            const int frames = 120;

            // 预热
            for (var i = 0; i < 5; i++) panel.BenchmarkPaint(g, w, h, true);

            var swOld = Stopwatch.StartNew();
            for (var i = 0; i < frames; i++) panel.BenchmarkPaint(g, w, h, false);
            swOld.Stop();
            var oldMs = swOld.Elapsed.TotalMilliseconds / frames;

            var swNew = Stopwatch.StartNew();
            for (var i = 0; i < frames; i++) panel.BenchmarkPaint(g, w, h, true);
            swNew.Stop();
            var newMs = swNew.Elapsed.TotalMilliseconds / frames;

            Console.WriteLine($"{label}   画布 {pxW}×{pxH}");
            Console.WriteLine($"    优化前（每帧全画） : {oldMs,7:F2} ms → {1000 / oldMs,5:F0} fps");
            Console.WriteLine($"    优化后（静态层缓存）: {newMs,7:F2} ms → {1000 / newMs,5:F0} fps   提速 {oldMs / newMs:F1}×");
        }

        Console.WriteLine();
        Console.WriteLine("说明：≤16.7ms 可跑满 60fps，≤33.3ms 可跑满 30fps。");
        return 0;
    }
}
