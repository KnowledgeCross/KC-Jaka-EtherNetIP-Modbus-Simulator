using System.Globalization;
using System.Text;

namespace JakaEipSimulator;

/// <summary>
/// JAKA App 1.7.2 手册附录四的 Modbus I/O 地址。数字是协议地址，从 0 起算，不是 40001 这种 PLC 编号。
/// 线圈和离散输入、保持寄存器和输入寄存器是四块不同的空间，地址数字重复并不冲突。
/// 名称按机器人画面：DI/AI 由外部写入，DO/AO 由控制柜给出。手册里「对 PLC 的类型」是反过来的。
/// </summary>
public static class ModbusMap
{
    public const int DigitalCount = 128;
    public const int AnalogCount = 64;
    public const int UnsignedCount = 16;
    public const int SignedCount = 16;

    /// <summary>16 个无符号 + 16 个有符号 + 32 个浮点 × 2 个寄存器。</summary>
    public const int AnalogRegisters = 96;

    /// <summary>DI1 起，功能码 01/05/15，线圈。</summary>
    public const ushort DiCoil = 40;

    /// <summary>DO1 起，功能码 02，离散输入，只读。</summary>
    public const ushort DoDiscrete = 8;

    /// <summary>AI01 起，功能码 03/16，保持寄存器。</summary>
    public const ushort AiHolding = 100;

    /// <summary>AO01 起，功能码 04，输入寄存器，只读。</summary>
    public const ushort AoInput = 96;

    public static AnalogKind KindOf(int number)
    {
        if (number <= UnsignedCount)
            return AnalogKind.UInt16;
        if (number <= UnsignedCount + SignedCount)
            return AnalogKind.Int16;
        return AnalogKind.Float;
    }

    /// <summary>画面编号在 96 个寄存器块里的下标。浮点占两个，返回的是高字的位置。</summary>
    public static int RegisterIndex(int number)
    {
        if (number <= UnsignedCount)
            return number - 1;
        if (number <= UnsignedCount + SignedCount)
            return UnsignedCount + (number - UnsignedCount - 1);
        return UnsignedCount + SignedCount + (number - UnsignedCount - SignedCount - 1) * 2;
    }

    public static void WriteValue(ushort[] registers, int index, AnalogKind kind, int intValue, float floatValue)
    {
        if (kind == AnalogKind.Float)
        {
            // 手册写的是大端显示：高位寄存器在前。1.0 是 0x3F80 然后 0x0000。
            int bits = BitConverter.SingleToInt32Bits(floatValue);
            registers[index] = (ushort)(bits >> 16);
            registers[index + 1] = (ushort)(bits & 0xFFFF);
            return;
        }

        registers[index] = kind == AnalogKind.Int16 ? (ushort)(short)intValue : (ushort)intValue;
    }

    public static int ReadInteger(ushort[] registers, int index, AnalogKind kind)
    {
        return kind == AnalogKind.Int16 ? (short)registers[index] : registers[index];
    }

    public static float ReadFloat(ushort[] registers, int index)
    {
        int bits = (registers[index] << 16) | registers[index + 1];
        return BitConverter.Int32BitsToSingle(bits);
    }

    /// <summary>Modbus 位打包：一个字节里最低位是这段的第一路。</summary>
    public static byte[] PackBits(bool[] bits, int offset, int count)
    {
        var data = new byte[(count + 7) / 8];
        for (var i = 0; i < count; i++)
        {
            if (bits[offset + i])
                data[i / 8] |= (byte)(1 << (i % 8));
        }

        return data;
    }

    public static void UnpackBits(byte[] data, bool[] target, int count)
    {
        for (var i = 0; i < count; i++)
            target[i] = i / 8 < data.Length && (data[i / 8] & (1 << (i % 8))) != 0;
    }

    public static string FormatBits(bool[] bits)
    {
        var bytes = PackBits(bits, 0, bits.Length);
        var text = new StringBuilder(bytes.Length * 3);
        for (var i = 0; i < bytes.Length; i++)
        {
            if (i > 0)
                text.Append(' ');
            text.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    public static bool RangesOverlap(int startA, int lengthA, int startB, int lengthB)
    {
        return startA < startB + lengthB && startB < startA + lengthA;
    }

    public static bool RangeFits(int start, int length)
    {
        return start >= 0 && length > 0 && start <= 65535 && length <= 65536 - start;
    }
}

/// <summary>主站轮询或从站收到访问之后，界面要刷新的 DO / AO。</summary>
public sealed class ModbusSnapshot
{
    public bool[] DigitalOut { get; init; } = new bool[ModbusMap.DigitalCount];

    public ushort[] AnalogOut { get; init; } = new ushort[ModbusMap.AnalogRegisters];

    public DateTime Last { get; init; }

    /// <summary>主站至少成功读过一次，或从站至少被访问过一次。</summary>
    public bool Live { get; init; }
}
