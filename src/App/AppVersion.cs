namespace UniversalComTester.App;

/// <summary>版本号集中在这里，标题栏、日志、CLI 横幅统一取用。</summary>
internal static class AppVersion
{
    /// <summary>完整版本串（含预发布后缀）。</summary>
    public const string Full = "v0.2.0-alpha";

    /// <summary>简短版本（不带 v）。</summary>
    public const string Short = "0.2.0";

    /// <summary>构建日期，便于产线核对是不是最新包。</summary>
    public static string BuildDate =>
        System.IO.File.GetLastWriteTime(typeof(AppVersion).Assembly.Location).ToString("yyyy-MM-dd");
}