using System.IO;
using System.Net;
using System.Net.Sockets;

namespace JakaEipSimulator;

/// <summary>
/// 按已经能连上的参照工具（JakaEtherNetIPCore.ps1）自己组包。
/// 控制柜是从站。本类是主站：先在选定网卡上绑定 UDP 2222，再发不带套接字地址项的 ForwardOpen。
/// 参照工具能连、旧实现不能连，差在旧实现总会多塞一个地址项，并且不能指定本机网卡。
/// </summary>
public sealed class EipScannerService : IDisposable
{
    private const int TcpPort = 44818;
    private const int UdpPort = 2222;

    // 参照工具写死的超时参数。改成别的值，这台控制柜会直接拒绝。
    private const byte PriorityTimeTick = 0x0A;
    private const byte TimeoutTicks = 0x0E;
    private const byte TimeoutMultiplier = 0x03;

    // 参照工具的发起方厂商标识是 1。连接路径和长度在载入 EDS 后替换。
    private const ushort OriginatorVendorId = 1;

    private readonly object _stateLock = new();
    private readonly object _tcpLock = new();
    private EdsProfile _profile;
    private byte[] _connectionPath;
    private byte[] _output;
    private byte[] _input;
    private int _outputLength;
    private int _inputLength;

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private UdpClient? _udp;
    private Thread? _sendThread;
    private Thread? _receiveThread;
    private Timer? _keepAlive;
    private int _stop;

    private uint _session;
    private uint _o2tConnectionId;
    private uint _t2oConnectionId;
    private ushort _connectionSerial;
    private uint _originatorSerial;
    private int _o2tSize;
    private int _t2oSize;
    private int _robotUdpPort = UdpPort;
    private IPAddress? _robotAddress;
    private IPAddress? _localAddress;
    private int _rpiMs = JakaCabMap.RpiDefaultMs;
    private DateTime _lastReceived;

    public bool IsConnected { get; private set; }

    public EipScannerService()
    {
        _profile = EdsLoader.LoadEmbedded();
        _connectionPath = _profile.ConnectionPath;
        _outputLength = Math.Max(_profile.OutputBytes, 1);
        _inputLength = Math.Max(_profile.InputBytes, 1);
        _output = new byte[_outputLength];
        _input = new byte[_inputLength];
    }

    /// <summary>更换 EDS 后换缓冲和连接路径。正在连接时不能换，否则发出去的字节会错位。</summary>
    public void ApplyProfile(EdsProfile profile)
    {
        if (IsConnected)
            throw new InvalidOperationException(UiText.EdsWhileConnected);
        lock (_stateLock)
        {
            _profile = profile;
            _connectionPath = profile.ConnectionPath.Length > 0 ? profile.ConnectionPath : EdsProfile.DefaultPath;
            _outputLength = Math.Max(profile.OutputBytes, 1);
            _inputLength = Math.Max(profile.InputBytes, 1);
            _output = new byte[_outputLength];
            _input = new byte[_inputLength];
            _lastReceived = DateTime.MinValue;
        }
    }

    public DateTime LastReceived
    {
        get { lock (_stateLock) return _lastReceived; }
    }

