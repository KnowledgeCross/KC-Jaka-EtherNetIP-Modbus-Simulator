namespace JakaEipSimulator;

/// <summary>
/// 从一份 EDS 里算出的画面映射。画面编号固定：DI/DO 1–64，AI/AO 1–24 整数、25–48 浮点。
/// 数组下标 0 是画面上的第 1 路。负数表示这份 EDS 里没有这一路。
/// </summary>
public sealed class EdsProfile
{
    public const int DigitalCount = 64;
    public const int AnalogCount = 48;
    public const int IntegerCount = 24;

    /// <summary>JAKA_CAB.eds 里 Exclusive Owner 的连接路径。解析失败时用它，避免连不上已经验证过的控制柜。</summary>
    public static readonly byte[] DefaultPath = [0x20, 0x04, 0x24, 0x66, 0x2C, 0x64, 0x2C, 0x65];

    public EdsProfile(
        string displayName,
        string? sourcePath,
        byte[] connectionPath,
        int outputBytes,
        int inputBytes,
        int[] diBit,
        int[] doBit,
        int[] aiByte,
        int[] aoByte,
        IReadOnlyList<string> missing)
    {
        DisplayName = displayName;
        SourcePath = sourcePath;
        ConnectionPath = connectionPath;
        OutputBytes = outputBytes;
        InputBytes = inputBytes;
        DiBit = diBit;
        DoBit = doBit;
        AiByte = aiByte;
        AoByte = aoByte;
        Missing = missing;
    }

    public string DisplayName { get; }

    /// <summary>用户选的文件。内置 EDS 没有路径。</summary>
    public string? SourcePath { get; }

    public byte[] ConnectionPath { get; }

    public int OutputBytes { get; }

    public int InputBytes { get; }

    public int[] DiBit { get; }

    public int[] DoBit { get; }

    public int[] AiByte { get; }

    public int[] AoByte { get; }

    public IReadOnlyList<string> Missing { get; }

    public bool HasDi(int number) => BitOf(DiBit, number) >= 0;

    public bool HasDo(int number) => BitOf(DoBit, number) >= 0;

    public bool HasAi(int number) => ByteOf(AiByte, number) >= 0;

    public bool HasAo(int number) => ByteOf(AoByte, number) >= 0;

    public int DiBitOf(int number) => BitOf(DiBit, number);

    public int DoBitOf(int number) => BitOf(DoBit, number);

    public int AiByteOf(int number) => ByteOf(AiByte, number);

    public int AoByteOf(int number) => ByteOf(AoByte, number);

    /// <summary>画面 1–24 是整数，25–48 是浮点。</summary>
    public static bool IsFloat(int number) => number > IntegerCount;

    private static int BitOf(int[] map, int number)
    {
        if (number < 1 || number > map.Length)
            return -1;
        return map[number - 1];
    }

    private static int ByteOf(int[] map, int number) => BitOf(map, number);
}
