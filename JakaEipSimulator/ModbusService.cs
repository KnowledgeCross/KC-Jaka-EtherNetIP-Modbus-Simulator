using System.IO;
using System.Net;
using System.Net.Sockets;

namespace JakaEipSimulator;

/// <summary>
/// Modbus TCP。主站按附录四去读写控制柜；从站在同一套功能码上应答，起始地址由界面给出。
/// 套接字只在后台线程上收发。界面线程只改内存里的 DI/AI，避免和轮询抢一条连接。
/// </summary>
public sealed class ModbusService : IDisposable
{
    private readonly object _lock = new();
    private readonly bool[] _di = new bool[ModbusMap.DigitalCount];
    private readonly bool[] _dout = new bool[ModbusMap.DigitalCount];
    private readonly ushort[] _ai = new ushort[ModbusMap.AnalogRegisters];
    private readonly ushort[] _ao = new ushort[ModbusMap.AnalogRegisters];

    private TcpClient? _client;
    private TcpListener? _listener;
    private Thread? _thread;
    private int _stop;
    private int _transaction;
    private DateTime _last;
    private bool _live;
    private string? _fault;
    private string? _lastNotice;

    private byte _unit = 1;
    private int _pollMs = 100;
    private int _diAddress = ModbusMap.DiCoil;
    private int _doAddress = ModbusMap.DoDiscrete;
    private int _aiAddress = ModbusMap.AiHolding;
    private int _aoAddress = ModbusMap.AoInput;

    public bool IsConnected { get; private set; }

    public void SetDi(int number, bool on)
    {
        if (number < 1 || number > ModbusMap.DigitalCount)
            return;
        lock (_lock)
            _di[number - 1] = on;
    }

    public void ClearDi()
    {
        lock (_lock)
            Array.Clear(_di);
    }

    public void SetAi(int number, AnalogKind kind, int intValue, float floatValue)
    {
        if (number < 1 || number > ModbusMap.AnalogCount)
            return;
        lock (_lock)
            ModbusMap.WriteValue(_ai, ModbusMap.RegisterIndex(number), kind, intValue, floatValue);
    }

    public void ClearAi()
    {
        lock (_lock)
            Array.Clear(_ai);
    }

    public bool[] CopyDi()
    {
        lock (_lock)
            return (bool[])_di.Clone();
    }

    public ModbusSnapshot Read()
    {
        lock (_lock)
        {
            return new ModbusSnapshot
            {
                DigitalOut = (bool[])_dout.Clone(),
                AnalogOut = (ushort[])_ao.Clone(),
                Last = _last,
                Live = _live
            };
        }
    }

    /// <summary>连接断了才取走。协议异常留在日志里，不拆连接。</summary>
    public string? ConsumeFault()
    {
        lock (_lock)
        {
            var fault = _fault;
            _fault = null;
            return fault;
        }
    }

    public void ConnectMaster(string robotIp, string localIp, int port, int unitId, int pollMs, Action<string>? log)
    {
        Stop();
        _unit = (byte)unitId;
        _pollMs = Math.Clamp(pollMs, 20, 1000);
        _diAddress = ModbusMap.DiCoil;
        _doAddress = ModbusMap.DoDiscrete;
        _aiAddress = ModbusMap.AiHolding;
        _aoAddress = ModbusMap.AoInput;
        ResetIoFlags();

        var tcp = new TcpClient(new IPEndPoint(IPAddress.Parse(localIp), 0));
        tcp.NoDelay = true;
        tcp.ReceiveTimeout = 2000;
        tcp.SendTimeout = 2000;
        tcp.Connect(IPAddress.Parse(robotIp), port);
        _client = tcp;
        Interlocked.Exchange(ref _stop, 0);
        IsConnected = true;
        _thread = new Thread(() => MasterLoop(log)) { IsBackground = true, Name = "ModbusMaster" };
        _thread.Start();
    }

