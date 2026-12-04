namespace UniversalComTester.Core;

/// <summary>
/// 治具自检（金样回环）的状态记录与门禁。
/// 开班时对"已知良好的回环头/治具"跑一遍全信号检查；通过才允许测产品。
/// 目的：把"治具问题"和"产品问题"分开，避免治具劣化被记到产品头上。
/// </summary>
public sealed class FixtureState
{
    public string? LastPassAt { get; set; }
    public string? Machine { get; set; }
    public string? Detail { get; set; }
    public bool LastResult { get; set; }
    public int ValidHours { get; set; } = 8;

    public DateTime? PassedAt =>
        DateTime.TryParse(LastPassAt, out var t) ? t : null;

    public bool IsValid()
    {
        if (!LastResult) return false;
        var at = PassedAt;
        if (at is null) return false;
        return (DateTime.Now - at.Value).TotalHours <= Math.Max(1, ValidHours);
    }

    public string Summary()
    {
        if (PassedAt is null) return "未做治具自检";
        var ago = DateTime.Now - PassedAt.Value;
        var agoText = ago.TotalMinutes < 60 ? $"{ago.TotalMinutes:F0} 分钟前" : $"{ago.TotalHours:F1} 小时前";
        return LastResult
            ? $"治具自检 PASS · {PassedAt.Value:HH:mm}（{agoText}）"
            : $"治具自检 FAIL · {PassedAt.Value:HH:mm}（{agoText}）";
    }
}

/// <summary>治具自检状态的持久化与门禁判断。</summary>
public static class FixtureGate
{
    public static string StatePath => Path.Combine(AppContext.BaseDirectory, "fixture-state.json");

    public static FixtureState Load(int validHours = 8)
    {
        try
        {
            if (File.Exists(StatePath))
            {
                var s = JsonIo.Deserialize<FixtureState>(File.ReadAllText(StatePath));
                if (s is not null)
                {
                    s.ValidHours = validHours > 0 ? validHours : s.ValidHours;
                    return s;
                }
            }
        }
        catch { /* 状态文件损坏按未自检处理 */ }
        return new FixtureState { ValidHours = validHours };
    }

    public static void Save(FixtureState state)
    {
        try { File.WriteAllText(StatePath, JsonIo.Serialize(state)); } catch { }
    }

    public static FixtureState MarkPass(string machine, string detail, int validHours)
    {
        var s = new FixtureState
        {
            LastPassAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Machine = machine,
            Detail = detail,
            LastResult = true,
            ValidHours = Math.Max(1, validHours)
        };
        Save(s);
        return s;
    }

    public static FixtureState MarkFail(string machine, string detail, int validHours)
    {
        var s = new FixtureState
        {
            LastPassAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            Machine = machine,
            Detail = detail,
            LastResult = false,
            ValidHours = Math.Max(1, validHours)
        };
        Save(s);
        return s;
    }
}