    /// <summary>
    /// 连上控制柜。localIp 必须是和机器人同一张网卡的地址，例如 192.168.3.204。
    /// joinMulticast 为真时，ForwardOpen 若返回组播地址，就在这张网卡上加入该组。
    /// </summary>
    public void Connect(string robotIp, string localIp, int rpiMs, bool joinMulticast, Action<string>? log)
    {
        if (IsConnected)
            throw new InvalidOperationException(UiText.AlreadyConnected);

        if (!IPAddress.TryParse(robotIp, out var robot) || robot.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException(UiText.NotIpv4);
        if (!IPAddress.TryParse(localIp, out var local) || local.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException(UiText.PickLocalFirst);

        _rpiMs = Math.Clamp(rpiMs, JakaCabMap.RpiMinMs, JakaCabMap.RpiMaxMs);
        _robotAddress = robot;
        _localAddress = local;
        _robotUdpPort = UdpPort;
        Interlocked.Exchange(ref _stop, 0);
        Array.Clear(_input);
        lock (_stateLock)
            _lastReceived = DateTime.MinValue;

        try
        {
            // 必须先占住 2222。控制柜在 ForwardOpen 成功后马上往这个端口发 T→O。
            _udp = new UdpClient(new IPEndPoint(local, UdpPort));
            DisableUdpConnReset(_udp);
            log?.Invoke(UiText.UdpBound(local.ToString()));

            var tcp = new TcpClient(new IPEndPoint(local, 0));
            tcp.NoDelay = true;
            tcp.ReceiveTimeout = 5000;
            tcp.SendTimeout = 5000;
            tcp.Connect(robot, TcpPort);
            _tcp = tcp;
            _stream = tcp.GetStream();
            log?.Invoke(UiText.TcpConnected(local.ToString(), robot.ToString()));

            _session = RegisterSession();
            log?.Invoke(UiText.SessionOk(_session));
            log?.Invoke(ReadIdentity());

            OpenIo(joinMulticast, log);
            StartIoLoops();
            IsConnected = true;
            log?.Invoke(UiText.IoStarted);
        }
        catch
        {
            CleanupQuiet();
            throw;
        }
    }

    public void Disconnect()
    {
        if (!IsConnected && _tcp == null && _udp == null)
            return;

        Interlocked.Exchange(ref _stop, 1);
        try { ForwardCloseQuiet(); } catch { /* 断开时控制柜可能已经先拆了连接。 */ }
        try { UnregisterQuiet(); } catch { /* 同上。 */ }
        CleanupQuiet();
    }

    /// <summary>界面编号从 1 开始。位号来自当前 EDS，找不到就不动缓冲。</summary>
    public void SetDi(int number, bool on)
    {
        lock (_stateLock)
        {
            var bit = _profile.DiBitOf(number);
            if (bit >= 0)
                JakaCabMap.WriteAbsoluteBit(_output, bit, on);
        }
    }

    public void SetAnalogInt(int number, int value)
    {
        lock (_stateLock)
        {
            var offset = _profile.AiByteOf(number);
            if (offset >= 0)
                JakaCabMap.WriteInt32(_output, offset, value);
        }
    }

    public void SetAnalogFloat(int number, float value)
    {
        lock (_stateLock)
        {
            var offset = _profile.AiByteOf(number);
            if (offset >= 0)
                JakaCabMap.WriteFloat(_output, offset, value);
        }
    }

    public void ClearDi()
    {
        lock (_stateLock)
        {
            for (var number = 1; number <= EdsProfile.DigitalCount; number++)
            {
                var bit = _profile.DiBitOf(number);
                if (bit >= 0)
                    JakaCabMap.WriteAbsoluteBit(_output, bit, false);
            }
        }
    }

    public void ClearAnalog()
    {
        lock (_stateLock)
        {
            for (var number = 1; number <= EdsProfile.AnalogCount; number++)
            {
                var offset = _profile.AiByteOf(number);
                if (offset >= 0)
                    JakaCabMap.WriteInt32(_output, offset, 0);
            }
        }
    }

    public byte[] CopyOutput()
    {
        lock (_stateLock)
            return (byte[])_output.Clone();
    }

    /// <summary>还没收到 T→O 时返回空数组和 MinValue，界面继续显示「等待 IO」。</summary>
    public (byte[] Input, DateTime LastReceived) ReadInput()
    {
        lock (_stateLock)
        {
            if (_lastReceived == DateTime.MinValue)
                return ([], DateTime.MinValue);
            return ((byte[])_input.Clone(), _lastReceived);
        }
    }

    public void Dispose() => Disconnect();

    /// <summary>把 CIP 拒绝和套接字错误翻成当前界面语言。</summary>
    public static string Explain(Exception ex)
    {
        for (Exception? current = ex; current != null; current = current.InnerException)
        {
            if (current is SocketException sock)
            {
                if (sock.SocketErrorCode == SocketError.ConnectionRefused)
                    return UiText.PortRefused;
                if (sock.SocketErrorCode == SocketError.AddressAlreadyInUse)
                    return UiText.UdpInUse;
            }

            var text = current.Message;
            if (text.Contains("0x0100", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("0x0106", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("已经有主站", StringComparison.Ordinal) ||
                text.Contains("別のマスタ", StringComparison.Ordinal))
                return UiText.OwnedByOther;

            if (text.Contains("积极拒绝", StringComparison.Ordinal) || text.Contains("actively refused", StringComparison.OrdinalIgnoreCase))
                return UiText.PortRefused;

            if (text.Contains("只允许使用一次", StringComparison.Ordinal) || text.Contains("10048", StringComparison.Ordinal))
                return UiText.UdpInUse;

            if (text.Contains("0x0127", StringComparison.OrdinalIgnoreCase))
                return UiText.RejectedO2T;

            if (text.Contains("0x0128", StringComparison.OrdinalIgnoreCase))
                return UiText.RejectedT2O;
        }

        return ex.Message;
    }

    private void OpenIo(bool joinMulticast, Action<string>? log)
    {
        Exception? last = null;
        foreach (var multicast in new[] { false, true })
        {
            // 先带 Run/Idle 和序号，再退回较短的长度。数字来自当前 EDS 的装配长度。
            foreach (var size in new (int O2T, int T2O)[]
            {
                (_outputLength + 6, _inputLength + 2),
                (_outputLength + 4, _inputLength),
                (_outputLength, _inputLength)
            })
            {
                if (size.O2T > 511 || size.T2O > 511)
                    continue;
                if (Volatile.Read(ref _stop) != 0)
                    throw new OperationCanceledException(UiText.ConnectCancelledEx);

                // 每次尝试都换连接号。参照工具在 New-JakaForwardOpen 里也是这样做的。
                _connectionSerial = (ushort)Random.Shared.Next(1, 65535);
                _originatorSerial = (uint)Random.Shared.Next(1, int.MaxValue);
                _o2tConnectionId = (uint)Random.Shared.Next(0x10000000, 0x7FFFFFFF);
                _t2oConnectionId = (uint)Random.Shared.Next(0x10000000, 0x7FFFFFFF);

                var kind = multicast ? UiText.Multicast : UiText.PointToPoint;
                log?.Invoke(UiText.TryOpen(kind, size.O2T, size.T2O));
                var cip = BuildForwardOpen(multicast, size.O2T, size.T2O);
            CipResult result;
            try
            {
                result = SendCip(cip);
            }
            catch (CipException ex)
            {
                last = ex;
                log?.Invoke(UiText.RejectedLine(ex.Message));
                // 独占冲突再试别的长度也没用，参照工具占着连接时会直接走到这里。
                if (ex.Extended is 0x0100 or 0x0106)
                    throw new IOException(UiText.AlreadyOwned, ex);
                continue;
            }

            var reply = result.Cip;
            var offset = 4 + reply[3] * 2;
            if (reply.Length < offset + 8)
                throw new IOException(UiText.MissingConnectionId);

            // 应答里的连接号才是后面 UDP 要用的，请求里的只是发起方提议。
            _o2tConnectionId = ReadU32(reply, offset);
            _t2oConnectionId = ReadU32(reply, offset + 4);
            _o2tSize = size.O2T;
            _t2oSize = size.T2O;
            if (result.O2TPort > 0)
                _robotUdpPort = result.O2TPort;

            if (result.O2TAddress != null)
                log?.Invoke(UiText.O2TAddress(result.O2TAddress.ToString(), _robotUdpPort));
            if (result.T2OPort > 0 && result.T2OPort != UdpPort)
                throw new IOException(UiText.WrongT2OPort(result.T2OPort, UdpPort));

            if (multicast)
            {
                if (result.T2OAddress == null || !IsMulticast(result.T2OAddress))
                {
                    log?.Invoke(UiText.NoMulticastAddress);
                    ForwardCloseQuiet();
                    continue;
                }

                if (joinMulticast && _udp != null && _localAddress != null)
                {
                    try
                    {
                        _udp.JoinMulticastGroup(result.T2OAddress, _localAddress);
                        log?.Invoke(UiText.JoinedMulticast(_localAddress.ToString(), result.T2OAddress.ToString()));
                    }
                    catch (Exception ex)
                    {
                        log?.Invoke(UiText.JoinMulticastFailed(ex.Message));
                    }
                }
            }

            log?.Invoke(UiText.ForwardOpenOk(_o2tConnectionId, _t2oConnectionId, kind, _o2tSize, _t2oSize));
                return;
            }
        }

        throw new IOException(UiText.AllRejected, last);
    }

    private void StartIoLoops()
    {
        _sendThread = new Thread(SendLoop) { IsBackground = true, Name = "JakaO2T" };
        _receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "JakaT2O" };
        _sendThread.Start();
        _receiveThread.Start();
        // 控制柜大约 30 秒没有显式报文就会拆掉 TCP 会话。参照工具用 Identity 保活。
        _keepAlive = new Timer(_ => SendIdentityQuiet(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
    }

    private void SendLoop()
    {
        uint udpSequence = 1;
        ushort cipSequence = 1;
        var robot = new IPEndPoint(_robotAddress!, _robotUdpPort);
        while (Volatile.Read(ref _stop) == 0)
        {
            try
            {
                byte[] data;
                lock (_stateLock)
                    data = (byte[])_output.Clone();

                var packet = BuildO2T(data, udpSequence, cipSequence);
                _udp?.Send(packet, packet.Length, robot);
                udpSequence++;
                cipSequence++;
            }
            catch
            {
                if (Volatile.Read(ref _stop) != 0)
                    return;
            }

            Thread.Sleep(_rpiMs);
        }
    }

    private void ReceiveLoop()
    {
        var udp = _udp;
        if (udp == null)
            return;

        while (Volatile.Read(ref _stop) == 0)
        {
            try
            {
                var remote = new IPEndPoint(IPAddress.Any, 0);
                var packet = udp.Receive(ref remote);
                if (packet == null || !TryReadT2O(packet, out var payload))
                    continue;

                lock (_stateLock)
                {
                    Array.Clear(_input);
                    Buffer.BlockCopy(payload, 0, _input, 0, Math.Min(payload.Length, _input.Length));
                    _lastReceived = DateTime.Now;
                }
            }
            catch
            {
                if (Volatile.Read(ref _stop) != 0)
                    return;
            }
        }
    }

    /// <summary>
    /// O→T 报文和参照工具 Send-JakaO2T 一致。
    /// 顺序地址项 0x8002 含 4 字节连接号和 4 字节封装序号。
    /// 连接数据项的长度等于协商长度：2 字节 CIP 序号，必要时再加 4 字节 Run/Idle（值为 1）。
    /// 498 字节时应用数据正好是 492 字节。
    /// </summary>
    private byte[] BuildO2T(byte[] data, uint udpSequence, ushort cipSequence)
    {
        var negotiated = Math.Max(_o2tSize, 2);
        var afterSequence = negotiated - 2;
        var runIdle = afterSequence >= _outputLength + 4 ? 4 : 0;
        var ioLength = Math.Min(data.Length, afterSequence - runIdle);
        if (ioLength < 0)
            ioLength = 0;

        var packet = new byte[18 + negotiated];
        WriteU16(packet, 0, 2);
        WriteU16(packet, 2, 0x8002);
        WriteU16(packet, 4, 8);
        WriteU32(packet, 6, _o2tConnectionId);
        WriteU32(packet, 10, udpSequence);
        WriteU16(packet, 14, 0x00B1);
        WriteU16(packet, 16, (ushort)negotiated);
        WriteU16(packet, 18, cipSequence);
        if (runIdle == 4)
            WriteU32(packet, 20, 1);
        Buffer.BlockCopy(data, 0, packet, 20 + runIdle, ioLength);
        return packet;
    }

    /// <summary>只收本连接的 T→O。序号 2 字节之后就是 492 字节应用数据，DO 在第 288 字节。</summary>
    private bool TryReadT2O(byte[] packet, out byte[] payload)
    {
        payload = [];
        if (packet.Length < 20)
            return false;

        var itemCount = ReadU16(packet, 0);
        var offset = 2;
        uint? connectionId = null;
        for (var i = 0; i < itemCount && offset + 4 <= packet.Length; i++)
        {
            var type = ReadU16(packet, offset);
            var length = ReadU16(packet, offset + 2);
            offset += 4;
            if (offset + length > packet.Length)
                return false;

            if ((type is 0x8002 or 0x00A1) && length >= 4)
                connectionId = ReadU32(packet, offset);
            else if (type == 0x00B1 && length >= 2 && connectionId == _t2oConnectionId)
            {
                payload = new byte[length - 2];
                Buffer.BlockCopy(packet, offset + 2, payload, 0, payload.Length);
                return true;
            }

            offset += length;
        }

        return false;
    }

    /// <summary>
    /// 标准 ForwardOpen，不带套接字地址项。
    /// 网络参数的低 9 位就是连接长度，所以后面不再单独写长度。
    /// 点对点、scheduled、固定长度、498 字节时，参数是 0x49F2；组播 494 字节是 0x29EE。
    /// </summary>
    private byte[] BuildForwardOpen(bool t2oMulticast, int o2tSize, int t2oSize)
    {
        var cip = new byte[42 + _connectionPath.Length];
        cip[0] = 0x54;
        cip[1] = 0x02;
        cip[2] = 0x20;
        cip[3] = 0x06;
        cip[4] = 0x24;
        cip[5] = 0x01;
        cip[6] = PriorityTimeTick;
        cip[7] = TimeoutTicks;
        WriteU32(cip, 8, _o2tConnectionId);
        WriteU32(cip, 12, _t2oConnectionId);
        WriteU16(cip, 16, _connectionSerial);
        WriteU16(cip, 18, OriginatorVendorId);
        WriteU32(cip, 20, _originatorSerial);
        cip[24] = TimeoutMultiplier;
        var rpiUs = (uint)(_rpiMs * 1000);
        WriteU32(cip, 28, rpiUs);
        WriteU16(cip, 32, NetworkParameters(o2tSize, multicast: false));
        WriteU32(cip, 34, rpiUs);
        WriteU16(cip, 38, NetworkParameters(t2oSize, t2oMulticast));
        cip[40] = 0x01;
        cip[41] = (byte)(_connectionPath.Length / 2);
        Buffer.BlockCopy(_connectionPath, 0, cip, 42, _connectionPath.Length);
        return cip;
    }

    /// <summary>16 位网络连接参数：长度、固定、scheduled，以及点对点或组播。</summary>
    private static ushort NetworkParameters(int size, bool multicast)
    {
        int type = multicast ? 1 : 2;
        return (ushort)((size & 0x01FF) | (2 << 10) | (type << 13));
    }

    private uint RegisterSession()
    {
        var payload = new byte[4];
        WriteU16(payload, 0, 1);
        var reply = SendEncap(0x0065, payload, 0);
        if (reply.Length < 4)
            throw new IOException(UiText.RegisterShort);
        var version = ReadU16(reply, 0);
        if (version != 1)
            throw new IOException(UiText.BadEncapVersion(version));
        return _session;
    }

    private string ReadIdentity()
    {
        // Get_Attribute_Single，Identity 类 1、实例 1、属性 1（厂商号）。
        var cip = new byte[] { 0x0E, 0x03, 0x20, 0x01, 0x24, 0x01, 0x30, 0x01 };
        var reply = SendCip(cip).Cip;
        var dataOffset = 4 + reply[3] * 2;
        if (reply.Length < dataOffset + 2)
            return UiText.IdentityMissing;

        var vendor = ReadU16(reply, dataOffset);
        return vendor == 1679
            ? UiText.IdentityJaka
            : UiText.IdentityOther(vendor);
    }

    private void SendIdentityQuiet()
    {
        if (Volatile.Read(ref _stop) != 0)
            return;
        try
        {
            var cip = new byte[] { 0x0E, 0x03, 0x20, 0x01, 0x24, 0x01, 0x30, 0x01 };
            SendCip(cip);
        }
        catch
        {
            // 保活失败留给收发线程，断开时统一清理。
        }
    }

    private void ForwardCloseQuiet()
    {
        if (_stream == null || _session == 0 || _connectionSerial == 0)
            return;

        // 与参照工具 Close-JakaIoConnection 相同：用打开时的序号、厂商号 1 和发起方序号。
        var cip = new byte[18 + _connectionPath.Length];
        cip[0] = 0x4E;
        cip[1] = 0x02;
        cip[2] = 0x20;
        cip[3] = 0x06;
        cip[4] = 0x24;
        cip[5] = 0x01;
        cip[6] = PriorityTimeTick;
        cip[7] = TimeoutTicks;
        WriteU16(cip, 8, _connectionSerial);
        WriteU16(cip, 10, OriginatorVendorId);
        WriteU32(cip, 12, _originatorSerial);
        cip[16] = (byte)(_connectionPath.Length / 2);
        cip[17] = 0;
        Buffer.BlockCopy(_connectionPath, 0, cip, 18, _connectionPath.Length);
        SendCip(cip);
    }

    private void UnregisterQuiet()
    {
        if (_stream == null || _session == 0)
            return;
        SendEncap(0x0066, [], _session);
    }

    private CipResult SendCip(byte[] cip)
    {
        // SendRRData。超时留 0，和参照工具一样。请求里只有空地址项和未连接数据项，不放套接字地址项。
        var payload = new byte[16 + cip.Length];
        WriteU16(payload, 6, 2);
        WriteU16(payload, 12, 0x00B2);
        WriteU16(payload, 14, (ushort)cip.Length);
        Buffer.BlockCopy(cip, 0, payload, 16, cip.Length);

        var data = SendEncap(0x006F, payload, _session);
        if (data.Length < 16)
            throw new IOException(UiText.SendRrShort);

        var itemCount = ReadU16(data, 6);
        var offset = 8;
        byte[]? cipReply = null;
        IPAddress? o2t = null;
        IPAddress? t2o = null;
        var o2tPort = 0;
        var t2oPort = 0;
        for (var i = 0; i < itemCount && offset + 4 <= data.Length; i++)
        {
            var type = ReadU16(data, offset);
            var length = ReadU16(data, offset + 2);
            offset += 4;
            if (offset + length > data.Length)
                break;

            if (type == 0x00B2)
            {
                cipReply = new byte[length];
                Buffer.BlockCopy(data, offset, cipReply, 0, length);
            }
            else if (type is 0x8000 or 0x8001)
            {
                ParseSockaddr(data, offset, length, out var address, out var port);
                if (type == 0x8000)
                {
                    o2t = address;
                    o2tPort = port;
                }
                else
                {
                    t2o = address;
                    t2oPort = port;
                }
            }

            offset += length;
        }

        if (cipReply == null || cipReply.Length < 4)
            throw new IOException(UiText.NoCipData);
        if (cipReply[2] != 0)
            throw new CipException(cipReply[2], ReadExtended(cipReply));

        return new CipResult(cipReply, o2t, o2tPort, t2o, t2oPort);
    }

    private byte[] SendEncap(ushort command, byte[] payload, uint session)
    {
        var packet = new byte[24 + payload.Length];
        WriteU16(packet, 0, command);
        WriteU16(packet, 2, (ushort)payload.Length);
        WriteU32(packet, 4, session);
        Buffer.BlockCopy(payload, 0, packet, 24, payload.Length);

        lock (_tcpLock)
        {
            var stream = _stream ?? throw new IOException(UiText.TcpNotOpen);
            stream.Write(packet, 0, packet.Length);
            var header = ReadExact(stream, 24);
            var status = ReadU32(header, 8);
            if (status != 0)
                throw new IOException(UiText.EncapStatus(status, command));

            if (command == 0x0065)
                _session = ReadU32(header, 4);

            var length = ReadU16(header, 2);
            return length == 0 ? [] : ReadExact(stream, length);
        }
    }

    private void CleanupQuiet()
    {
        Interlocked.Exchange(ref _stop, 1);
        try { _keepAlive?.Dispose(); } catch { /* 定时器已停。 */ }
        _keepAlive = null;
        try { _udp?.Close(); } catch { /* 关闭是为了让接收线程从 Receive 里出来。 */ }
        try { _stream?.Close(); } catch { /* 同上。 */ }
        try { _tcp?.Close(); } catch { /* 同上。 */ }
        try { _sendThread?.Join(500); } catch { /* 后台线程随进程退出。 */ }
        try { _receiveThread?.Join(500); } catch { /* 同上。 */ }
        _udp = null;
        _stream = null;
        _tcp = null;
        _sendThread = null;
        _receiveThread = null;
        _session = 0;
        IsConnected = false;
    }

    private static void ParseSockaddr(byte[] data, int offset, int length, out IPAddress? address, out int port)
    {
        address = null;
        port = 0;
        if (length < 16)
            return;
        var family = ReadI16(data, offset);
        // 参照工具同时接受 2 和 0x0200，两种都是 AF_INET，只是字节序写法不同。
        if (family != 2 && family != 0x0200)
            return;
        port = (data[offset + 2] << 8) | data[offset + 3];
        address = new IPAddress(new[] { data[offset + 4], data[offset + 5], data[offset + 6], data[offset + 7] });
    }

    private static int ReadExtended(byte[] reply)
    {
        if (reply.Length < 6 || reply[3] == 0)
            return 0;
        return ReadU16(reply, 4);
    }

    private static bool IsMulticast(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && bytes[0] >= 224 && bytes[0] <= 239;
    }

    private static void DisableUdpConnReset(UdpClient udp)
    {
        try
        {
            udp.Client.IOControl(unchecked((int)0x9800000C), [0, 0, 0, 0], null);
        }
        catch
        {
            // 不是 Windows 时这项不存在，收包失败会在接收线程里被吃掉。
        }
    }

    private static byte[] ReadExact(NetworkStream stream, int length)
    {
        var buffer = new byte[length];
        var filled = 0;
        while (filled < length)
        {
            var read = stream.Read(buffer, filled, length - filled);
            if (read == 0)
                throw new IOException(UiText.TcpClosed);
            filled += read;
        }

        return buffer;
    }

    private static void WriteU16(byte[] buffer, int offset, ushort value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteU32(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)value;
        buffer[offset + 1] = (byte)(value >> 8);
        buffer[offset + 2] = (byte)(value >> 16);
        buffer[offset + 3] = (byte)(value >> 24);
    }

    private static ushort ReadU16(byte[] buffer, int offset) => (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

    private static short ReadI16(byte[] buffer, int offset) => (short)(buffer[offset] | (buffer[offset + 1] << 8));

    private static uint ReadU32(byte[] buffer, int offset) =>
        (uint)(buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24));

    private readonly record struct CipResult(byte[] Cip, IPAddress? O2TAddress, int O2TPort, IPAddress? T2OAddress, int T2OPort);

    private sealed class CipException : IOException
    {
        public CipException(byte general, int extended)
            : base(UiText.CipStatus(general, extended))
        {
            Extended = extended;
        }

        public int Extended { get; }
    }
}
