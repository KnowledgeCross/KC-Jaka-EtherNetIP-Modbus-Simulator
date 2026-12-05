using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;

namespace JakaEipSimulator;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly EipScannerService _scanner = new();
    private readonly ModbusService _modbus = new();
    private readonly StringBuilder _log = new();
    private readonly ObservableCollection<IoPoint> _eipDi = new();
    private readonly ObservableCollection<IoPoint> _eipDo = new();
    private readonly ObservableCollection<IoPoint> _mbDi = new();
    private readonly ObservableCollection<IoPoint> _mbDo = new();
    private readonly ObservableCollection<AnalogPoint> _eipAiInt = new();
    private readonly ObservableCollection<AnalogPoint> _eipAiFloat = new();
    private readonly ObservableCollection<AnalogPoint> _eipAoInt = new();
    private readonly ObservableCollection<AnalogPoint> _eipAoFloat = new();
    private readonly ObservableCollection<AnalogPoint> _mbAiUint = new();
    private readonly ObservableCollection<AnalogPoint> _mbAiInt = new();
    private readonly ObservableCollection<AnalogPoint> _mbAiFloat = new();
    private readonly ObservableCollection<AnalogPoint> _mbAoUint = new();
    private readonly ObservableCollection<AnalogPoint> _mbAoInt = new();
    private readonly ObservableCollection<AnalogPoint> _mbAoFloat = new();
    private EdsProfile _profile;
    private int _generation;
    private string _targetIp = "10.10.10.10";
    private string _localIp = "";
    private int _rpiMs = JakaCabMap.RpiDefaultMs;
    private bool _joinMulticast = true;
    private string _statusKey = "idle";
    private string _statusArg = "";
    private string _statusText = "";
    private string _statusKind = "Idle";
    private string _localAddresses = "";
    private string _logText = "";
    private string _diHex = "00 00 00 00 00 00 00 00";
    private string _doHex = "—";
    private bool _isConnected;
    private bool _isBusy;
    private int _diOnCount;
    private int _doOnCount;
    private int _protocolIndex;
    private int _roleIndex;
    private int _modbusPort = 502;
    private int _unitId = 1;
    private int _pollMs = 100;
    private int _diAddress;
    private int _doAddress = 128;
    private int _aiAddress;
    private int _aoAddress = 96;

    public MainViewModel()
    {
        var settings = UserSettings.Load();
        // 先定语言，再按 EDS 创建通道，提示和灰掉的按钮一开始就是对的。
        UiText.Use(string.Equals(settings.Language, "ja", StringComparison.OrdinalIgnoreCase));
        ReloadOptionLists();
        _statusText = UiText.Status(_statusKey, _statusArg);
        _profile = LoadProfile(settings.EdsPath, out var edsError);

        for (int i = 1; i <= JakaCabMap.IoCount; i++)
        {
            var di = new IoPoint(i, writable: true);
            di.Changed += OnDiChanged;
            di.PropertyChanged += (_, _) => RefreshDiCount();
            di.ApplyMap(_profile.HasDi(i));
            _eipDi.Add(di);

            var dout = new IoPoint(i, writable: false);
            dout.ApplyMap(_profile.HasDo(i));
            _eipDo.Add(dout);
        }

        for (int i = 1; i <= EdsProfile.AnalogCount; i++)
        {
            var ai = new AnalogPoint(i, writable: true);
            ai.ApplyMap(_profile.HasAi(i));
            var ao = new AnalogPoint(i, writable: false);
            ao.ApplyMap(_profile.HasAo(i));
            if (EdsProfile.IsFloat(i))
            {
                _eipAiFloat.Add(ai);
                _eipAoFloat.Add(ao);
            }
            else
            {
                _eipAiInt.Add(ai);
                _eipAoInt.Add(ao);
            }
        }

        for (int i = 1; i <= ModbusMap.DigitalCount; i++)
        {
            var di = new IoPoint(i, writable: true);
            di.Changed += OnDiChanged;
            di.PropertyChanged += (_, _) => RefreshDiCount();
            _mbDi.Add(di);
            _mbDo.Add(new IoPoint(i, writable: false));
        }

        for (int i = 1; i <= ModbusMap.AnalogCount; i++)
        {
            var kind = ModbusMap.KindOf(i);
            var ai = new AnalogPoint(i, writable: true, kind);
            var ao = new AnalogPoint(i, writable: false, kind);
            if (kind == AnalogKind.UInt16)
            {
                _mbAiUint.Add(ai);
                _mbAoUint.Add(ao);
            }
            else if (kind == AnalogKind.Int16)
            {
                _mbAiInt.Add(ai);
                _mbAoInt.Add(ao);
            }
            else
            {
                _mbAiFloat.Add(ai);
                _mbAoFloat.Add(ao);
            }
        }

        _scanner.ApplyProfile(_profile);
        TargetIp = string.IsNullOrWhiteSpace(settings.TargetIp) ? "192.168.3.100" : settings.TargetIp;
        RpiMs = Math.Clamp(settings.RpiMs, JakaCabMap.RpiMinMs, JakaCabMap.RpiMaxMs);
        JoinMulticast = settings.JoinMulticast;
        _protocolIndex = string.Equals(settings.Protocol, "modbus", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _roleIndex = string.Equals(settings.ModbusRole, "slave", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _modbusPort = settings.ModbusPort is > 0 and <= 65535 ? settings.ModbusPort : 502;
        _unitId = settings.ModbusUnitId is >= 1 and <= 247 ? settings.ModbusUnitId : 1;
        _pollMs = Math.Clamp(settings.ModbusPollMs, 20, 1000);
        _diAddress = settings.ModbusDiAddress;
        _doAddress = settings.ModbusDoAddress;
        _aiAddress = settings.ModbusAiAddress;
        _aoAddress = settings.ModbusAoAddress;
        LocalIps = UserSettings.ListLocalIpv4();
        LocalIp = UserSettings.PickLocalIp(TargetIp, settings.LocalIp, LocalIps);
        RefreshLocalAddresses();
        UiText.LanguageChanged += OnLanguageChanged;
        AppendLog(UiText.StartupProtocol);
        if (IsModbus)
        {
            AppendLog(IsMaster ? UiText.MbMasterMap : UiText.MbSlaveHint);
        }
        else
        {
            AppendLog(UiText.StartupRole);
            AppendLog(UiText.StartupSameAsReference);
            AppendLog(UiText.StartupExclusive);
            if (edsError != null)
                AppendLog(UiText.EdsFailed(edsError));
            AppendLog(UiText.EdsLoaded(_profile.DisplayName, _profile.OutputBytes, _profile.InputBytes));
            AppendLog(_profile.Missing.Count == 0
                ? UiText.EdsComplete
                : UiText.EdsMissing(string.Join(UiText.ListSeparator, _profile.Missing)));
        }
    }

    public ObservableCollection<IoPoint> DiPoints => IsModbus ? _mbDi : _eipDi;

    public ObservableCollection<IoPoint> DoPoints => IsModbus ? _mbDo : _eipDo;

    public ObservableCollection<AnalogPoint> AiInts => IsModbus ? _mbAiUint : _eipAiInt;

    public ObservableCollection<AnalogPoint> AiSigned => _mbAiInt;

    public ObservableCollection<AnalogPoint> AiFloats => IsModbus ? _mbAiFloat : _eipAiFloat;

    public ObservableCollection<AnalogPoint> AoInts => IsModbus ? _mbAoUint : _eipAoInt;

    public ObservableCollection<AnalogPoint> AoSigned => _mbAoInt;

    public ObservableCollection<AnalogPoint> AoFloats => IsModbus ? _mbAoFloat : _eipAoFloat;

    public string[] IpPresets { get; } = ["192.168.3.100", "10.10.10.10", "10.5.5.100"];

    public string[] LocalIps { get; }

    public string TargetIp
    {
        get => _targetIp;
        set { _targetIp = value?.Trim() ?? ""; OnPropertyChanged(); }
    }

    public int RpiMs
    {
        get => _rpiMs;
        set { _rpiMs = value; OnPropertyChanged(); }
    }

    public string LocalIp
    {
        get => _localIp;
        set { _localIp = value?.Trim() ?? ""; OnPropertyChanged(); }
    }

    public bool JoinMulticast
    {
        get => _joinMulticast;
        set { _joinMulticast = value; OnPropertyChanged(); }
    }

    public bool IsJapanese => UiText.IsJapanese;

    public string WindowTitle => UiText.WindowTitle;

    public string RobotIpLabel => UiText.RobotIpLabel;

    public string RpiLabel => IsModbus ? UiText.PollLabel : UiText.RpiLabel;

    public string LocalIpLabel => IsModbus && !IsMaster ? UiText.ListenIpLabel : UiText.LocalIpLabel;

    public string JoinMulticastText => UiText.JoinMulticast;

    public string LogTitle => UiText.LogTitle;

    public string ClearAllText => UiText.ClearAll;

    public string DiTitle => IsModbus ? UiText.MbDiTitle : UiText.DiTitle;

    public string DoTitle => IsModbus ? UiText.MbDoTitle : UiText.DoTitle;

    public string ChannelOnText => UiText.ChannelOn;

    public string DigitalTab => UiText.DigitalTab;

    public string AnalogTab => UiText.AnalogTab;

    public string EdsLabel => UiText.EdsLabel;

    public string ChooseEdsText => UiText.ChooseEds;

    public string EdsFileName => _profile.DisplayName;

    public string EdsToolTip => string.IsNullOrEmpty(_profile.SourcePath) ? _profile.DisplayName : _profile.SourcePath;

    public string AiTitle => IsModbus ? UiText.MbAiTitle : UiText.AiTitle;

    public string AoTitle => IsModbus ? UiText.MbAoTitle : UiText.AoTitle;

    public string IntGroup => IsModbus ? UiText.MbUintGroup : UiText.IntGroup;

    public string SignedGroup => UiText.MbSignedGroup;

    public string FloatGroup => IsModbus ? UiText.MbFloatGroup : UiText.FloatGroup;

    public bool IsModbus => _protocolIndex == 1;

    public bool IsMaster => _roleIndex == 0;

    public bool ShowEip => !IsModbus;

    public bool ShowModbus => IsModbus;

    public bool ShowSlave => IsModbus && !IsMaster;

    public bool ShowPoll => IsModbus && IsMaster;

    public bool ShowRobotIp => !ShowSlave;

    public string ProtocolLabel => UiText.ProtocolLabel;

    public string RoleLabel => UiText.RoleLabel;

    public string PortLabel => UiText.PortLabel;

    public string UnitLabel => UiText.UnitLabel;

    public string DiAddressLabel => UiText.DiAddressLabel;

    public string DoAddressLabel => UiText.DoAddressLabel;

    public string AiAddressLabel => UiText.AiAddressLabel;

    public string AoAddressLabel => UiText.AoAddressLabel;

    public string ModbusHint => IsMaster ? UiText.MbMasterMap : UiText.MbSlaveHint;

    public string[] ProtocolOptions { get; private set; } = [];

    public string[] RoleOptions { get; private set; } = [];

    public int ProtocolIndex
    {
        get => _protocolIndex;
        set
        {
            if (value < 0 || value == _protocolIndex)
                return;
            _protocolIndex = value;
            OnPropertyChanged();
            RaiseBusSurface();
        }
    }

    public int RoleIndex
    {
        get => _roleIndex;
        set
        {
            if (value < 0 || value == _roleIndex)
                return;
            _roleIndex = value;
            OnPropertyChanged();
            RaiseBusSurface();
        }
    }

    public int ModbusPort
    {
        get => _modbusPort;
        set { _modbusPort = value; OnPropertyChanged(); }
    }

    public int UnitId
    {
        get => _unitId;
        set { _unitId = value; OnPropertyChanged(); }
    }

    public int PollMs
    {
        get => _pollMs;
        set { _pollMs = value; OnPropertyChanged(); }
    }

    public int DiAddress
    {
        get => _diAddress;
        set { _diAddress = value; OnPropertyChanged(); }
    }

    public int DoAddress
    {
        get => _doAddress;
        set { _doAddress = value; OnPropertyChanged(); }
    }

    public int AiAddress
    {
        get => _aiAddress;
        set { _aiAddress = value; OnPropertyChanged(); }
    }

    public int AoAddress
    {
        get => _aoAddress;
        set { _aoAddress = value; OnPropertyChanged(); }
    }

    public string ClearAnalogText => UiText.ClearAnalog;

    public string StatusText
    {
        get => _statusText;
        private set { _statusText = value; OnPropertyChanged(); }
    }

    /// <summary>Idle / Busy / Live / Wait / Error，给状态灯换颜色。</summary>
    public string StatusKind
    {
        get => _statusKind;
        private set { _statusKind = value; OnPropertyChanged(); }
    }

    public string LocalAddresses
    {
        get => _localAddresses;
        private set { _localAddresses = value; OnPropertyChanged(); }
    }

    public string LogText
    {
        get => _logText;
        private set { _logText = value; OnPropertyChanged(); }
    }

    public string DiHex
    {
        get => _diHex;
        private set { _diHex = value; OnPropertyChanged(); }
    }

    public string DoHex
    {
        get => _doHex;
        private set { _doHex = value; OnPropertyChanged(); }
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set { _isConnected = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(ConnectButtonText)); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(CanToggle)); }
    }

    public bool CanEdit => !IsConnected && !IsBusy;

    /// <summary>连接过程中不能再次点击。连上之后按钮变成「断开」，仍然可以点。</summary>
    public bool CanToggle => !IsBusy;

    public string ConnectButtonText => IsConnected ? UiText.Disconnect : UiText.Connect;

    public int DiOnCount
    {
        get => _diOnCount;
        private set { _diOnCount = value; OnPropertyChanged(); }
    }

    public int DoOnCount
    {
        get => _doOnCount;
        private set { _doOnCount = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetLanguage(bool japanese)
    {
        UiText.Use(japanese);
    }

    public async Task ToggleConnectionAsync()
    {
        if (IsConnected)
        {
            Disconnect();
            return;
        }

        if (IsBusy)
            return;

        if (IsModbus)
        {
            await ToggleModbusAsync();
            return;
        }

        if (!IPAddress.TryParse(TargetIp, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            SetStatus("bad-ip", "Error");
            AppendLog(UiText.InvalidIpLog);
            return;
        }

        int rpi = Math.Clamp(RpiMs, JakaCabMap.RpiMinMs, JakaCabMap.RpiMaxMs);
        RpiMs = rpi;
        if (string.IsNullOrWhiteSpace(LocalIp))
        {
            SetStatus("no-local", "Error");
            AppendLog(UiText.NeedLocalIpLog);
            return;
        }

        int generation = _generation;
        var localIp = LocalIp;
        var joinMulticast = JoinMulticast;

        IsBusy = true;
        SetStatus("connecting", "Busy");
        RefreshLocalAddresses();
        AppendLog(UiText.ConnectingLog(localIp, TargetIp, rpi));

        // Connect 在后台线程里写日志，必须送回 UI 线程，否则绑定会丢。
        var ui = SynchronizationContext.Current;
        try
        {
            await Task.Run(() => _scanner.Connect(TargetIp, localIp, rpi, joinMulticast, line =>
            {
                if (ui == null)
                    AppendLog(line);
                else
                    ui.Post(_ => AppendLog(line), null);
            }));
            if (generation != _generation)
                return;

            IsConnected = _scanner.IsConnected;
            if (!IsConnected)
            {
                SetStatus("idle", "Idle");
                AppendLog(UiText.ConnectCancelled);
                return;
            }

            SaveSettings();
            SetStatus("waiting", "Wait");
            AppendLog(UiText.SessionReady);
        }
        catch (Exception ex)
        {
            if (generation != _generation)
                return;
            IsConnected = false;
            SetStatus("failed", "Error");
            AppendLog(EipScannerService.Explain(ex));
        }
        finally
        {
            if (generation == _generation)
                IsBusy = false;
        }
    }

    public void Poll()
    {
        if (!IsConnected)
            return;
        if (IsModbus)
        {
            PollModbus();
            return;
        }

        var (input, last) = _scanner.ReadInput();
        int on = 0;
        for (int i = 0; i < DoPoints.Count; i++)
        {
            var bitIndex = _profile.DoBitOf(i + 1);
            bool bit = bitIndex >= 0 && JakaCabMap.ReadAbsoluteBit(input, bitIndex);
            DoPoints[i].SetSilent(bit);
            if (bit)
                on++;
        }

        DoOnCount = on;
        DoHex = FormatDigitalHex(input, _profile.DoBit);
        RefreshAnalogOutputs(input);

        if (last == DateTime.MinValue)
        {
            SetStatus("waiting", "Wait");
            return;
        }

        double ageMs = (DateTime.Now - last).TotalMilliseconds;
        // 超时按 RPI 的 10 倍估算，下限 500 ms，避免界面在正常抖动时闪红。
        double limit = Math.Max(500, RpiMs * 10);
        if (ageMs > limit)
            SetStatus("io-lost", "Error", (ageMs / 1000).ToString("0.0"));
        else
            SetStatus("io-live", "Live");
    }

    public void ClearDi()
    {
        foreach (var point in DiPoints)
            point.IsOn = false;
        if (IsModbus)
            _modbus.ClearDi();
        else
            _scanner.ClearDi();
        RefreshDiHex();
    }

    public void ClearAnalog()
    {
        foreach (var point in ActiveAi())
            point.CommitDisplay(point.ZeroText);
        if (IsModbus)
            _modbus.ClearAi();
        else
            _scanner.ClearAnalog();
    }

    /// <summary>输入框提交。confirm 只在新值不是 0 时调用。</summary>
    public bool TryCommitAnalog(AnalogPoint point, Func<int, string, bool> confirm)
    {
        if (!point.IsWritable || !point.IsAvailable)
            return false;
        if (!AnalogPoint.TryParse(point.Text, point.Kind, out var intValue, out var floatValue, out var display))
        {
            AppendLog(UiText.AnalogRejected(point.Number, point.Kind));
            return false;
        }

        if (display == point.CommittedText)
        {
            point.CommitDisplay(display);
            return true;
        }

        var nonzero = point.IsFloat ? floatValue != 0f : intValue != 0;
        if (nonzero && !confirm(point.Number, display))
            return false;

        point.CommitDisplay(display);
        if (point.ForModbus)
            _modbus.SetAi(point.Number, point.Kind, intValue, floatValue);
        else if (point.IsFloat)
            _scanner.SetAnalogFloat(point.Number, floatValue);
        else
            _scanner.SetAnalogInt(point.Number, intValue);
        return true;
    }

    public void LoadEds(string path)
    {
        if (IsConnected || IsBusy)
        {
            AppendLog(UiText.EdsWhileConnected);
            return;
        }

        EdsProfile profile;
        try
        {
            profile = EdsLoader.LoadFile(path);
        }
        catch (Exception ex)
        {
            AppendLog(UiText.EdsFailed(ex.Message));
            return;
        }

        ApplyLoadedProfile(profile);
        SaveSettings();
    }

    public void Shutdown()
    {
        Interlocked.Increment(ref _generation);
        UiText.LanguageChanged -= OnLanguageChanged;
        _scanner.Dispose();
        _modbus.Dispose();
        IsConnected = false;
        SaveSettings();
    }

    private void Disconnect()
    {
        Interlocked.Increment(ref _generation);
        if (IsModbus)
            _modbus.Disconnect();
        else
            _scanner.Disconnect();
        IsConnected = false;
        IsBusy = false;
        foreach (var point in DoPoints)
            point.SetSilent(false);
        DoOnCount = 0;
        DoHex = "—";
        SetStatus("idle", "Idle");
        AppendLog(UiText.Disconnected);
        SaveSettings();
    }

    private void OnDiChanged(IoPoint point)
    {
        if (_mbDi.Contains(point))
            _modbus.SetDi(point.Number, point.IsOn);
        else
            _scanner.SetDi(point.Number, point.IsOn);
        RefreshDiHex();
    }

    private void RefreshDiCount()
    {
        DiOnCount = DiPoints.Count(p => p.IsOn);
    }

    private EdsProfile LoadProfile(string? path, out string? error)
    {
        error = null;
        if (path is { Length: > 0 } file && File.Exists(file))
        {
            try
            {
                return EdsLoader.LoadFile(file);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        return EdsLoader.LoadEmbedded();
    }

    private void ApplyLoadedProfile(EdsProfile profile)
    {
        _profile = profile;
        _scanner.ApplyProfile(profile);
        for (var i = 0; i < _eipDi.Count; i++)
        {
            _eipDi[i].IsOn = false;
            _eipDi[i].ApplyMap(profile.HasDi(i + 1));
            _eipDo[i].SetSilent(false);
            _eipDo[i].ApplyMap(profile.HasDo(i + 1));
        }

        foreach (var point in EipAi())
        {
            point.ApplyMap(profile.HasAi(point.Number));
            point.CommitDisplay(point.ZeroText);
        }

        foreach (var point in EipAo())
        {
            point.ApplyMap(profile.HasAo(point.Number));
            point.CommitDisplay(point.ZeroText);
        }

        RefreshDiHex();
        DoOnCount = 0;
        DoHex = "—";
        OnPropertyChanged(nameof(EdsFileName));
        OnPropertyChanged(nameof(EdsToolTip));
        AppendLog(UiText.EdsLoaded(profile.DisplayName, profile.OutputBytes, profile.InputBytes));
        AppendLog(profile.Missing.Count == 0
            ? UiText.EdsComplete
            : UiText.EdsMissing(string.Join(UiText.ListSeparator, profile.Missing)));
    }

    private void RefreshAnalogOutputs(byte[] input)
    {
        if (input.Length == 0)
            return;
        foreach (var point in EipAo())
        {
            var offset = _profile.AoByteOf(point.Number);
            if (offset < 0)
                continue;
            var text = point.IsFloat
                ? AnalogPoint.FormatFloat(JakaCabMap.ReadFloat(input, offset))
                : AnalogPoint.FormatInt(JakaCabMap.ReadInt32(input, offset));
            if (text != point.Text)
                point.CommitDisplay(text);
        }
    }

    private static string FormatDigitalHex(byte[] buffer, int[] bits)
    {
        var first = -1;
        foreach (var bit in bits)
        {
            if (bit >= 0)
            {
                first = bit / 8;
                break;
            }
        }

        return first < 0 ? "—" : JakaCabMap.ToHex(buffer, first, 8);
    }

    private IEnumerable<AnalogPoint> ActiveAi() => IsModbus
        ? _mbAiUint.Concat(_mbAiInt).Concat(_mbAiFloat)
        : EipAi();

    private IEnumerable<AnalogPoint> ActiveAo() => IsModbus
        ? _mbAoUint.Concat(_mbAoInt).Concat(_mbAoFloat)
        : EipAo();

    private IEnumerable<AnalogPoint> EipAi() => _eipAiInt.Concat(_eipAiFloat);

    private IEnumerable<AnalogPoint> EipAo() => _eipAoInt.Concat(_eipAoFloat);

    private IEnumerable<AnalogPoint> EveryAnalog() =>
        EipAi().Concat(EipAo()).Concat(_mbAiUint).Concat(_mbAiInt).Concat(_mbAiFloat)
            .Concat(_mbAoUint).Concat(_mbAoInt).Concat(_mbAoFloat);

    private void RefreshDiHex()
    {
        if (IsModbus)
        {
            DiHex = ModbusMap.FormatBits(_modbus.CopyDi());
            return;
        }

        DiHex = FormatDigitalHex(_scanner.CopyOutput(), _profile.DiBit);
    }

    private void RefreshLocalAddresses()
    {
        LocalAddresses = UserSettings.DescribeLocalAddresses(TargetIp);
    }

    private void SaveSettings()
    {
        try
        {
            new UserSettings
            {
                TargetIp = TargetIp,
                LocalIp = LocalIp,
                RpiMs = RpiMs,
                JoinMulticast = JoinMulticast,
                Language = UiText.IsJapanese ? "ja" : "zh",
                EdsPath = _profile.SourcePath ?? "",
                Protocol = IsModbus ? "modbus" : "eip",
                ModbusRole = IsMaster ? "master" : "slave",
                ModbusPort = ModbusPort,
                ModbusUnitId = UnitId,
                ModbusPollMs = PollMs,
                ModbusDiAddress = DiAddress,
                ModbusDoAddress = DoAddress,
                ModbusAiAddress = AiAddress,
                ModbusAoAddress = AoAddress
            }.Save();
        }
        catch (Exception ex)
        {
            AppendLog(UiText.SettingsNotSaved(ex.Message));
        }
    }

    /// <summary>状态文字按编号取，切换语言时用同一编号重画。</summary>
    private void SetStatus(string key, string kind, string arg = "")
    {
        _statusKey = key;
        _statusArg = arg;
        StatusText = UiText.Status(key, arg);
        StatusKind = kind;
    }

    private void OnLanguageChanged()
    {
        StatusText = UiText.Status(_statusKey, _statusArg);
        OnPropertyChanged(nameof(IsJapanese));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(RobotIpLabel));
        OnPropertyChanged(nameof(RpiLabel));
        OnPropertyChanged(nameof(LocalIpLabel));
        OnPropertyChanged(nameof(JoinMulticastText));
        OnPropertyChanged(nameof(LogTitle));
        OnPropertyChanged(nameof(ClearAllText));
        OnPropertyChanged(nameof(DiTitle));
        OnPropertyChanged(nameof(DoTitle));
        OnPropertyChanged(nameof(ChannelOnText));
        OnPropertyChanged(nameof(ConnectButtonText));
        OnPropertyChanged(nameof(DigitalTab));
        OnPropertyChanged(nameof(AnalogTab));
        OnPropertyChanged(nameof(EdsLabel));
        OnPropertyChanged(nameof(ChooseEdsText));
        OnPropertyChanged(nameof(AiTitle));
        OnPropertyChanged(nameof(AoTitle));
        OnPropertyChanged(nameof(IntGroup));
        OnPropertyChanged(nameof(FloatGroup));
        OnPropertyChanged(nameof(ClearAnalogText));
        OnPropertyChanged(nameof(SignedGroup));
        ReloadOptionLists();
        RaiseBusSurface();
        foreach (var point in _eipDi.Concat(_mbDi))
            point.RefreshTooltip();
        foreach (var point in _eipDo.Concat(_mbDo))
            point.RefreshTooltip();
        foreach (var point in EveryAnalog())
            point.RefreshTooltip();
        RefreshLocalAddresses();
        AppendLog(UiText.LanguageSwitched);
        SaveSettings();
    }

    private async Task ToggleModbusAsync()
    {
        if (ModbusPort is < 1 or > 65535)
        {
            AppendLog(UiText.ModbusBadPort);
            SetStatus("failed", "Error");
            return;
        }

        if (UnitId is < 1 or > 247)
        {
            AppendLog(UiText.ModbusBadUnit);
            SetStatus("failed", "Error");
            return;
        }

        if (string.IsNullOrWhiteSpace(LocalIp))
        {
            SetStatus("no-local", "Error");
            AppendLog(UiText.NeedLocalIpLog);
            return;
        }

        if (IsMaster)
        {
            if (!IPAddress.TryParse(TargetIp, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                SetStatus("bad-ip", "Error");
                AppendLog(UiText.InvalidIpLog);
                return;
            }
        }
        else if (!SlaveAddressesOk(out var why))
        {
            AppendLog(why);
            SetStatus("failed", "Error");
            return;
        }

        int generation = _generation;
        int port = ModbusPort;
        int unit = UnitId;
        int poll = Math.Clamp(PollMs, 20, 1000);
        PollMs = poll;
        var local = LocalIp;
        var target = TargetIp;
        bool master = IsMaster;
        int di = DiAddress;
        int dout = DoAddress;
        int ai = AiAddress;
        int ao = AoAddress;

        IsBusy = true;
        SetStatus("connecting", "Busy");
        AppendLog(master
            ? UiText.ModbusConnecting(local, target, port, unit)
            : UiText.ModbusListening(local, port, unit));
        AppendLog(master ? UiText.MbMasterMap : UiText.MbSlaveHint);
        var ui = SynchronizationContext.Current;
        try
        {
            await Task.Run(() =>
            {
                Action<string> log = line =>
                {
                    if (ui == null)
                        AppendLog(line);
                    else
                        ui.Post(_ => AppendLog(line), null);
                };
                if (master)
                    _modbus.ConnectMaster(target, local, port, unit, poll, log);
                else
                    _modbus.Listen(local, port, unit, di, dout, ai, ao, log);
            });
            if (generation != _generation)
                return;

            IsConnected = _modbus.IsConnected;
            if (!IsConnected)
            {
                SetStatus("failed", "Error");
                return;
            }

            SaveSettings();
            SetStatus("waiting", "Wait");
            if (master)
                AppendLog(UiText.ModbusReady);
        }
        catch (Exception ex)
        {
            if (generation != _generation)
                return;
            IsConnected = false;
            SetStatus("failed", "Error");
            AppendLog(ExplainModbus(ex, port));
        }
        finally
        {
            if (generation == _generation)
                IsBusy = false;
        }
    }

    private void PollModbus()
    {
        var fault = _modbus.ConsumeFault();
        if (fault != null)
        {
            AppendLog(fault);
            Disconnect();
            SetStatus("failed", "Error");
            return;
        }

        var snap = _modbus.Read();
        int on = 0;
        for (var i = 0; i < _mbDo.Count; i++)
        {
            bool bit = i < snap.DigitalOut.Length && snap.DigitalOut[i];
            _mbDo[i].SetSilent(bit);
            if (bit)
                on++;
        }

        DoOnCount = on;
        DoHex = snap.Live ? ModbusMap.FormatBits(snap.DigitalOut) : "—";
        foreach (var point in ActiveAo())
        {
            int index = ModbusMap.RegisterIndex(point.Number);
            if ((uint)index >= (uint)snap.AnalogOut.Length)
                continue;
            if (point.Kind == AnalogKind.Float && index + 1 >= snap.AnalogOut.Length)
                continue;
            var text = point.Kind == AnalogKind.Float
                ? AnalogPoint.FormatFloat(ModbusMap.ReadFloat(snap.AnalogOut, index))
                : AnalogPoint.FormatInt(ModbusMap.ReadInteger(snap.AnalogOut, index, point.Kind));
            if (text != point.Text)
                point.CommitDisplay(text);
        }

        if (!snap.Live)
        {
            SetStatus("waiting", "Wait");
            return;
        }

        double ageMs = (DateTime.Now - snap.Last).TotalMilliseconds;
        double limit = Math.Max(500, (IsMaster ? PollMs : 1000) * 10.0);
        if (ageMs > limit)
            SetStatus("io-lost", "Error", (ageMs / 1000).ToString("0.0"));
        else
            SetStatus("io-live", "Live");
    }

    private bool SlaveAddressesOk(out string error)
    {
        if (!ModbusMap.RangeFits(DiAddress, ModbusMap.DigitalCount)
            || !ModbusMap.RangeFits(DoAddress, ModbusMap.DigitalCount)
            || !ModbusMap.RangeFits(AiAddress, ModbusMap.AnalogRegisters)
            || !ModbusMap.RangeFits(AoAddress, ModbusMap.AnalogRegisters))
        {
            error = UiText.ModbusBadAddress;
            return false;
        }

        // DI 和 DO 会同时出现在线圈和离散输入里，AI 和 AO 会同时出现在两类寄存器里，所以各自不能重叠。
        if (ModbusMap.RangesOverlap(DiAddress, ModbusMap.DigitalCount, DoAddress, ModbusMap.DigitalCount)
            || ModbusMap.RangesOverlap(AiAddress, ModbusMap.AnalogRegisters, AoAddress, ModbusMap.AnalogRegisters))
        {
            error = UiText.ModbusAddressOverlap;
            return false;
        }

        error = "";
        return true;
    }

    private static string ExplainModbus(Exception ex, int port)
    {
        if (ex is System.Net.Sockets.SocketException socket)
        {
            if (socket.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused)
                return UiText.ModbusPortRefused(port);
            if (socket.SocketErrorCode == System.Net.Sockets.SocketError.AddressAlreadyInUse)
                return UiText.ModbusPortInUse(port);
        }

        var text = ex.Message;
        if (text.Contains("积极拒绝", StringComparison.Ordinal) || text.Contains("actively refused", StringComparison.OrdinalIgnoreCase))
            return UiText.ModbusPortRefused(port);
        if (text.Contains("只允许使用一次", StringComparison.Ordinal) || text.Contains("address already in use", StringComparison.OrdinalIgnoreCase))
            return UiText.ModbusPortInUse(port);
        return text;
    }

    private void ReloadOptionLists()
    {
        int protocol = _protocolIndex;
        int role = _roleIndex;
        ProtocolOptions = [UiText.ProtocolEip, UiText.ProtocolModbus];
        RoleOptions = [UiText.RoleMaster, UiText.RoleSlave];
        OnPropertyChanged(nameof(ProtocolOptions));
        OnPropertyChanged(nameof(RoleOptions));
        _protocolIndex = protocol;
        _roleIndex = role;
        OnPropertyChanged(nameof(ProtocolIndex));
        OnPropertyChanged(nameof(RoleIndex));
    }

    private void RaiseBusSurface()
    {
        OnPropertyChanged(nameof(IsModbus));
        OnPropertyChanged(nameof(IsMaster));
        OnPropertyChanged(nameof(ShowEip));
        OnPropertyChanged(nameof(ShowModbus));
        OnPropertyChanged(nameof(ShowSlave));
        OnPropertyChanged(nameof(ShowPoll));
        OnPropertyChanged(nameof(ShowRobotIp));
        OnPropertyChanged(nameof(DiPoints));
        OnPropertyChanged(nameof(DoPoints));
        OnPropertyChanged(nameof(AiInts));
        OnPropertyChanged(nameof(AiSigned));
        OnPropertyChanged(nameof(AiFloats));
        OnPropertyChanged(nameof(AoInts));
        OnPropertyChanged(nameof(AoSigned));
        OnPropertyChanged(nameof(AoFloats));
        OnPropertyChanged(nameof(DiTitle));
        OnPropertyChanged(nameof(DoTitle));
        OnPropertyChanged(nameof(AiTitle));
        OnPropertyChanged(nameof(AoTitle));
        OnPropertyChanged(nameof(IntGroup));
        OnPropertyChanged(nameof(SignedGroup));
        OnPropertyChanged(nameof(FloatGroup));
        OnPropertyChanged(nameof(RpiLabel));
        OnPropertyChanged(nameof(LocalIpLabel));
        OnPropertyChanged(nameof(ModbusHint));
        OnPropertyChanged(nameof(ProtocolLabel));
        OnPropertyChanged(nameof(RoleLabel));
        OnPropertyChanged(nameof(PortLabel));
        OnPropertyChanged(nameof(UnitLabel));
        OnPropertyChanged(nameof(DiAddressLabel));
        OnPropertyChanged(nameof(DoAddressLabel));
        OnPropertyChanged(nameof(AiAddressLabel));
        OnPropertyChanged(nameof(AoAddressLabel));
        RefreshDiCount();
        RefreshDiHex();
        DoOnCount = DoPoints.Count(p => p.IsOn);
    }

    private void AppendLog(string line)
    {
        _log.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ").AppendLine(line);
        // 只留最近一段，避免文本无限增长。
        if (_log.Length > 12000)
            _log.Remove(0, _log.Length - 8000);
        LogText = _log.ToString();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
