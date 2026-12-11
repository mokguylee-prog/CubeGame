using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CubeGame.Avalonia.Game;

namespace CubeGame.Avalonia.UI;

public sealed class ScramblePanel : ThemeVariantScope
{
    private readonly RadioButton _fixedMode;
    private readonly RadioButton _randomMode;
    private readonly NumericUpDown _fixedCount;
    private readonly NumericUpDown _minimum;
    private readonly NumericUpDown _maximum;
    private readonly Button _start;
    private readonly Button _quick;
    private readonly TextBlock _status;
    private string _error = "";

    public ScramblePanel(Action<ScrambleSettings> start, Action? resetCube = null)
    {
        Width = LeftPanelLayout.Width;
        Height = resetCube is null ? LeftPanelLayout.ScrambleHeight - 40 : LeftPanelLayout.ScrambleHeight;
        Margin = new Thickness(LeftPanelLayout.Left, LeftPanelLayout.ScrambleTop, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RequestedThemeVariant = ThemeVariant.Dark;
        var content = new Grid
        {
            RowDefinitions = new RowDefinitions(resetCube is null
                ? "18,8,32,8,32,8,32,8,16" : "18,8,32,8,32,8,32,8,16,8,32"),
        };
        Child = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(240, 14, 18, 29)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(180, 135, 45)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(LeftPanelLayout.Padding), Child = content,
        };
        content.Children.Add(new TextBlock
        {
            Text = "큐브 섞기", Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeight.SemiBold,
        });
        _fixedMode = Mode("고정 회전", true);
        _randomMode = Mode("랜덤 회전", false);
        _fixedCount = Number(25, "고정 회전 수");
        _minimum = Number(10, "최소 회전 수");
        _maximum = Number(100, "최대 회전 수");
        var fixedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("104,70,*") };
        fixedRow.Children.Add(_fixedMode);
        Grid.SetColumn(_fixedCount, 1);
        fixedRow.Children.Add(_fixedCount);
        var unit = new TextBlock { Text = "회", Foreground = Brushes.White, Margin = new Thickness(8, 6, 0, 0) };
        Grid.SetColumn(unit, 2);
        fixedRow.Children.Add(unit);
        Grid.SetRow(fixedRow, 2);
        content.Children.Add(fixedRow);
        var randomRow = new Grid { ColumnDefinitions = new ColumnDefinitions("104,*,16,*") };
        randomRow.Children.Add(_randomMode);
        Grid.SetColumn(_minimum, 1);
        randomRow.Children.Add(_minimum);
        var range = new TextBlock
        {
            Text = "~", Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(range, 2);
        randomRow.Children.Add(range);
        Grid.SetColumn(_maximum, 3);
        randomRow.Children.Add(_maximum);
        Grid.SetRow(randomRow, 4);
        content.Children.Add(randomRow);
        _start = new Button
        {
            Content = "회전으로 섞기", Height = LeftPanelLayout.ButtonHeight, FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromRgb(155, 100, 0)), Foreground = Brushes.White,
            Padding = new Thickness(4, 2),
        };
        _quick = new Button
        {
            Content = "Quick 섞기", Height = LeftPanelLayout.ButtonHeight, FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromRgb(120, 60, 150)), Foreground = Brushes.White,
            Padding = new Thickness(4, 2),
        };
        ToolTip.SetTip(_start, "회전 애니메이션을 보면서 한 번씩 섞습니다.");
        ToolTip.SetTip(_quick, "같은 무작위 수순을 애니메이션 없이 즉시 적용합니다. 회전 기록은 그대로 남습니다.");
        _start.Click += (_, _) => Submit(quick: false);
        _quick.Click += (_, _) => Submit(quick: true);
        void Submit(bool quick)
        {
            if ((_fixedMode.IsChecked == true && _fixedCount.Value is null) ||
                (_randomMode.IsChecked == true && (_minimum.Value is null || _maximum.Value is null)))
            {
                _error = "회전 수를 입력하세요.";
                return;
            }
            if (_randomMode.IsChecked == true && _minimum.Value > _maximum.Value)
            {
                _error = "최소 회전 수가 최대보다 큽니다.";
                return;
            }
            _error = "";
            start(new ScrambleSettings(_randomMode.IsChecked == true ? ScrambleCountMode.Random : ScrambleCountMode.Fixed,
                (int)(_fixedCount.Value ?? 25), (int)(_minimum.Value ?? 10), (int)(_maximum.Value ?? 100), quick));
        }
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        buttons.Children.Add(_start);
        Grid.SetColumn(_quick, 2);
        buttons.Children.Add(_quick);
        Grid.SetRow(buttons, 6);
        content.Children.Add(buttons);
        _status = new TextBlock { FontSize = 11, Foreground = Brushes.White, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 16 };
        Grid.SetRow(_status, 8);
        content.Children.Add(_status);
        if (resetCube is not null)
        {
            var reset = new Button
            {
                Content = "큐브 초기화", FontSize = 13, FontWeight = FontWeight.Bold, Height = LeftPanelLayout.ButtonHeight,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(42, 45, 58)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(105, 110, 126)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(3),
            };
            AutomationProperties.SetName(reset, "큐브 초기화");
            ToolTip.SetTip(reset, "확인창에서 예를 선택하면 마지막으로 선택한 크기의 큐브를 완성 상태로 초기화합니다.");
            reset.Click += (_, _) => resetCube();
            Grid.SetRow(reset, 10);
            content.Children.Add(reset);
        }
        _fixedMode.IsCheckedChanged += (_, _) => _error = "";
        _randomMode.IsCheckedChanged += (_, _) => _error = "";
        Refresh(false, false, 0, 0, 0);
    }

    public void Refresh(bool busy, bool scrambling, int completed, int total, int historyCount)
    {
        _fixedMode.IsEnabled = _randomMode.IsEnabled = _start.IsEnabled = _quick.IsEnabled = !busy;
        _fixedCount.IsEnabled = !busy && _fixedMode.IsChecked == true;
        _minimum.IsEnabled = _maximum.IsEnabled = !busy && _randomMode.IsChecked == true;
        string status = !string.IsNullOrEmpty(_error) ? _error
            : scrambling ? $"섞는 중 {completed}/{total}회 · 누적 {historyCount}회"
            : total > 0 ? $"이번 {completed}/{total}회 · 누적 회전 기록 {historyCount}회"
            : $"범위는 양 끝 포함 · 누적 회전 기록 {historyCount}회";
        if (_status.Text != status)
        {
            _status.Text = status;
            ToolTip.SetTip(_status, status);
        }
        _status.Foreground = string.IsNullOrEmpty(_error) ? Brushes.White : Brushes.OrangeRed;
    }

    private static RadioButton Mode(string text, bool selected) => new()
    {
        Content = text, GroupName = "CubeScrambleCountMode", IsChecked = selected,
        Foreground = Brushes.White, FontSize = 12, MinHeight = LeftPanelLayout.ButtonHeight,
    };

    private static NumericUpDown Number(decimal value, string name)
    {
        var control = new NumericUpDown
        {
            Value = value, Minimum = 1, Maximum = ScrambleSettings.CountLimit, Increment = 1,
            FormatString = "0", ShowButtonSpinner = false, FontSize = 13,
            Height = LeftPanelLayout.ButtonHeight, Padding = new Thickness(5, 2), Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(6, 11, 21)),
        };
        AutomationProperties.SetName(control, name);
        ToolTip.SetTip(control, $"{name} (1~{ScrambleSettings.CountLimit}회)");
        return control;
    }
}
