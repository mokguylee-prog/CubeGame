using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.UI;

public sealed class StickerColorPicker : ThemeVariantScope
{
    private readonly List<(Button Button, Color Color)> _choices = new();
    private readonly TextBlock _hint;
    private readonly TextBlock _footer;
    private readonly StackPanel _inputControls;
    private readonly Button _release;
    private readonly Button _clear;

    public StickerColorPicker(Action<Color> choose, Action close, Action release, Action clear)
    {
        Width = 238;
        Height = 298;
        IsVisible = false;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RequestedThemeVariant = ThemeVariant.Dark;
        var stack = new StackPanel { Spacing = 7 };
        var heading = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        heading.Children.Add(new TextBlock
        {
            Text = "조각 색상 변경", Foreground = Brushes.White, FontSize = 13,
            FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        });
        var dismiss = new Button { Content = "×", Width = 28, Height = 26, Padding = default, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(dismiss, "색상 선택 닫기");
        dismiss.Click += (_, _) => close();
        Grid.SetColumn(dismiss, 1);
        heading.Children.Add(dismiss);
        stack.Children.Add(heading);
        _hint = new TextBlock
        {
            FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(180, 200, 220)),
        };
        stack.Children.Add(_hint);
        var colors = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), RowDefinitions = new RowDefinitions("36,6,36,6,36") };
        for (int index = 0; index < CubeColorScheme.Choices.Count; index++)
        {
            var choice = CubeColorScheme.Choices[index];
            var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            label.Children.Add(new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(choice.Color), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
            });
            label.Children.Add(new TextBlock { Text = $"{choice.Name} {choice.Code}", FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button
            {
                Content = label, Padding = new Thickness(6, 3), Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Stretch, BorderThickness = new Thickness(2), Tag = choice.Code,
            };
            AutomationProperties.SetName(button, $"{choice.Name} ({choice.Code})");
            ToolTip.SetTip(button, $"선택한 조각의 이 칸을 {choice.Name}으로 변경 · 가운데 기준색 유지");
            button.Click += (_, _) => choose(choice.Color);
            Grid.SetRow(button, index / 2 * 2);
            Grid.SetColumn(button, index % 2 * 2);
            colors.Children.Add(button);
            _choices.Add((button, choice.Color));
        }
        stack.Children.Add(colors);
        _footer = new TextBlock { FontSize = 10, Foreground = Brushes.Gray };
        stack.Children.Add(_footer);
        _inputControls = new StackPanel { Spacing = 4 };
        _release = new Button { Content = "이 칸 입력 해제", FontSize = 11, Padding = new Thickness(7, 3),
            Background = new SolidColorBrush(Color.FromRgb(35, 48, 73)), Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        _clear = new Button { Content = "입력 조건 전체 해제", FontSize = 11, Padding = new Thickness(7, 3),
            Background = new SolidColorBrush(Color.FromRgb(35, 48, 73)), Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        ToolTip.SetTip(_release, "현재 색상은 유지하고 이 칸의 지정 조건만 해제합니다.");
        ToolTip.SetTip(_clear, "현재 색상은 유지하고 직접 지정한 모든 조건을 해제합니다.");
        _release.Click += (_, _) => release();
        _clear.Click += (_, _) => clear();
        _inputControls.Children.Add(_release);
        _inputControls.Children.Add(_clear);
        stack.Children.Add(_inputControls);
        Child = new Border
        {
            Child = stack, Padding = new Thickness(10), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(14, 23, 40)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(110, 150, 195)), BorderThickness = new Thickness(1.5),
        };
    }

    public void Open(Color current, Point anchor, Size bounds, bool cumulative = true, bool confirmed = false, int count = 0)
    {
        Height = cumulative ? 306 : 230;
        _hint.Text = cumulative ? "직접 고른 칸은 유지하고\n나머지는 가능한 배치로 계산합니다." : "조각 구성·교환 조건을 맞춥니다.";
        _footer.Text = cumulative ? $"직접 지정 {count}칸 · 이 칸 {(confirmed ? "직접 지정됨" : "자동 계산됨")}" : "가운데 고정 · 해법·회전 기록 초기화";
        _inputControls.IsVisible = cumulative;
        _release.IsEnabled = confirmed;
        _clear.IsEnabled = count > 0;
        foreach (var (button, color) in _choices)
            button.BorderBrush = color == current ? Brushes.Yellow : new SolidColorBrush(Color.FromRgb(60, 80, 110));
        double x = Math.Clamp(anchor.X + 12, 300, Math.Max(300, bounds.Width - 300 - Width - 8));
        double y = Math.Clamp(anchor.Y + 12, 8, Math.Max(8, bounds.Height - Height - 8));
        Margin = new Thickness(x, y, 0, 0);
        IsVisible = true;
    }
}
