using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>端口卡片的四种状态（对应产线看板的颜色语义）。</summary>
public enum CardState
{
    Pending,   // 未开始（灰）
    Testing,   // 测试中（蓝）
    Pass,      // 通过（绿）
    Fail,      // 异常（红）
    Warn       // 警告 / 重试后才通过（黄）
}

/// <summary>
/// 实时测试拓扑视图：把"哪些端口连在一起测"直接画出来。
///   单口回环：一个端口 + 自环弧线（TX→RX 绕回来）
///   串口对  ：两个端口 + 上弧(正向↓) 下弧(反向↑)，测试时弧线上有能量流动
/// 状态色：蓝=测试中，绿=通过，红=异常，黄=警告，灰=未测。
/// </summary>
public sealed class VisualTestPanel : ScrollableControl
{
    private sealed class Card
    {
        public string Key = "";
        public bool Pair;
        public CardState State = CardState.Pending;
        public bool Dtr;
        public bool Rts;
        public PinState Pins;
        public bool? Forward;    // A→B
        public bool? Backward;   // B→A
        public string? Code;
        public long TxBytes;
        public long RxBytes;
        public string A = "";
        public string B = "";
        public string Level = "";
        public bool Selected;
        public long AtFwd, AtRev, AtData;   // 最近一次交互（驱动能量流动）
        public long AtFwdFail, AtRevFail;   // 失败时刻（驱动红色告警动画）
    }

    // ---- 静态层缓存：卡片底/节点/文字只画一次，每帧只叠加能量球 ----
    private Bitmap? _bg;
    private Graphics? _bgG;
    private string _bgKey = "";
    private bool _animOnly;   // true = 只画动态元素

    /// <summary>最近一帧绘制耗时（微秒），供日志诊断用。</summary>
    public static long LastFrameUs;
    private static readonly System.Diagnostics.Stopwatch FrameWatch = new();

    private readonly List<(string key, Rectangle rect)> _hitRects = new();
    private readonly List<string> _order = new();
    private readonly Dictionary<string, Card> _cards = new();
    private string _mode = "未开始";
    private string _hint = "";
    private string _selected = "";

    public event Action<string>? PortClicked;

    private static readonly Color Bg = Theme.Bg;
    private static readonly Color Ink = Theme.Text;
    private static readonly Color Muted = Theme.TextMuted;
    private static readonly Color Pending = Theme.Neutral;
    private static readonly Color Testing = Theme.Accent;
    private static readonly Color Pass = Theme.Success;
    private static readonly Color Fail = Theme.Danger;
    private static readonly Color Warn = Theme.Attention;

    private const int AnimMs = 900;

