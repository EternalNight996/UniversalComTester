using Microsoft.Win32;
using UniversalComTester.Core;

namespace UniversalComTester.App;

/// <summary>
/// 端口自动匹配：读 USB 枚举注册表，拿到每个 USB 转串口的 VID / PID / 序列号 / 物理位置，
/// 再按配置里的 PortRule 把"逻辑端口名"绑定到实际 COM 号。
/// 目的：COM 号会随插拔漂移，按设备身份绑定才能保证测对板子。
/// </summary>
public static class PortMatcher
{
    public sealed record UsbSerial(string Port, string Vid, string Pid, string Serial, string Location)
    {
        public string VidPid => $"{Vid}:{Pid}";
        public override string ToString() =>
            $"{Port,-6} VID:PID={VidPid}  SN={Serial}  LOC={Location}";
    }

    private const string UsbEnumKey = @"SYSTEM\CurrentControlSet\Enum\USB";

    /// <summary>枚举本机所有 USB 转串口（COM 号 + 设备身份）。</summary>
    public static List<UsbSerial> Enumerate()
    {
        var list = new List<UsbSerial>();
        try
        {
            using var usb = Registry.LocalMachine.OpenSubKey(UsbEnumKey);
            if (usb is null) return list;

            foreach (var vidPidKeyName in usb.GetSubKeyNames())
            {
                // 只看 VID_xxxx&PID_xxxx（复合设备带 &MI_xx 的用父节点即可）
                if (!vidPidKeyName.StartsWith("VID_", StringComparison.OrdinalIgnoreCase)) continue;

                var parts = vidPidKeyName.Split('&');
                var vid = parts[0].Length > 4 ? parts[0].Substring(4) : "";
                var pid = parts.Length > 1 && parts[1]!.StartsWith("PID_", StringComparison.OrdinalIgnoreCase) ? parts[1]!.Substring(4) : "";

                using var vidPid = usb.OpenSubKey(vidPidKeyName);
                if (vidPid is null) continue;

                foreach (var instance in vidPid.GetSubKeyNames())
                {
                    using var inst = vidPid.OpenSubKey(instance);
                    if (inst is null) continue;

                    using var devParams = inst.OpenSubKey("Device Parameters");
                    var port = devParams?.GetValue("PortName") as string;
                    if (string.IsNullOrWhiteSpace(port) || !port!.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // 有些驱动把 LocationInformation 放在实例键，有些放在 Device Parameters 下
                    var loc = (inst.GetValue("LocationInformation") as string)
                              ?? (devParams?.GetValue("LocationInformation") as string)
                              ?? "";
                    // 序列号：实例名通常就是序列号；无序列号的设备形如 "6&2A3B4C5&0&0000"（端口路径）
                    var serial = instance.Contains('&') ? "" : instance;

                    list.Add(new UsbSerial(port, vid, pid, serial, loc));
                }
            }
        }
        catch
        {
            // 读注册表失败时返回空列表，由上层回退到配置里的固定端口
        }
        return list.OrderBy(x => IntOf(x.Port)).ToList();
    }

    /// <summary>net48 没有 String.Contains(string, StringComparison)，这里补一个。</summary>
    private static bool ContainsIc(string s, string part) =>
        s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

    private static int IntOf(string port) =>
        int.TryParse(new string(port.Where(char.IsDigit).ToArray()), out var n) ? n : int.MaxValue;

    /// <summary>按规则把逻辑名解析成实际 COM 号；没规则的端口原样返回。</summary>
    public static Dictionary<string, string> Resolve(
        IReadOnlyList<PortRule> rules,
        IReadOnlyList<UsbSerial>? detected,
        out List<string> notes)
    {
        notes = new List<string>();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        detected ??= Enumerate();

        foreach (var rule in rules)
        {
            if (string.IsNullOrWhiteSpace(rule.Role)) continue;

            var hit = detected.FirstOrDefault(d =>
                (rule.VidPid is null || d.VidPid.Equals(rule.VidPid, StringComparison.OrdinalIgnoreCase)) &&
                (rule.Serial is null || ContainsIc(d.Serial, rule.Serial)) &&
                (rule.Location is null || ContainsIc(d.Location, rule.Location)));

            if (hit is not null)
            {
                map[rule.Role] = hit.Port;
                notes.Add($"{rule.Role} → {hit.Port}（{hit.VidPid} SN={hit.Serial} LOC={hit.Location}）");
            }
            else
            {
                notes.Add($"{rule.Role} → 未匹配到设备（VID:PID={rule.VidPid ?? "*"} SN={rule.Serial ?? "*"} LOC={rule.Location ?? "*"}），沿用配置值");
            }
        }
        return map;
    }
}
