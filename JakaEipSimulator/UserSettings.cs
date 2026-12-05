using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;

namespace JakaEipSimulator;

/// <summary>记住上次使用的 IP、周期和接收方式。不记住 DI 电平，避免程序一打开就把旧电平发给机器人。</summary>
public sealed class UserSettings
{
    public string TargetIp { get; set; } = "10.10.10.10";

    public int RpiMs { get; set; } = JakaCabMap.RpiDefaultMs;

    /// <summary>旧版本用过。保留是为了旧的 settings.json 还能读。</summary>
    public int ReceiveModeIndex { get; set; }

    /// <summary>发出 ForwardOpen 和 UDP 的本机网卡。空字符串表示下次启动时自动选同网段地址。</summary>
    public string LocalIp { get; set; } = "";

    /// <summary>控制柜返回组播地址时，在所选网卡上加入该组。参照工具默认勾选。</summary>
    public bool JoinMulticast { get; set; } = true;

    /// <summary>界面语言。zh 为中文，ja 为日文。旧的 settings.json 没有这项时仍是中文。</summary>
    public string Language { get; set; } = "zh";

    /// <summary>上次选择的 EDS。空字符串表示用程序内置的 JAKA_CAB.eds。</summary>
    public string EdsPath { get; set; } = "";

    /// <summary>eip 或 modbus。旧的 settings.json 没有这项时仍走 EtherNet/IP。</summary>
    public string Protocol { get; set; } = "eip";

    /// <summary>master 或 slave。只在 Modbus 下使用。</summary>
    public string ModbusRole { get; set; } = "master";

    public int ModbusPort { get; set; } = 502;

    public int ModbusUnitId { get; set; } = 1;

    public int ModbusPollMs { get; set; } = 100;

    /// <summary>从站时控制柜要填的起始地址。主站不用，主站固定按附录四。</summary>
    public int ModbusDiAddress { get; set; } = 0;

    public int ModbusDoAddress { get; set; } = 128;

    public int ModbusAiAddress { get; set; } = 0;

    public int ModbusAoAddress { get; set; } = 96;

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "JakaEipSimulator",
        "settings.json");

    public static UserSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return new UserSettings();
            var loaded = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(FilePath));
            return loaded ?? new UserSettings();
        }
        catch
        {
            return new UserSettings();
        }
    }

    public void Save()
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>本机已启用的 IPv4，不含回环。</summary>
    public static string[] ListLocalIpv4()
    {
        var locals = new List<string>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var uni in nic.GetIPProperties().UnicastAddresses)
            {
                if (uni.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                var text = uni.Address.ToString();
                if (!locals.Contains(text))
                    locals.Add(text);
            }
        }

        return locals.ToArray();
    }

    /// <summary>优先用上次选的地址；否则选和机器人同一 /24 的网卡。</summary>
    public static string PickLocalIp(string targetIp, string? saved, IReadOnlyList<string> locals)
    {
        if (!string.IsNullOrWhiteSpace(saved) && locals.Contains(saved))
            return saved;

        var prefix = SubnetPrefix(targetIp);
        if (prefix != null)
        {
            foreach (var local in locals)
            {
                if (SubnetPrefix(local) == prefix)
                    return local;
            }
        }

        return locals.Count > 0 ? locals[0] : "";
    }

    /// <summary>列出本机已启用的 IPv4，并标出与目标同一 /24 的地址。</summary>
    public static string DescribeLocalAddresses(string targetIp)
    {
        var locals = new List<string>();
        bool sameSubnet = false;
        string? targetPrefix = SubnetPrefix(targetIp);

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (var uni in nic.GetIPProperties().UnicastAddresses)
            {
                if (uni.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                string text = uni.Address.ToString();
                bool match = targetPrefix != null && SubnetPrefix(text) == targetPrefix;
                if (match)
                    sameSubnet = true;
                locals.Add(match ? text + UiText.SameSubnetMark : text);
            }
        }

        if (locals.Count == 0)
            return UiText.NoNic;

        string joined = string.Join(UiText.ListSeparator, locals);
        if (!sameSubnet && targetPrefix != null)
            joined += UiText.NoSameSubnet;
        return joined;
    }

    private static string? SubnetPrefix(string ip)
    {
        if (!IPAddress.TryParse(ip, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
            return null;
        var bytes = address.GetAddressBytes();
        return $"{bytes[0]}.{bytes[1]}.{bytes[2]}";
    }
}