    public void Listen(string localIp, int port, int unitId, int diAddress, int doAddress, int aiAddress, int aoAddress, Action<string>? log)
    {
        Stop();
        _unit = (byte)unitId;
        _diAddress = diAddress;
        _doAddress = doAddress;
        _aiAddress = aiAddress;
        _aoAddress = aoAddress;
        ResetIoFlags();

        var listener = new TcpListener(IPAddress.Parse(localIp), port);
        listener.Start();
        _listener = listener;
        Interlocked.Exchange(ref _stop, 0);
        IsConnected = true;
        _thread = new Thread(() => AcceptLoop(log)) { IsBackground = true, Name = "ModbusSlave" };
        _thread.Start();
    }

    public void Disconnect() => Stop();

    public void Dispose() => Stop();

    private void ResetIoFlags()
    {
        lock (_lock)
        {
            Array.Clear(_dout);
            Array.Clear(_ao);
            _last = DateTime.MinValue;
            _live = false;
            _fault = null;
            _lastNotice = null;
        }
    }

    private void Stop()
    {
        Interlocked.Exchange(ref _stop, 1);
        try { _client?.Close(); } catch { /* 关闭时对方可能已经先断了。 */ }
        try { _listener?.Stop(); } catch { /* 同上。 */ }
        _client = null;
        _listener = null;
        IsConnected = false;
    }

