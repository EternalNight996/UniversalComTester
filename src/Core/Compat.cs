using System.Diagnostics;

namespace UniversalComTester.Core;

/// <summary>单调毫秒时钟（net48 没有 Environment.TickCount64）。</summary>
public static class Clock
{
    private static readonly Stopwatch Sw = Stopwatch.StartNew();
    public static long Millis() => Sw.ElapsedMilliseconds;
}

/// <summary>跨目标框架的数值/字符串工具（net48 没有 Math.Clamp 与 TrimEntries）。</summary>
public static class Num
{
    public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

    /// <summary>等价于 Split(seps, RemoveEmptyEntries | TrimEntries)。</summary>
    public static string[] SplitTrim(string s, params char[] seps)
    {
        var parts = s.Split(seps, StringSplitOptions.RemoveEmptyEntries);
        var result = new string[parts.Length];
        for (var i = 0; i < parts.Length; i++) result[i] = parts[i].Trim();
        return result;
    }

    /// <summary>去掉 JSON 的 // 行注释（不碰字符串内部）。net48 的 JavaScriptSerializer 不支持注释。</summary>
    public static string StripLineComments(string json)
    {
        var sb = new System.Text.StringBuilder(json.Length);
        var inString = false;
        var escape = false;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (inString)
            {
                sb.Append(c);
                if (escape) escape = false;
                else if (c == '\\') escape = true;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; sb.Append(c); continue; }
            if (c == '/' && i + 1 < json.Length && json[i + 1] == '/')
            {
                while (i < json.Length && json[i] != '\n') i++;
                if (i < json.Length) sb.Append('\n');
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }
}
