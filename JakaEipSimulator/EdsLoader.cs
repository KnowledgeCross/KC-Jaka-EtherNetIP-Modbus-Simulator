using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace JakaEipSimulator;

/// <summary>
/// 读取 EDS 的装配成员顺序，得到 DI/DO/AI/AO 在 492 字节（或该文件声明的长度）里的位置。
/// 名称里的序号按 0 起算，画面上加 1。成员在装配里的先后就是字节顺序，不按序号重排。
/// </summary>
public static class EdsLoader
{
    private static readonly Regex ParamRegex = new(
        @"Param(\d+)\s*=\s*[^;]*?""([^""]*)""",
        RegexOptions.Compiled);

    private static readonly Regex AssemblyRegex = new(
        @"Assem(\d+)\s*=\s*""[^""]*""\s*,\s*,\s*(\d+)\s*,([\s\S]*?);",
        RegexOptions.Compiled);

    private static readonly Regex MemberRegex = new(
        @"(\d+)\s*,\s*Param(\d+)",
        RegexOptions.Compiled);

    private static readonly Regex DiRangeRegex = new(@"DI\s*(\d+)\s*-\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex DoRangeRegex = new(@"DO\s*(\d+)\s*-\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AiIntRegex = new(@"AI_INT\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AiFloatRegex = new(@"AI_FLOAT\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AoIntRegex = new(@"AO_INT\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AoFloatRegex = new(@"AO_FLOAT\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static EdsProfile LoadEmbedded()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("JakaEipSimulator.JAKA_CAB.eds")
            ?? throw new InvalidOperationException(UiText.EdsFailed("JAKA_CAB.eds"));
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd(), "JAKA_CAB.eds", null);
    }

    public static EdsProfile LoadFile(string path)
    {
        var text = File.ReadAllText(path);
        return Parse(text, Path.GetFileName(path), path);
    }

    public static EdsProfile Parse(string text, string displayName, string? sourcePath)
    {
        var names = new Dictionary<int, string>();
        foreach (Match match in ParamRegex.Matches(text))
        {
            if (int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                names[id] = match.Groups[2].Value;
        }

        var assemblies = new Dictionary<string, AssemblyImage>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AssemblyRegex.Matches(text))
        {
            var key = "Assem" + match.Groups[1].Value;
            if (!int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size))
                continue;
            var members = new List<(int Bits, int Param)>();
            foreach (Match member in MemberRegex.Matches(match.Groups[3].Value))
            {
                members.Add((
                    int.Parse(member.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(member.Groups[2].Value, CultureInfo.InvariantCulture)));
            }

            assemblies[key] = new AssemblyImage(size, members);
        }

        var (outputName, inputName, path) = ReadConnection(text);
        if (!assemblies.TryGetValue(outputName, out var output))
            throw new InvalidOperationException(UiText.EdsFailed(outputName));
        if (!assemblies.TryGetValue(inputName, out var input))
            throw new InvalidOperationException(UiText.EdsFailed(inputName));

        var di = Empty(EdsProfile.DigitalCount);
        var dout = Empty(EdsProfile.DigitalCount);
        var ai = Empty(EdsProfile.AnalogCount);
        var ao = Empty(EdsProfile.AnalogCount);
        Place(output, names, di, ai, output.Size, isOutput: true);
        Place(input, names, dout, ao, input.Size, isOutput: false);

        var missing = new List<string>();
        CollectMissing(missing, "DI", di);
        CollectMissing(missing, "DO", dout);
        CollectMissing(missing, "AI", ai);
        CollectMissing(missing, "AO", ao);

        return new EdsProfile(displayName, sourcePath, path, output.Size, input.Size, di, dout, ai, ao, missing);
    }

    /// <summary>按装配成员出现的顺序累加位偏移。AI 20/21 和浮点 39–42 在 JAKA EDS 里就不是按序号排的。</summary>
    private static void Place(
        AssemblyImage image,
        Dictionary<int, string> names,
        int[] digital,
        int[] analog,
        int sizeBytes,
        bool isOutput)
    {
        var bit = 0;
        foreach (var member in image.Members)
        {
            if (names.TryGetValue(member.Param, out var name))
                Assign(name, bit, member.Bits, digital, analog, sizeBytes, isOutput);
            bit += member.Bits;
        }
    }

    private static void Assign(
        string name,
        int bitOffset,
        int bitSize,
        int[] digital,
        int[] analog,
        int sizeBytes,
        bool isOutput)
    {
        var range = (isOutput ? DiRangeRegex : DoRangeRegex).Match(name);
        if (range.Success)
        {
            int start = int.Parse(range.Groups[1].Value, CultureInfo.InvariantCulture);
            int end = int.Parse(range.Groups[2].Value, CultureInfo.InvariantCulture);
            for (var index = start; index <= end && index - start < bitSize; index++)
            {
                if (index < 0 || index >= digital.Length)
                    continue;
                var absolute = bitOffset + (index - start);
                if (absolute / 8 < sizeBytes)
                    digital[index] = absolute;
            }

            return;
        }

        if (TryAnalog(name, isOutput, out var index0, out var isFloat))
        {
            var slot = (isFloat ? EdsProfile.IntegerCount : 0) + index0;
            if (slot < 0 || slot >= analog.Length)
                return;
            if (bitSize < 32 || bitOffset % 8 != 0)
                return;
            var byteOffset = bitOffset / 8;
            if (byteOffset + 4 <= sizeBytes)
                analog[slot] = byteOffset;
        }
    }

    private static bool TryAnalog(string name, bool isOutput, out int index, out bool isFloat)
    {
        var match = isOutput ? AiIntRegex.Match(name) : AoIntRegex.Match(name);
        if (match.Success)
        {
            index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            isFloat = false;
            return true;
        }

        match = isOutput ? AiFloatRegex.Match(name) : AoFloatRegex.Match(name);
        if (match.Success)
        {
            index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            isFloat = true;
            return true;
        }

        index = -1;
        isFloat = false;
        return false;
    }

    private static (string Output, string Input, byte[] Path) ReadConnection(string text)
    {
        var exclusive = text.IndexOf("Exclusive Owner", StringComparison.OrdinalIgnoreCase);
        var start = exclusive < 0 ? -1 : text.LastIndexOf("Connection", exclusive, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
            return ("Assem1", "Assem2", EdsProfile.DefaultPath);

        var end = text.IndexOf(';', exclusive < 0 ? start : exclusive);
        if (end < 0)
            end = text.Length;
        var block = text[start..end];
        var assems = Regex.Matches(block, @"Assem\d+");
        var output = assems.Count > 0 ? assems[0].Value : "Assem1";
        var input = assems.Count > 1 ? assems[1].Value : "Assem2";
        var pathMatch = Regex.Match(block, @"""((?:[0-9A-Fa-f]{2}\s+)+[0-9A-Fa-f]{2})""");
        if (!pathMatch.Success)
            return (output, input, EdsProfile.DefaultPath);

        var bytes = pathMatch.Groups[1].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => byte.Parse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .ToArray();
        return (output, input, bytes.Length == 0 ? EdsProfile.DefaultPath : bytes);
    }

    private static void CollectMissing(List<string> missing, string kind, int[] map)
    {
        for (var i = 0; i < map.Length; i++)
        {
            if (map[i] < 0)
                missing.Add(kind + (i + 1).ToString("00", CultureInfo.InvariantCulture));
        }
    }

    private static int[] Empty(int count)
    {
        var values = new int[count];
        Array.Fill(values, -1);
        return values;
    }

    private readonly record struct AssemblyImage(int Size, List<(int Bits, int Param)> Members);
}