    private void MasterLoop(Action<string>? log)
    {
        try
        {
            while (Volatile.Read(ref _stop) == 0)
            {
                var started = Environment.TickCount64;
                try
                {
                    ExchangeOnce();
                    lock (_lock)
                    {
                        _last = DateTime.Now;
                        _live = true;
                    }
                }
                catch (ModbusProtocolException ex)
                {
                    Notice(log, UiText.ModbusRejected(ex.Code));
                }

                var left = _pollMs - (int)(Environment.TickCount64 - started);
                if (left > 0 && Volatile.Read(ref _stop) == 0)
                    Thread.Sleep(left);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            if (Volatile.Read(ref _stop) == 0)
                Fail(ex.Message);
        }
        catch (Exception ex)
        {
            if (Volatile.Read(ref _stop) == 0)
                Fail(ex.Message);
        }
    }

    /// <summary>先把当前 DI/AI 写进去，再读 DO/AO。控制柜重启后下一轮仍能看到现在的值。</summary>
    private void ExchangeOnce()
    {
        bool[] di;
        ushort[] ai;
        lock (_lock)
        {
            di = (bool[])_di.Clone();
            ai = (ushort[])_ai.Clone();
        }

        var stream = _client?.GetStream() ?? throw new IOException("closed");
        WriteCoils(stream, (ushort)_diAddress, di);
        WriteRegisters(stream, (ushort)_aiAddress, ai);
        var dout = ReadBits(stream, 0x02, (ushort)_doAddress, ModbusMap.DigitalCount);
        var ao = ReadRegisters(stream, 0x04, (ushort)_aoAddress, ModbusMap.AnalogRegisters);
        lock (_lock)
        {
            Array.Copy(dout, _dout, dout.Length);
            Array.Copy(ao, _ao, ao.Length);
        }
    }

    private void AcceptLoop(Action<string>? log)
    {
        try
        {
            while (Volatile.Read(ref _stop) == 0 && _listener != null)
            {
                var client = _listener.AcceptTcpClient();
                client.NoDelay = true;
                var remote = client.Client.RemoteEndPoint?.ToString() ?? "";
                Notice(log, UiText.ModbusClientIn(remote));
                var worker = new Thread(() => Serve(client)) { IsBackground = true, Name = "ModbusClient" };
                worker.Start();
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            if (Volatile.Read(ref _stop) == 0)
                Fail(ex.Message);
        }
    }

    private void Serve(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var header = new byte[7];
            try
            {
                while (Volatile.Read(ref _stop) == 0)
                {
                    if (!ReadExact(stream, header, 7))
                        break;
                    int length = (header[4] << 8) | header[5];
                    if (length < 2 || length > 260)
                        break;
                    var pdu = new byte[length - 1];
                    if (!ReadExact(stream, pdu, pdu.Length))
                        break;

                    var response = HandleSlave(header[6], pdu);
                    WriteFrame(stream, (ushort)((header[0] << 8) | header[1]), header[6], response);
                    lock (_lock)
                    {
                        _last = DateTime.Now;
                        _live = true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
            {
                // 主站关掉连接是正常的，继续等下一次接入。
            }
        }
    }

    private byte[] HandleSlave(byte unit, byte[] pdu)
    {
        byte function = pdu[0];
        if (unit != _unit)
            return Exception(function, 0x0A);

        try
        {
            return function switch
            {
                0x01 => ReadSlaveBits(pdu, coils: true),
                0x02 => ReadSlaveBits(pdu, coils: false),
                0x03 => ReadSlaveRegisters(pdu, holding: true),
                0x04 => ReadSlaveRegisters(pdu, holding: false),
                0x05 => WriteSlaveCoil(pdu),
                0x06 => WriteSlaveRegister(pdu),
                0x0F => WriteSlaveCoils(pdu),
                0x10 => WriteSlaveRegisters(pdu),
                _ => Exception(function, 0x01)
            };
        }
        catch (ModbusProtocolException ex)
        {
            return Exception(function, ex.Code);
        }
    }

    /// <summary>DI 和 DO 在线圈、离散输入两块里都放一份，控制柜用 01 或 02 都能读到。</summary>
    private byte[] ReadSlaveBits(byte[] pdu, bool coils)
    {
        // 线圈和离散输入放同一份 DI/DO，功能码 01 和 02 都能读。
        _ = coils;
        var (start, count) = ReadRange(pdu, 2000);
        var packed = new byte[(count + 7) / 8];
        lock (_lock)
        {
            for (var i = 0; i < count; i++)
            {
                int address = start + i;
                bool on = coils
                    ? BitAt(address, _diAddress, _di) || BitAt(address, _doAddress, _dout)
                    : BitAt(address, _diAddress, _di) || BitAt(address, _doAddress, _dout);
                if (on)
                    packed[i / 8] |= (byte)(1 << (i % 8));
            }
        }

        var response = new byte[2 + packed.Length];
        response[0] = pdu[0];
        response[1] = (byte)packed.Length;
        Buffer.BlockCopy(packed, 0, response, 2, packed.Length);
        return response;
    }

    private byte[] ReadSlaveRegisters(byte[] pdu, bool holding)
    {
        // 保持寄存器和输入寄存器放的是同一份 AI/AO，功能码 03 和 04 结果相同。
        _ = holding;
        var (start, count) = ReadRange(pdu, 125);
        var response = new byte[2 + count * 2];
        response[0] = pdu[0];
        response[1] = (byte)(count * 2);
        lock (_lock)
        {
            for (var i = 0; i < count; i++)
            {
                ushort value = ValueAt(start + i);
                response[2 + i * 2] = (byte)(value >> 8);
                response[3 + i * 2] = (byte)value;
            }
        }

        return response;
    }

    /// <summary>地址落在 AI 块就取 AI，落在 AO 块就取 AO。两块之外读作 0。</summary>
    private ushort ValueAt(int address)
    {
        var ai = RegisterAt(address, _aiAddress, _ai, out var inAi);
        if (inAi)
            return ai;
        var ao = RegisterAt(address, _aoAddress, _ao, out var inAo);
        return inAo ? ao : (ushort)0;
    }

    private byte[] WriteSlaveCoil(byte[] pdu)
    {
        if (pdu.Length < 5)
            throw new ModbusProtocolException(0x03);
        int address = (pdu[1] << 8) | pdu[2];
        int raw = (pdu[3] << 8) | pdu[4];
        if (raw != 0xFF00 && raw != 0x0000)
            throw new ModbusProtocolException(0x03);
        EnsureOutput(address, 1, _doAddress, ModbusMap.DigitalCount);
        ApplyCoil(address, raw == 0xFF00);
        return pdu.Take(5).ToArray();
    }

    private byte[] WriteSlaveCoils(byte[] pdu)
    {
        var (start, count) = ReadRange(pdu, 1968);
        int bytes = (count + 7) / 8;
        if (pdu.Length < 6 + bytes || pdu[5] != bytes)
            throw new ModbusProtocolException(0x03);
        EnsureOutput(start, count, _doAddress, ModbusMap.DigitalCount);
        for (var i = 0; i < count; i++)
        {
            bool on = (pdu[6 + i / 8] & (1 << (i % 8))) != 0;
            ApplyCoil(start + i, on);
        }

        return new[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
    }

    private byte[] WriteSlaveRegister(byte[] pdu)
    {
        if (pdu.Length < 5)
            throw new ModbusProtocolException(0x03);
        int address = (pdu[1] << 8) | pdu[2];
        ushort value = (ushort)((pdu[3] << 8) | pdu[4]);
        EnsureOutput(address, 1, _aoAddress, ModbusMap.AnalogRegisters);
        ApplyRegister(address, value);
        return pdu.Take(5).ToArray();
    }

    private byte[] WriteSlaveRegisters(byte[] pdu)
    {
        var (start, count) = ReadRange(pdu, 123);
        if (pdu.Length < 6 + count * 2 || pdu[5] != count * 2)
            throw new ModbusProtocolException(0x03);
        EnsureOutput(start, count, _aoAddress, ModbusMap.AnalogRegisters);
        for (var i = 0; i < count; i++)
        {
            ushort value = (ushort)((pdu[6 + i * 2] << 8) | pdu[7 + i * 2]);
            ApplyRegister(start + i, value);
        }

        return new[] { pdu[0], pdu[1], pdu[2], pdu[3], pdu[4] };
    }

    /// <summary>整段都必须落在 DO 或 AO 上，避免写到一半才发现地址越界。</summary>
    private static void EnsureOutput(int start, int count, int origin, int length)
    {
        if (start < origin || start + count > origin + length)
            throw new ModbusProtocolException(0x02);
    }

    /// <summary>控制柜写过来的是它的 DO，只接受落在 DO 起始地址上的线圈。</summary>
    private void ApplyCoil(int address, bool on)
    {
        int index = address - _doAddress;
        if (index < 0 || index >= ModbusMap.DigitalCount)
            throw new ModbusProtocolException(0x02);
        lock (_lock)
            _dout[index] = on;
    }

    private void ApplyRegister(int address, ushort value)
    {
        int index = address - _aoAddress;
        if (index < 0 || index >= ModbusMap.AnalogRegisters)
            throw new ModbusProtocolException(0x02);
        lock (_lock)
            _ao[index] = value;
    }

    private static bool BitAt(int address, int start, bool[] values)
    {
        int index = address - start;
        return index >= 0 && index < values.Length && values[index];
    }

    private static ushort RegisterAt(int address, int start, ushort[] values, out bool inside)
    {
        int index = address - start;
        inside = index >= 0 && index < values.Length;
        return inside ? values[index] : (ushort)0;
    }

    private void WriteCoils(NetworkStream stream, ushort start, bool[] bits)
    {
        var packed = ModbusMap.PackBits(bits, 0, bits.Length);
        var pdu = new byte[6 + packed.Length];
        pdu[0] = 0x0F;
        pdu[1] = (byte)(start >> 8);
        pdu[2] = (byte)start;
        pdu[3] = (byte)(bits.Length >> 8);
        pdu[4] = (byte)bits.Length;
        pdu[5] = (byte)packed.Length;
        Buffer.BlockCopy(packed, 0, pdu, 6, packed.Length);
        Transact(stream, pdu);
    }

    private void WriteRegisters(NetworkStream stream, ushort start, ushort[] registers)
    {
        var pdu = new byte[6 + registers.Length * 2];
        pdu[0] = 0x10;
        pdu[1] = (byte)(start >> 8);
        pdu[2] = (byte)start;
        pdu[3] = (byte)(registers.Length >> 8);
        pdu[4] = (byte)registers.Length;
        pdu[5] = (byte)(registers.Length * 2);
        for (var i = 0; i < registers.Length; i++)
        {
            pdu[6 + i * 2] = (byte)(registers[i] >> 8);
            pdu[7 + i * 2] = (byte)registers[i];
        }

        Transact(stream, pdu);
    }

    private bool[] ReadBits(NetworkStream stream, byte function, ushort start, int count)
    {
        var response = Transact(stream, new[]
        {
            function, (byte)(start >> 8), (byte)start, (byte)(count >> 8), (byte)count
        });
        int bytes = response.Length > 1 ? response[1] : 0;
        if (response.Length < 2 + bytes)
            throw new IOException("short");
        var data = new byte[bytes];
        Buffer.BlockCopy(response, 2, data, 0, bytes);
        var bits = new bool[count];
        ModbusMap.UnpackBits(data, bits, count);
        return bits;
    }

    private ushort[] ReadRegisters(NetworkStream stream, byte function, ushort start, int count)
    {
        var response = Transact(stream, new[]
        {
            function, (byte)(start >> 8), (byte)start, (byte)(count >> 8), (byte)count
        });
        int bytes = response.Length > 1 ? response[1] : 0;
        if (bytes != count * 2 || response.Length < 2 + bytes)
            throw new IOException("short");
        var registers = new ushort[count];
        for (var i = 0; i < count; i++)
            registers[i] = (ushort)((response[2 + i * 2] << 8) | response[3 + i * 2]);
        return registers;
    }

    private byte[] Transact(NetworkStream stream, byte[] pdu)
    {
        ushort tx = (ushort)Interlocked.Increment(ref _transaction);
        WriteFrame(stream, tx, _unit, pdu);
        var header = new byte[7];
        if (!ReadExact(stream, header, 7))
            throw new IOException("closed");
        int length = (header[4] << 8) | header[5];
        if (length < 2 || length > 260)
            throw new IOException("length");
        var body = new byte[length - 1];
        if (!ReadExact(stream, body, body.Length))
            throw new IOException("closed");
        if (body.Length > 1 && (body[0] & 0x80) != 0)
            throw new ModbusProtocolException(body.Length > 1 ? body[1] : (byte)0);
        return body;
    }

    private static void WriteFrame(NetworkStream stream, ushort transaction, byte unit, byte[] pdu)
    {
        int length = 1 + pdu.Length;
        var frame = new byte[7 + pdu.Length];
        frame[0] = (byte)(transaction >> 8);
        frame[1] = (byte)transaction;
        frame[4] = (byte)(length >> 8);
        frame[5] = (byte)length;
        frame[6] = unit;
        Buffer.BlockCopy(pdu, 0, frame, 7, pdu.Length);
        stream.Write(frame, 0, frame.Length);
    }

    private static bool ReadExact(NetworkStream stream, byte[] buffer, int count)
    {
        var got = 0;
        while (got < count)
        {
            int n = stream.Read(buffer, got, count - got);
            if (n <= 0)
                return false;
            got += n;
        }

        return true;
    }

    private static (int Start, int Count) ReadRange(byte[] pdu, int maxCount)
    {
        if (pdu.Length < 5)
            throw new ModbusProtocolException(0x03);
        int start = (pdu[1] << 8) | pdu[2];
        int count = (pdu[3] << 8) | pdu[4];
        if (count < 1 || count > maxCount || start + count > 65536)
            throw new ModbusProtocolException(0x03);
        return (start, count);
    }

    private static byte[] Exception(byte function, byte code) => new[] { (byte)(function | 0x80), code };

    private void Notice(Action<string>? log, string message)
    {
        lock (_lock)
        {
            if (message == _lastNotice)
                return;
            _lastNotice = message;
        }

        log?.Invoke(message);
    }

    private void Fail(string message)
    {
        lock (_lock)
            _fault = message;
        IsConnected = false;
    }
}

/// <summary>控制柜按 Modbus 异常码拒绝。Code 是异常字节，例如 2 表示地址非法。</summary>
public sealed class ModbusProtocolException : Exception
{
    public ModbusProtocolException(byte code) : base(code.ToString())
    {
        Code = code;
    }

    public byte Code { get; }
}
