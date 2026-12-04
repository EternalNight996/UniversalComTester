#if NETFRAMEWORK
using System.Web.Script.Serialization;
#else
using System.Text.Json;
#endif

namespace UniversalComTester.Core;

/// <summary>跨目标框架的 JSON 读写（net48 用 JavaScriptSerializer，net8 用 System.Text.Json）。</summary>
public static class JsonIo
{
    private static readonly string[] Lines = Array.Empty<string>();

#if NETFRAMEWORK
    public static T? Deserialize<T>(string json) where T : class
    {
        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        return ser.Deserialize<T>(Num.StripLineComments(json));
    }

    public static string Serialize<T>(T value)
    {
        var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        return ser.Serialize(value);
    }
#else
    public static T? Deserialize<T>(string json) where T : class =>
        JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true
        });

    public static string Serialize<T>(T value) =>
        JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });
#endif
}
