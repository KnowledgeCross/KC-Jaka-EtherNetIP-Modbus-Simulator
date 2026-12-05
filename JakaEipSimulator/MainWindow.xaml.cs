using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace JakaEipSimulator;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model = new();
    private readonly DispatcherTimer _timer;
    private bool _analogCommit;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        _model.PropertyChanged += OnModelPropertyChanged;

        // DO 只读刷新。DI 由按钮直接写入，不在这里回读。
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) => _model.Poll();
        _timer.Start();
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.LogText))
            LogBox.ScrollToEnd();
    }

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        await _model.ToggleConnectionAsync();
    }

    private void ClearDi_Click(object sender, RoutedEventArgs e)
    {
        _model.ClearDi();
    }

    private void ClearAnalog_Click(object sender, RoutedEventArgs e)
    {
        _model.ClearAnalog();
    }

    private void ChooseEds_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "EDS (*.eds)|*.eds",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == true)
            _model.LoadEds(dialog.FileName);
    }

    private void Analog_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
            CommitAnalog(box);
    }

    private void Analog_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box)
            return;
        e.Handled = true;
        CommitAnalog(box);
    }

    /// <summary>离开输入框或按回车才写入。写成非 0 时先确认。</summary>
    private void CommitAnalog(TextBox box)
    {
        if (_analogCommit || box.DataContext is not AnalogPoint point || point.IsReadOnly)
            return;
        _analogCommit = true;
        try
        {
            if (!_model.TryCommitAnalog(point, ConfirmAnalog))
                point.Revert();
        }
        finally
        {
            _analogCommit = false;
        }
    }

    private bool ConfirmAnalog(int number, string value)
    {
        return Confirm(
            UiText.AiWarningTitle,
            UiText.AiWarningBody(number, value, _model.IsConnected));
    }

    /// <summary>吃掉鼠标点击，避免按钮先把自己点亮。是否置位由确认框决定。</summary>
    private void Di_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is ToggleButton button)
            TryToggleDi(button);
    }

    /// <summary>空格和回车同样会拨动 DI，也要先经过确认。</summary>
    private void Di_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space && e.Key != Key.Enter)
            return;
        e.Handled = true;
        if (sender is ToggleButton button)
            TryToggleDi(button);
    }

    /// <summary>打开 DI 前警告。关掉不询问，全部关闭也不询问。</summary>
    private void TryToggleDi(ToggleButton button)
    {
        if (button.DataContext is not IoPoint point)
            return;

        bool turnOn = !point.IsOn;
        if (turnOn && !ConfirmTurnOn(point))
            return;

        point.IsOn = turnOn;
    }

    private bool ConfirmTurnOn(IoPoint point)
    {
        return Confirm(
            UiText.DiWarningTitle,
            UiText.DiWarningBody(point.Number, _model.IsConnected));
    }

    /// <summary>默认焦点在「取消」，回车不会误把信号发给控制柜。</summary>
    private bool Confirm(string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 480,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this,
            ResizeMode = ResizeMode.NoResize,
            FontFamily = FontFamily,
            FontSize = 13,
            Background = Background
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        DockPanel.SetDock(buttons, Dock.Bottom);

        var yes = new Button { Content = UiText.Continue, MinWidth = 96, Height = 32, Margin = new Thickness(0, 0, 8, 0) };
        var no = new Button { Content = UiText.Cancel, MinWidth = 96, Height = 32, IsCancel = true, IsDefault = true };
        yes.Click += (_, _) => dialog.DialogResult = true;
        buttons.Children.Add(yes);
        buttons.Children.Add(no);

        var root = new DockPanel { Margin = new Thickness(20) };
        root.Children.Add(buttons);
        root.Children.Add(new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap
        });
        dialog.Content = root;
        return dialog.ShowDialog() == true;
    }

    private void UseChinese_Click(object sender, RoutedEventArgs e)
    {
        _model.SetLanguage(false);
    }

    private void UseJapanese_Click(object sender, RoutedEventArgs e)
    {
        _model.SetLanguage(true);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _model.PropertyChanged -= OnModelPropertyChanged;
        _model.Shutdown();
        base.OnClosed(e);
    }
}
