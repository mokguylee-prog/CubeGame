using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace CubeGame.Avalonia.UI;

/// <summary>초기화는 명시적으로 예를 선택한 경우에만 실행합니다.</summary>
internal sealed class CubeResetConfirmation : UserControl
{
    private readonly Action<bool> _answer;
    private bool _answered;

    public CubeResetConfirmation(int size, Action<bool> answer)
    {
        _answer = answer;
        Background = new SolidColorBrush(Color.FromArgb(175, 0, 0, 0));
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Stretch;
        ZIndex = 1000;
        var layout = new Grid { RowDefinitions = new RowDefinitions("44,12,48,20,64") };
        var title = new TextBlock
        {
            Text = "큐브를 초기화할까요?", FontSize = 22, FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
        };
        layout.Children.Add(title);
        var message = new TextBlock
        {
            Text = $"현재 배치와 회전 기록을 지우고\n{size}×{size} 큐브를 완성 상태로 되돌립니다.",
            FontSize = 16, Foreground = new SolidColorBrush(Color.FromRgb(185, 205, 225)),
            TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetRow(message, 2); layout.Children.Add(message);
        var buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        var no = Choice("아니오", false, Color.FromRgb(42, 53, 72));
        var yes = Choice("예", true, Color.FromRgb(30, 100, 180));
        Grid.SetColumn(yes, 2); buttons.Children.Add(no); buttons.Children.Add(yes);
        Grid.SetRow(buttons, 4); layout.Children.Add(buttons);
        Content = new Border
        {
            Child = layout, Width = 480, Height = 240, Padding = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromRgb(13, 22, 38)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(90, 145, 200)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
        };
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => { if (!_answered) no.Focus(); });
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Cancel(); e.Handled = true; }
        };

        Button Choice(string label, bool confirmed, Color color)
        {
            var button = new Button
            {
                Content = label, FontSize = 20, Height = 64,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(color), Foreground = Brushes.White, CornerRadius = new CornerRadius(8),
            };
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) => Answer(confirmed);
            return button;
        }
    }

    public void Cancel() => Answer(false);

    private void Answer(bool confirmed)
    {
        if (_answered) return;
        _answered = true;
        _answer(confirmed);
    }
}
