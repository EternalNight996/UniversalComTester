using System.Text;

namespace UniversalComTester.App;

/// <summary>
/// etest 结果输出（CLI 与 GUI 两种入口共用，保证格式一致）：
/// 末行一行 R&lt;json&gt;R，退出码与 status 严格一致。
/// </summary>
internal static class EtestOutput
{
    public static void Emit(bool ok, string content)
    {
        var json = $"{{\"content\":\"{Esc(content)}\",\"status\":{(ok ? "true" : "false")}," +
                   "\"opts\":{\"api\":\"None\",\"task\":\"\",\"init\":false,\"full\":false," +
                   "\"filter\":[],\"args\":[],\"command\":[]}}";
        Console.WriteLine($"R<{json}>R");
        Console.Out.Flush();
    }

    public static void WriteFile(string? path, string sn, string station, string model, string mode,
        bool ok, string content)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var full = Path.IsPathRooted(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var text = new StringBuilder();
            text.AppendLine($"SN={sn}");
            text.AppendLine($"Station={station}");
            text.AppendLine($"Model={model}");
            text.AppendLine($"Mode={mode}");
            text.AppendLine($"Time={DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            text.AppendLine($"Result={(ok ? "PASS" : "FAIL")}");
            text.AppendLine($"Content={content}");
            text.AppendLine("Note=MES/SN 由 etest 平台负责，本程序不参与上报与校验");
            File.WriteAllText(full, text.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"[结果] 已写 {full}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[警告] 结果文件写入失败：{ex.Message}");
        }
    }

    public static string Esc(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
}