    public VisualTestPanel()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Bg;
    }

    // ---------------------------------------------------------------- API

    public void Reset(string mode, bool pair, IEnumerable<(string key, string a, string b)> items)
        => Reset(mode, items.Select(i => (i.key, i.a, i.b, pair)));

    /// <summary>逐项指定是否成对，支持同一块板混 RS232 单口与 RS485 成对。</summary>
    public void Reset(string mode, IEnumerable<(string key, string a, string b, bool pair)> items)
    {
        _mode = mode;
        _hint = "等待开始";
        _order.Clear();
        _cards.Clear();
        foreach (var (key, a, b, isPair) in items)
        {
            _order.Add(key);
            _cards[key] = new Card { Key = key, Pair = isPair, A = a, B = b };
        }
        Invalidate();
    }

    public void SetHint(string hint) { _hint = hint; _bgKey = ""; Invalidate(); }

    private void DropCache() { _bgKey = ""; }

    public bool HasAnim
    {
        get
        {
            var now = Clock.Millis();
            foreach (var c in _cards.Values)
                if (now - c.AtFwd < AnimMs || now - c.AtRev < AnimMs || now - c.AtData < AnimMs ||
                    now - c.AtFwdFail < 1600 || now - c.AtRevFail < 1600) return true;
            return false;
        }
    }

    public void SetSelected(string key)
    {
        _selected = key;
        foreach (var kv in _cards) kv.Value.Selected = kv.Key == key;
        Invalidate();
    }

    /// <summary>只把"还没出结果"的项置为测试中，避免完成后又被刷成蓝色。</summary>
    public void MarkTesting(string key)
    {
        if (!_cards.TryGetValue(key, out var c)) return;
        if (c.State is CardState.Pending or CardState.Testing) { c.State = CardState.Testing; Invalidate(); }
    }

    public void SetState(string key, CardState state)
    {
        if (_cards.TryGetValue(key, out var c)) { c.State = state; DropCache(); Invalidate(); }
    }

    public void SetLevel(string key, string level)
    {
        if (_cards.TryGetValue(key, out var c)) { c.Level = level; DropCache(); Invalidate(); }
    }

    public void SetOutputs(string key, bool dtr, bool rts)
    {
        if (!_cards.TryGetValue(key, out var c)) return;
        c.Dtr = dtr; c.Rts = rts; c.State = CardState.Testing;
        DropCache(); Invalidate();
    }

    public void SetPins(string key, PinState pins)
    {
        if (_cards.TryGetValue(key, out var c)) { c.Pins = pins; DropCache(); Invalidate(); }
    }

    public void SetDirection(string key, string from, string to, bool? ok)
    {
        if (!_cards.TryGetValue(key, out var c)) return;
        var now = Clock.Millis();
        if (from == c.A && to == c.B)
        {
            c.Forward = ok;
            if (ok is null) c.AtFwd = now;
            if (ok == false) { c.AtFwdFail = now; c.AtFwd = now; }
        }
        else if (from == c.B && to == c.A)
        {
            c.Backward = ok;
            if (ok is null) c.AtRev = now;
            if (ok == false) { c.AtRevFail = now; c.AtRev = now; }
        }
        if (ok is null) c.State = CardState.Testing;
        Invalidate();
    }

    public void MarkData(string key, bool tx, int bytes)
    {
        if (!_cards.TryGetValue(key, out var c) || bytes <= 0) return;
        if (tx) c.TxBytes += bytes; else c.RxBytes += bytes;
        c.AtData = Clock.Millis();
        Invalidate();
    }

    public void SetResult(string key, bool pass, string? code, bool afterRetry = false)
    {
        if (!_cards.TryGetValue(key, out var c)) return;
        c.Code = code;
        c.State = pass ? (afterRetry ? CardState.Warn : CardState.Pass) : CardState.Fail;
        DropCache(); Invalidate();
    }

    // ------------------------------------------------------------- 绘制

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _bgG?.Dispose();
            _bg?.Dispose();
            _bgG = null;
            _bg = null;
        }
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try { PaintSafe(e); } catch { /* 绘制失败不影响测试 */ }
    }

    private void PaintSafe(PaintEventArgs e)
    {
        FrameWatch.Restart();
        try { PaintCore(e); }
        finally { FrameWatch.Stop(); LastFrameUs = FrameWatch.ElapsedTicks * 1_000_000L / System.Diagnostics.Stopwatch.Frequency; }
    }

    private void PaintCore(PaintEventArgs e)
    {
        var g = e.Graphics;
        var s = g.DpiX / 96f;
        var avail = Math.Min(ClientSize.Width, Parent?.ClientSize.Width ?? ClientSize.Width);
        var W = avail / s - 10;
        var H = ClientSize.Height / s;
        if (W < 20 || H < 20) return;

        // 位图缓存只在高缩放比不高时用：200% 下 325 万像素的拷贝比重画还贵
        var useCache = s <= 1.5f;

        if (useCache)
        {
            var key = BuildCacheKey(W, H);
            if (_bg is null || _bgKey != key) RebuildCache(W, H, s);
        }

        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        g.ScaleTransform(s, s);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.Low;
        g.PixelOffsetMode = PixelOffsetMode.Half;

        if (useCache && _bg is not null)
        {
            g.DrawImage(_bg, 0, 0, W, H);
        }
        else
        {
            // 不用缓存：先把静态层直绘一遍
            _animOnly = false;
            try { DrawLayer(g, W, H); } catch { }
            finally { _animOnly = false; }
        }

        // 动态层：呼吸光晕 + 轨道 + 能量球
        _animOnly = true;
        try { DrawLayer(g, W, H); }
        catch { }
        finally { _animOnly = false; }
    }

    /// <summary>
    /// 性能基准：cached=true 走真实渲染路径（静态层位图命中），
    /// cached=false 模拟优化前（每帧重建全部）。
    /// </summary>
    public void BenchmarkPaint(Graphics g, int w, int h, bool cached)
    {
        var s = g.DpiX / 96f;
        g.ResetTransform();
        g.ScaleTransform(s, s);

        if (!cached)
        {
            // 优化前：每帧把静态+动态全画一遍
            _animOnly = false;
            DrawLayer(g, w, h);
            _animOnly = true;
            DrawLayer(g, w, h);
            _animOnly = false;
            return;
        }

        // 优化后：静态层命中缓存 → 一次位图拷贝 + 只画动态层
        var key = BuildCacheKey(w, h);
        if (_bg is null || _bgKey != key) RebuildCache(w, h, s);
        g.InterpolationMode = InterpolationMode.Low;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (_bg is not null) g.DrawImage(_bg, 0, 0, w, h);

        _animOnly = true;
        try { DrawLayer(g, w, h); }
        finally { _animOnly = false; }
    }

    /// <summary>缓存键：尺寸 + 所有影响静态显示的状态。</summary>
    private string BuildCacheKey(float W, float H)
    {
        var sb = new System.Text.StringBuilder(96);
        sb.Append((int)W).Append('|').Append((int)H)
          .Append('|').Append(_mode).Append('|').Append(_hint).Append('|').Append(_selected);
        foreach (var k in _order)
        {
            if (!_cards.TryGetValue(k, out var c)) continue;
            sb.Append('|').Append(c.Key).Append((int)c.State).Append(c.Level).Append(c.Code)
              .Append(c.Selected ? 'S' : '-').Append(c.Pair ? 'P' : '-')
              .Append(c.Pins.Dcd ? '1' : '0').Append(c.Pins.Dsr ? '1' : '0')
              .Append(c.Pins.Cts ? '1' : '0').Append(c.Pins.Ri ? '1' : '0')
              .Append('|').Append(c.TxBytes).Append('/').Append(c.RxBytes);
        }
        return sb.ToString();
    }

    private void RebuildCache(float W, float H, float s)
    {
        var pw = Math.Max(1, (int)Math.Ceiling(W * s));
        var ph = Math.Max(1, (int)Math.Ceiling(H * s));
        _bgG?.Dispose();
        _bg?.Dispose();
        _bg = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        _bgG = Graphics.FromImage(_bg);
        _bgG.ScaleTransform(s, s);
        _bgG.SmoothingMode = SmoothingMode.AntiAlias;
        _bgG.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        _bgG.Clear(Bg);

        _animOnly = false;
        try { DrawLayer(_bgG, W, H); }
        catch { }
        finally { _animOnly = false; }

        _bgKey = BuildCacheKey(W, H);
    }

    /// <summary>画标题与所有卡片；_animOnly 决定只画静态部分还是只画动态部分。</summary>
    private void DrawLayer(Graphics g, float W, float H)
    {
        DrawText(g, _mode, 10, 4, 10.5f, Ink, FontStyle.Bold);
        if (W > 420) DrawText(g, _hint, 10, 22, 8.5f, Muted, FontStyle.Regular);

        if (_order.Count == 0)
        {
            if (!_animOnly)
                DrawText(g, "点『开始测试』后，这里实时画出端口连接与数据流向", 10, 40, 9f, Muted, FontStyle.Regular);
            return;
        }

        const int gap = 8;
        var top = W > 420 ? 40 : 28;

        // 1 项单列；2 项以上两列（2/3/4 项正好铺满左右）
        var perRow = _order.Count == 1 ? 1 : 2;
        var reserved = 30;   // 竖滚动条
        var cardW = (int)((W - 20 - reserved - gap * (perRow - 1)) / perRow);
        var rows = (int)Math.Ceiling(_order.Count / (double)perRow);

        // 只有超过 4 项才用紧凑卡；4 项及以内用宽卡（左右两个端口贴边）
        var compact = _order.Count > 4;

        var availH = Math.Max(120, H - top - 8);
        var hFit = (int)((availH - gap * (rows - 1)) / rows);
        var h = compact
            ? Math.Max(72, Math.Min(96, hFit))
            : Math.Max(110, Math.Min(190, hFit));

        var contentH = top + rows * h + gap * (rows - 1) + 8;
        if (!_animOnly && Math.Abs(AutoScrollMinSize.Height - contentH * (DeviceDpi / 96f)) > 2)
            AutoScrollMinSize = new Size(0, (int)(contentH * (DeviceDpi / 96f)));

        if (!_animOnly) _hitRects.Clear();
        for (var i = 0; i < _order.Count; i++)
        {
            var row = i / perRow;
            var col = i % perRow;
            var rect = new Rectangle(10 + col * (cardW + gap), top + row * (h + gap), cardW, h);
            var card = _cards[_order[i]];
            card.Selected = _order[i] == _selected;
            if (!_animOnly) _hitRects.Add((_order[i], rect));
            if (compact) DrawCompact(g, rect, card);
            else DrawWide(g, rect, card);
        }
    }

    private static (Color edge, Color fill) Palette(CardState s) => s switch
    {
        CardState.Testing => (Testing, Color.FromArgb(232, 240, 254)),
        CardState.Pass => (Pass, Color.FromArgb(236, 253, 243)),
        CardState.Fail => (Fail, Color.FromArgb(253, 236, 235)),
        CardState.Warn => (Warn, Color.FromArgb(255, 247, 230)),
        _ => (Color.FromArgb(208, 215, 222), Color.White)
    };

    private static string StateText(CardState s) => s switch
    {
        CardState.Testing => "测试中",
        CardState.Pass => "PASS",
        CardState.Fail => "FAIL",
        CardState.Warn => "重试通过",
        _ => "待测"
    };

    /// <summary>宽卡：端口 + 弧形连接 + 上下箭头 + 能量流动。</summary>
    private void DrawWide(Graphics g, Rectangle r, Card c)
    {
        var (edge, fill) = Palette(c.State);
        var now = Clock.Millis();

        var topoTop = r.Y + 26;
        var bodyH = r.Height - 26;
        var nodeH = Math.Max(26, Math.Min(38, (int)(bodyH * 0.34f)));
        var midY = topoTop + bodyH / 2 + 2;

        // ---------------- 动态层：只画呼吸光晕 + 轨道 + 能量球 ----------------
        if (_animOnly)
        {
            if (c.State == CardState.Testing)
            {
                var pulse = 0.55f + 0.45f * (float)Math.Sin(now / 260.0);
                var ga = (int)(95 * pulse);
                if (ga > 4)
                {
                    using var pen = new Pen(Color.FromArgb(ga, edge), 3f);
                    using var path = Rounded(r, 8);
                    g.DrawPath(pen, path);
                }
            }

            if (!c.Pair)
            {
                var ledBand = 26;
                var sMidY = topoTop + (int)((bodyH - ledBand) / 2f);
                var node0 = new Rectangle(r.X + 14, sMidY - nodeH / 2, 76, nodeH);
                DrawSelfLoop(g, node0, c.State, now - c.AtData);
            }
            else
            {
                var left = new Rectangle(r.X + 14, midY - nodeH / 2, 76, nodeH);
                var right = new Rectangle(r.Right - 14 - 76, midY - nodeH / 2, 76, nodeH);
                var arcH = Math.Max(14f, Math.Min(34f, bodyH * 0.20f));
                DrawLink(g, left, right, c, now, arcH);
            }
            return;
        }

        // ---------------- 静态层：卡片底 / 边框 / 节点 / 文字 ----------------
        using (var path = Rounded(r, 8))
        using (var b = new LinearGradientBrush(
                   new PointF(r.X, r.Y), new PointF(r.X, r.Bottom),
                   Color.FromArgb(255, fill), Color.FromArgb(255, ControlPaint.Light(fill, 0.12f))))
        using (var p = new Pen(edge, c.State == CardState.Testing ? 2.4f : 1.4f))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }
        if (c.Selected)
            using (var sel = new Pen(Testing, 2.6f))
                g.DrawPath(sel, Rounded(Rectangle.Inflate(r, -1, -1), 8));

        var badge = string.IsNullOrEmpty(c.Level) ? StateText(c.State) : $"{c.Level} · {StateText(c.State)}";
        DrawText(g, c.Key, r.X + 10, r.Y + 5, 9.5f, Ink, FontStyle.Bold);
        DrawTextRight(g, badge, r.Right - 10, r.Y + 6, 8f, edge, FontStyle.Bold);

        if (!c.Pair)
        {
            var ledBand = 26;
            var sMidY = topoTop + (int)((bodyH - ledBand) / 2f);
            var node = new Rectangle(r.X + 14, sMidY - nodeH / 2, 76, nodeH);
            DrawNode(g, node, c.A, c.State);

            var px = r.X + 14;
            var py = r.Bottom - ledBand;
            foreach (var (name, on) in new[] { ("DCD", c.Pins.Dcd), ("DSR", c.Pins.Dsr), ("CTS", c.Pins.Cts), ("RI", c.Pins.Ri) })
            {
                using (var b = new SolidBrush(on ? Pass : (c.State == CardState.Pending ? Pending : Fail)))
                    g.FillEllipse(b, px, py + 3, 9, 9);
                DrawText(g, name, px + 11, py, 7f, Muted, FontStyle.Regular);
                px += 52;
            }
        }
        else
        {
            var left = new Rectangle(r.X + 14, midY - nodeH / 2, 76, nodeH);
            var right = new Rectangle(r.Right - 14 - 76, midY - nodeH / 2, 76, nodeH);
            DrawNode(g, left, c.A, c.State);
            DrawNode(g, right, c.B, c.State);
        }

        if (c.Code is not null)
            DrawText(g, c.Code, r.X + 10, r.Bottom - 16, 8f, Fail, FontStyle.Bold);
        else if (c.TxBytes > 0 || c.RxBytes > 0)
            DrawText(g, $"TX {c.TxBytes}B / RX {c.RxBytes}B", r.X + 10, r.Bottom - 16, 7.5f, Muted, FontStyle.Regular);
    }

    private void DrawNode(Graphics g, Rectangle node, string name, CardState state)
    {
        var (edge, _) = Palette(state);

        // 投影
        using (var sh = Rounded(new Rectangle(node.X + 1, node.Y + 2, node.Width, node.Height), 6))
        using (var sb = new SolidBrush(Color.FromArgb(38, 0, 0, 0)))
            g.FillPath(sb, sh);

        using (var path = Rounded(node, 6))
        using (var b = new LinearGradientBrush(
                   new PointF(node.X, node.Y), new PointF(node.X, node.Bottom),
                   Color.White, Color.FromArgb(240, 243, 247)))
        using (var p = new Pen(edge, 1.8f))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }

        DrawTextCentered(g, name, node, 8.5f, Ink, FontStyle.Bold);
    }

    /// <summary>两个端口之间的上下两条虚线轨道 + 能量球。</summary>
    private void DrawLink(Graphics g, Rectangle left, Rectangle right, Card c, long now, float arcH = 20f)
    {
        var x0 = left.Right + 10;
        var x1 = right.Left - 10;
        var midY = left.Y + left.Height / 2;
        var gap = Math.Max(9f, Math.Min(13f, left.Height * 0.42f));

        var testing = c.State == CardState.Testing;
        // 上轨：A → B（正向）
        DrawRail(g, x0, x1, midY - gap, c.Forward, c.AtFwd, c.AtFwdFail, now, true, testing, 0f);
        // 下轨：B → A（反向），相位偏移 0.37 圈，避免两条球齐步走
        DrawRail(g, x0, x1, midY + gap, c.Backward, c.AtRev, c.AtRevFail, now, false, testing, 0.37f);
    }

    /// <summary>
    /// 一条虚线轨道：圆孔状短划，能量球从起点滚到终点，走过的短划点亮。
    /// ok=null 未测；true 通过；false 失败（红色点线 + ✕）。
    /// </summary>
    private void DrawRail(Graphics g, float x0, float x1, float y, bool? ok, long at, long failAt,
        long now, bool forward, bool testing = false, float phaseOffset = 0f)
    {
        var bad = ok == false;
        var good = ok == true;
        var idle = ok is null;
        var color = bad ? Fail : good ? Pass : Testing;
        var span = Math.Max(18f, x1 - x0);

        var active = now - at < AnimMs;
        var period = active ? 1000 : 2600;
        var phase = ((now % period) / (float)period + phaseOffset) % 1f;
        // 轻微缓动：中段快、两端稍慢，像真的电流在跑
        var eased = (float)(0.5 - 0.5 * Math.Cos(phase * Math.PI * 2)) * 0.15f + phase * 0.85f;
        var ballX = forward ? x0 + span * eased : x1 - span * eased;

        // 轨道：一次画两段虚线（已走过亮 / 未走过暗）
        // 正向从 x0→x1：球左边是已走；反向从 x1→x0：球右边是已走
        if (!bad)
        {
            var litStart = forward ? x0 : ballX;
            var litEnd = forward ? ballX : x1;
            var dimStart = forward ? ballX : x0;
            var dimEnd = forward ? x1 : ballX;

            if (litEnd - litStart > 1)
            {
                using var lp = DashPen(color, 2.8f);
                g.DrawLine(lp, Math.Max(x0, litStart), y, Math.Min(x1, litEnd), y);
            }
            if (dimEnd - dimStart > 1)
            {
                using var dp2 = DashPen(Color.FromArgb(105, color), 1.7f);
                g.DrawLine(dp2, Math.Max(x0, dimStart), y, Math.Min(x1, dimEnd), y);
            }
        }
        else
        {
            using var p = DashPen(Color.FromArgb(120, Fail), 2.2f);
            g.DrawLine(p, x0, y, x1, y);
        }

        // 终点箭头
        var tip = forward ? x1 : x0;
        var dir = forward ? 1 : -1;
        using (var b = new SolidBrush(bad ? Fail : good ? Pass : Color.FromArgb(150, color)))
            g.FillPolygon(b, new[]
            {
                new PointF(tip + dir * 5, y),
                new PointF(tip - dir * 3, y - 4.5f),
                new PointF(tip - dir * 3, y + 4.5f)
            });

        if (bad)
        {
            DrawCross(g, forward ? x1 - 4 : x0 + 4, y, 5f);
            return;
        }
        // 测试中但还没结果：能量球慢速巡航，表示"在等数据"
        var cruise = idle && testing;
        if (idle && !testing) return;

        // 能量球：径向光晕 + 实心核 + 高光
        var r = Math.Max(6f, Math.Min(9f, (x1 - x0) * 0.02f));
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(ballX - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
            using var pb = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(active ? 190 : 110, color),
                SurroundColors = new[] { Color.FromArgb(0, color) }
            };
            g.FillEllipse(pb, ballX - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
        }
        using (var b = new SolidBrush(color))
            g.FillEllipse(b, ballX - r, y - r, r * 2, r * 2);
        using (var w = new SolidBrush(Color.FromArgb(230, Color.White)))
            g.FillEllipse(w, ballX - r * 0.42f, y - r * 0.42f, r * 0.84f, r * 0.84f);
    }
    /// <summary>单口回环的自环弧（TX 出去从 RX 回来）。</summary>
    /// <summary>单口回环：端口右侧一条虚线轨道（TXD → RXD），能量球来回跑。</summary>
    private void DrawSelfLoop(Graphics g, Rectangle node, CardState state, long ageMs)
    {
        var now = Clock.Millis();
        var bad = state == CardState.Fail;
        var done = state == CardState.Pass || state == CardState.Warn;
        var testing = state == CardState.Testing;
        var active = ageMs < AnimMs;
        var color = bad ? Fail : (active || testing) ? Testing : done ? Pass : Pending;

        float x0 = node.Right + 10;
        float x1 = node.X + node.Width + Math.Max(150f, node.Width * 1.9f);
        float y = node.Y + node.Height / 2f;

        // 端点标注
        DrawText(g, "TXD", (int)x0, (int)(y - 18), 6.8f, color, FontStyle.Bold);
        DrawText(g, "RXD", (int)(x1 - 22), (int)(y + 9), 6.8f, color, FontStyle.Bold);

        if (bad)
        {
            // 红色点线 + 断点
            for (var x = x0; x < x1 - 2; x += 9)
            {
                using var p = new Pen(Color.FromArgb(150, Fail), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, x, y, Math.Min(x + 4, x1), y);
            }
            DrawCross(g, x0 + (x1 - x0) * 0.5f, y, 6f);
            return;
        }

        if (done && !active)
        {
            for (var x = x0; x < x1 - 2; x += 11)
            {
                using var p = new Pen(Color.FromArgb(170, Pass), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(p, x, y, Math.Min(x + 6, x1), y);
            }
            using (var b = new SolidBrush(Pass))
                g.FillPolygon(b, new[]
                {
                    new PointF(x1 + 5, y), new PointF(x1 - 3, y - 4.5f), new PointF(x1 - 3, y + 4.5f)
                });
            DrawText(g, "✓", (int)(x0 + (x1 - x0) * 0.5f - 6), (int)(y - 22), 11f, Pass, FontStyle.Bold);
            return;
        }

        // 测试中 / 有数据：能量球沿轨道跑
        var period = active ? 900 : 2400;
        var phase = (now % period) / (float)period;
        // 来回跑：前半程去、后半程回；用 sin 缓动让端点自然减速（不是机械匀速）
        var raw = phase < 0.5f ? phase * 2 : (1 - phase) * 2;
        var t = (float)(0.5 - 0.5 * Math.Cos(raw * Math.PI));   // ease-in-out
        var ballX = x0 + (x1 - x0) * t;

        const float dash = 6f, gap = 5f;
        for (var x = x0; x < x1 - 1; x += dash + gap)
        {
            var segEnd = Math.Min(x + dash, x1);
            var passed = segEnd <= ballX;
            using var p = new Pen(passed ? color : Color.FromArgb(70, color), passed ? 2.6f : 1.5f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(p, x, y, segEnd, y);
        }

        using (var b = new SolidBrush(Color.FromArgb(150, color)))
            g.FillPolygon(b, new[]
            {
                new PointF(x1 + 5, y), new PointF(x1 - 3, y - 4.5f), new PointF(x1 - 3, y + 4.5f)
            });

        var r = 7.5f;
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(ballX - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
            using var pb = new PathGradientBrush(gp)
            {
                CenterColor = Color.FromArgb(active ? 200 : 130, color),
                SurroundColors = new[] { Color.FromArgb(0, color) }
            };
            g.FillEllipse(pb, ballX - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
        }
        using (var b = new SolidBrush(color))
            g.FillEllipse(b, ballX - r, y - r, r * 2, r * 2);
        using (var w = new SolidBrush(Color.FromArgb(235, Color.White)))
            g.FillEllipse(w, ballX - r * 0.42f, y - r * 0.42f, r * 0.84f, r * 0.84f);
    }
    /// <summary>取椭圆弧上一点（角度制）。</summary>
    private static PointF ArcPoint(RectangleF arc, float startDeg, float sweepDeg, float t)
    {
        var ang = (startDeg + sweepDeg * t) * Math.PI / 180.0;
        var cx = arc.X + arc.Width / 2f;
        var cy = arc.Y + arc.Height / 2f;
        return new PointF(
            (float)(cx + arc.Width / 2f * Math.Cos(ang)),
            (float)(cy + arc.Height / 2f * Math.Sin(ang)));
    }
    private void DrawEnergy(Graphics g, Rectangle arc, bool forward, Color color, float start, float sweep, long now)
    {
        var phase = (now % 900) / 900f;
        var cx = arc.X + arc.Width / 2f;
        var cy = arc.Y + arc.Height / 2f;
        for (var i = 0; i < 3; i++)
        {
            var t = (phase + i / 3f) % 1f;
            var ang = (start + sweep * (forward ? t : 1 - t)) * Math.PI / 180.0;
            var px = cx + arc.Width / 2f * Math.Cos(ang);
            var py = cy + arc.Height / 2f * Math.Sin(ang);
            using (var glow = new SolidBrush(Color.FromArgb(80, color)))
                g.FillEllipse(glow, (float)px - 6f, (float)py - 6f, 12f, 12f);
            using var b = new SolidBrush(color);
            g.FillEllipse(b, (float)px - 2.8f, (float)py - 2.8f, 5.6f, 5.6f);
            using var w = new SolidBrush(Color.FromArgb(200, Color.White));
            g.FillEllipse(w, (float)px - 1.1f, (float)py - 1.1f, 2.2f, 2.2f);
        }
    }

    /// <summary>失败标记：红色 ✕。</summary>
    private static void DrawCross(Graphics g, float cx, float cy, float r)
    {
        using var halo = new SolidBrush(Color.FromArgb(70, Fail));
        g.FillEllipse(halo, cx - r - 4, cy - r - 4, (r + 4) * 2, (r + 4) * 2);
        using var p = new Pen(Fail, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(p, cx - r, cy - r, cx + r, cy + r);
        g.DrawLine(p, cx + r, cy - r, cx - r, cy + r);
    }

    /// <summary>失败爆发：扩散的红色冲击环。</summary>
    private void DrawFailBurst(Graphics g, Rectangle arc, bool forward, long now)
    {
        var t = Math.Min(1f, (now % 1600) / 1600f);
        var r = 6 + 22 * t;
        var cx = arc.X + arc.Width / 2f;
        var cy = arc.Y + (forward ? 4 : arc.Height - 4);
        using var p = new Pen(Color.FromArgb((int)(160 * (1 - t)), Fail), 2.4f);
        g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
    }

    private static void DrawArrow(Graphics g, float x, float y, int dx, int dy, Color color)
    {
        using var b = new SolidBrush(color);
        var s = 6f;
        g.FillPolygon(b, new[]
        {
            new PointF(x, y),
            new PointF(x - dx * s, y - dy * s - 4),
            new PointF(x - dx * s, y - dy * s + 4)
        });
    }

    /// <summary>紧凑卡（>4 口）：端口 + 迷你弧 + 状态。</summary>
    private void DrawCompact(Graphics g, Rectangle r, Card c)
    {
        var (edge, fill) = Palette(c.State);

        if (_animOnly)
        {
            // 动态层：只画轨道与球
            var animNode = new Rectangle(r.X + 12, r.Y + 26, 56, 22);
            if (c.Pair)
            {
                var animNode2 = new Rectangle(r.X + 12 + 62, r.Y + 26, 56, 22);
                DrawLinkSmall(g, animNode, animNode2, c, Clock.Millis());
            }
            else
            {
                DrawSelfLoopSmall(g, animNode, c.State, Clock.Millis() - c.AtData);
            }
            return;
        }

        using (var path = Rounded(r, 7))
        using (var b = new SolidBrush(fill))
        using (var p = new Pen(edge, c.State == CardState.Testing ? 2.2f : 1.3f))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }
        if (c.Selected)
            using (var sel = new Pen(Testing, 2.4f))
                g.DrawPath(sel, Rounded(Rectangle.Inflate(r, -1, -1), 7));

        using (var b = new SolidBrush(edge))
            g.FillRectangle(b, r.X, r.Y + 6, 4, r.Height - 12);

        DrawText(g, c.Key, r.X + 12, r.Y + 5, 8.5f, Ink, FontStyle.Bold);
        var shortLv = string.IsNullOrEmpty(c.Level) ? "" : c.Level.Split(' ')[0];
        var lv = string.IsNullOrEmpty(shortLv) ? StateText(c.State) : $"{shortLv} {StateText(c.State)}";
        DrawText(g, lv, r.Right - 78, r.Y + 6, 7.5f, edge, FontStyle.Bold);

        var node = new Rectangle(r.X + 12, r.Y + 26, 56, 22);
        DrawNode(g, node, c.A, c.State);
        if (c.Pair)
        {
            var node2 = new Rectangle(r.X + 12 + 62, r.Y + 26, 56, 22);
            DrawNode(g, node2, c.B, c.State);
        }

        if (c.Code is not null)
            DrawText(g, c.Code, r.Right - 62, r.Bottom - 18, 7.5f, Fail, FontStyle.Bold);
    }

    private void DrawLinkSmall(Graphics g, Rectangle a, Rectangle b, Card c, long now)
    {
        var x0 = a.Right + 2;
        var x1 = b.Left - 2;
        var span = Math.Max(16, x1 - x0);
        var midY = a.Y + a.Height / 2;

        var fwdColor = c.Forward is null ? Pending : c.Forward.Value ? Pass : Fail;
        using (var p = new Pen(fwdColor, 1.6f)) g.DrawArc(p, x0, midY - 8, span, 16, 190, 150);
        if (now - c.AtFwd < AnimMs)
            DrawEnergy(g, new Rectangle(x0, midY - 8, span, 16), true, fwdColor, 190, 150, now);

        var revColor = c.Backward is null ? Pending : c.Backward.Value ? Pass : Fail;
        using (var p = new Pen(revColor, 1.6f)) g.DrawArc(p, x0, midY - 8, span, 16, 20, 150);
        if (now - c.AtRev < AnimMs)
            DrawEnergy(g, new Rectangle(x0, midY - 8, span, 16), false, revColor, 20, 150, now);
    }

    private void DrawSelfLoopSmall(Graphics g, Rectangle node, CardState state, long ageMs)
    {
        var active = ageMs < AnimMs;
        var color = active ? Testing : (state == CardState.Pass ? Pass : state == CardState.Fail ? Fail : Pending);
        using var p = new Pen(color, active ? 2f : 1.1f);
        g.DrawArc(p, node.Right - 2, node.Y, 14, node.Height, -80, 300);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        foreach (var (key, rect) in _hitRects)
        {
            if (!rect.Contains(e.Location)) continue;
            SetSelected(key);
            PortClicked?.Invoke(key);
            return;
        }
    }

    private void DrawText(Graphics g, string s, int x, int y, float pt, Color color, FontStyle style)
    {
        var f = GfxCache.Font(pt * 96f / 72f, style);
        using var b = new SolidBrush(color);
        g.DrawString(s, f, b, x, y);
    }

    private void DrawTextRight(Graphics g, string s, int right, int y, float pt, Color color, FontStyle style)
    {
        var f = GfxCache.Font(pt * 96f / 72f, style);
        using var b = new SolidBrush(color);
        var size = g.MeasureString(s, f);
        g.DrawString(s, f, b, right - size.Width, y);
    }

    private void DrawTextCentered(Graphics g, string s, Rectangle box, float pt, Color color, FontStyle style)
    {
        var f = GfxCache.Font(pt * 96f / 72f, style);
        using var b = new SolidBrush(color);
        var size = g.MeasureString(s, f);
        g.DrawString(s, f, b, box.X + (box.Width - size.Width) / 2f, box.Y + (box.Height - size.Height) / 2f);
    }

    /// <summary>预配置的虚线笔（6px 划、5px 空），免去逐段绘制。</summary>
    private static Pen DashPen(Color c, float width)
    {
        // DashPattern 的单位是「线宽的倍数」，所以要按宽度反算才能得到 6px 划 / 5px 空
        var w = Math.Max(0.8f, width);
        return new Pen(c, w)
        {
            DashStyle = DashStyle.Custom,
            DashPattern = new[] { 6f / w, 5f / w },
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        if (r.Width < 2 || r.Height < 2) return new GraphicsPath();   // 尺寸非法时给空路径
        radius = Math.Max(1, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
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
