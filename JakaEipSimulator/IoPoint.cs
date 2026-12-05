using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JakaEipSimulator;

/// <summary>界面上的一路 DI 或 DO。编号从 1 开始。</summary>
public sealed class IoPoint : INotifyPropertyChanged
{
    private bool _isOn;

    public IoPoint(int number, bool writable)
    {
        Number = number;
        IsWritable = writable;
        Label = number.ToString("00");
        RefreshTooltip();
    }

    /// <summary>语言切换或更换 EDS 后重写提示。</summary>
    public void RefreshTooltip()
    {
        var name = (IsWritable ? "DI" : "DO") + Number.ToString("00");
        ToolTip = IsAvailable
            ? (IsWritable ? UiText.DiTip(Number) : UiText.DoTip(Number))
            : UiText.MissingChannel(name);
        OnPropertyChanged(nameof(ToolTip));
    }

    public void ApplyMap(bool available)
    {
        IsAvailable = available;
        RefreshTooltip();
    }

    public int Number { get; }

    public bool IsWritable { get; }

    public string Label { get; }

    public string ToolTip { get; private set; } = "";

    private bool _available = true;

    /// <summary>这份 EDS 没有这一路时为 false，按钮变灰。</summary>
    public bool IsAvailable
    {
        get => _available;
        private set
        {
            if (_available == value)
                return;
            _available = value;
            OnPropertyChanged();
        }
    }

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value)
                return;
            _isOn = value;
            OnPropertyChanged();
            // 只有操作员拨动 DI 时才向外发送。设备刷新 DO 走 SetSilent，避免回写。
            if (IsWritable)
                Changed?.Invoke(this);
        }
    }

    public event Action<IoPoint>? Changed;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>用控制柜送来的值刷新，不触发发送。</summary>
    public void SetSilent(bool on)
    {
        if (_isOn == on)
            return;
        _isOn = on;
        OnPropertyChanged(nameof(IsOn));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
