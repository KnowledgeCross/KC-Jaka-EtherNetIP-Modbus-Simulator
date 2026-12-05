using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace JakaEipSimulator;

/// <summary>
/// 模拟量宽度。EtherNet/IP 用 32 位整数和浮点。
/// Modbus 按手册附录四：1–16 无符号 16 位，17–32 有符号 16 位，33–64 浮点。
/// </summary>
public enum AnalogKind
{
    Int32,
    UInt16,
    Int16,
    Float
}

/// <summary>一路 AI 或 AO。浮点固定显示 6 位小数，写出去的值与画面一致。</summary>
public sealed class AnalogPoint : INotifyPropertyChanged
{
    private string _text;
    private bool _available = true;

    /// <param name="kind">不传时按 EtherNet/IP：1–24 为 32 位整数，25 起为浮点。</param>
    public AnalogPoint(int number, bool writable, AnalogKind? kind = null)
    {
        Number = number;
        IsWritable = writable;
        Kind = kind ?? (EdsProfile.IsFloat(number) ? AnalogKind.Float : AnalogKind.Int32);
        ForModbus = kind.HasValue;
        IsFloat = Kind == AnalogKind.Float;
        Label = number.ToString("00", CultureInfo.InvariantCulture);
        _text = ZeroText;
        CommittedText = _text;
        RefreshTooltip();
    }

    public int Number { get; }

    public bool IsWritable { get; }

    public AnalogKind Kind { get; }

    /// <summary>Modbus 通道。EtherNet/IP 的点不带 kind，仍走原来的扫描器。</summary>
    public bool ForModbus { get; }

    public bool IsFloat { get; }

    public string ZeroText => IsFloat ? "0.000000" : "0";

    public bool IsReadOnly => !IsWritable;

    public string Label { get; }

    public string ToolTip { get; private set; } = "";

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

    /// <summary>输入框里的文字。提交成功后才和 CommittedText 一致。</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;
            _text = value;
            OnPropertyChanged();
        }
    }

    public string CommittedText { get; private set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    public void ApplyMap(bool available)
    {
        IsAvailable = available;
        RefreshTooltip();
    }

    public void RefreshTooltip()
    {
        var kind = IsWritable ? "AI" : "AO";
        var name = kind + Number.ToString("00", CultureInfo.InvariantCulture);
        ToolTip = IsAvailable
            ? (IsWritable ? UiText.AiTip(Number, Kind) : UiText.AoTip(Number, Kind))
            : UiText.MissingChannel(name);
        OnPropertyChanged(nameof(ToolTip));
    }

    public void CommitDisplay(string text)
    {
        CommittedText = text;
        Text = text;
    }

    public void Revert() => Text = CommittedText;

    public static string FormatInt(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string FormatFloat(float value) => value.ToString("0.000000", CultureInfo.InvariantCulture);

    public static bool TryParse(string text, AnalogKind kind, out int intValue, out float floatValue, out string display)
    {
        intValue = 0;
        floatValue = 0;
        display = "";
        var trimmed = text.Trim().Replace('\uFF0C', '.').Replace(',', '.');
        if (kind == AnalogKind.Float)
        {
            if (!float.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out floatValue))
                return false;
            if (float.IsNaN(floatValue) || float.IsInfinity(floatValue))
                return false;
            display = FormatFloat(floatValue);
            // 写进去的值跟画面上的 6 位小数一致，避免显示是 0 实际却发出一个很小的数。
            floatValue = float.Parse(display, CultureInfo.InvariantCulture);
            return true;
        }

        if (!int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue))
            return false;
        if (kind == AnalogKind.UInt16 && (intValue < 0 || intValue > ushort.MaxValue))
            return false;
        if (kind == AnalogKind.Int16 && (intValue < short.MinValue || intValue > short.MaxValue))
            return false;
        display = FormatInt(intValue);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
