using System.Buffers.Binary;

namespace JakaEipSimulator;

/// <summary>
/// JAKA_CAB.eds（修订 1.4，2024-03-26）里 Exclusive Owner 连接的固定参数。
/// 控制柜是 EtherNet/IP 适配器（从站），本程序是扫描器（主站）。
/// 连接路径：20 04 24 66 2C 64 2C 65
///   类 0x04 装配对象，配置实例 0x66，O→T 连接点 0x64，T→O 连接点 0x65。
/// </summary>
internal static class JakaCabMap
{
    /// <summary>配置装配实例。EDS 路径字节 0x66，连接数据长度为 0。</summary>
    public const byte ConfigInstance = 0x66;

    /// <summary>
    /// 主站写给控制柜的装配，实例 100。
    /// EDS 里叫 Assem1 “Output Data”，内容是控制柜的 DI 和 AI。
    /// </summary>
    public const byte OutputInstance = 0x64;

    /// <summary>
    /// 控制柜发给主站的装配，实例 101。
    /// EDS 里叫 Assem2 “Input Data”，前段是机器人状态，后面才是 DO 和 AO。
    /// </summary>
    public const byte InputInstance = 0x65;

    /// <summary>两个方向的纯数据长度，都不含 CIP 序列号和 Run/Idle 头。</summary>
    public const int AssemblyLength = 492;

    /// <summary>DI 0–63 位于 O→T 装配的字节 0，共 8 字节。字节 0 的 bit0 是 DI1。</summary>
    public const int DiByteOffset = 0;

    /// <summary>DO 0–63 位于 T→O 装配的字节 288，共 8 字节。字节 288 的 bit0 是 DO1。</summary>
    public const int DoByteOffset = 288;

    public const int IoCount = 64;

    /// <summary>EDS Param234：RPI 允许 2000–1000000 微秒，即 2–1000 毫秒。</summary>
    public const int RpiMinMs = 2;

    public const int RpiMaxMs = 1000;

    public const int RpiDefaultMs = 20;

    /// <summary>界面编号从 1 开始。index0 为 0 时对应 DI1/DO1，落在起始字节的 bit0。</summary>
    public static void WriteBit(byte[] buffer, int byteOffset, int index0, bool on)
    {
        int i = byteOffset + (index0 / 8);
        int bit = index0 % 8;
        if (on)
            buffer[i] |= (byte)(1 << bit);
        else
            buffer[i] &= (byte)~(1 << bit);
    }

    public static bool ReadBit(byte[] buffer, int byteOffset, int index0)
    {
        int i = byteOffset + (index0 / 8);
        if ((uint)i >= (uint)buffer.Length)
            return false;
        return (buffer[i] & (1 << (index0 % 8))) != 0;
    }

    /// <summary>bitIndex 是装配里的绝对位号。DI1 在多数 EDS 里是第 0 位。</summary>
    public static void WriteAbsoluteBit(byte[] buffer, int bitIndex, bool on)
    {
        int i = bitIndex / 8;
        if ((uint)i >= (uint)buffer.Length)
            return;
        int bit = bitIndex % 8;
        if (on)
            buffer[i] |= (byte)(1 << bit);
        else
            buffer[i] &= (byte)~(1 << bit);
    }

    public static bool ReadAbsoluteBit(byte[] buffer, int bitIndex)
    {
        int i = bitIndex / 8;
        if ((uint)i >= (uint)buffer.Length)
            return false;
        return (buffer[i] & (1 << (bitIndex % 8))) != 0;
    }

    public static void WriteInt32(byte[] buffer, int offset, int value)
    {
        if (offset < 0 || offset + 4 > buffer.Length)
            return;
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset, 4), value);
    }

    public static int ReadInt32(byte[] buffer, int offset)
    {
        if (offset < 0 || offset + 4 > buffer.Length)
            return 0;
        return BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(offset, 4));
    }

    public static void WriteFloat(byte[] buffer, int offset, float value)
    {
        if (offset < 0 || offset + 4 > buffer.Length)
            return;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset, 4), value);
    }

    public static float ReadFloat(byte[] buffer, int offset)
    {
        if (offset < 0 || offset + 4 > buffer.Length)
            return 0;
        return BinaryPrimitives.ReadSingleLittleEndian(buffer.AsSpan(offset, 4));
    }

    public static string ToHex(byte[] buffer, int offset, int count)
    {
        if (buffer.Length < offset + count)
            return "—";
        var parts = new string[count];
        for (int i = 0; i < count; i++)
            parts[i] = buffer[offset + i].ToString("X2");
        return string.Join(" ", parts);
    }
}
