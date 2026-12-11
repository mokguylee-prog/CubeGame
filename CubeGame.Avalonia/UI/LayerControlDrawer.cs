using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CubeGame.Avalonia.UI;

/// <summary>하단 캡슐형 손잡이로 여닫는 층 회전 패널입니다.</summary>
public sealed class LayerControlDrawer : Grid
{
    private readonly LayerControlPanel _panel;
    private readonly Button _toggle;
    public bool IsOpen => _panel.IsVisible;

    public LayerControlDrawer(LayerControlPanel panel)
    {
        _panel = panel;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(306, 0, 306, 10);
        RowDefinitions = new RowDefinitions("Auto,Auto");
        panel.IsVisible = false;
        Children.Add(panel);
        _toggle = new Button
        {
            Width = 128, Height = 36,
            HorizontalAlignment = HorizontalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(8),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(80, 110, 150)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18), Focusable = false,
        };
        var icon = new StackPanel { Width = 24, Spacing = 4, IsHitTestVisible = false };
        for (int i = 0; i < 3; i++)
            icon.Children.Add(new Border { Height = 3, Background = Brushes.White, CornerRadius = new CornerRadius(2) });
        _toggle.Content = icon;
        _toggle.Click += (_, _) => SetOpen(!IsOpen);
        SetRow(_toggle, 1);
        Children.Add(_toggle);
        SetOpen(false);
    }

    public void SetOpen(bool open)
    {
        _panel.IsVisible = open;
        _toggle.Background = new SolidColorBrush(open ? Color.FromRgb(30, 90, 130) : Color.FromArgb(210, 20, 34, 54));
        AutomationProperties.SetName(_toggle, open ? "층 회전 닫기" : "층 회전 열기");
        ToolTip.SetTip(_toggle, open ? "층 회전 패널 닫기" : "층 회전 패널 열기");
    }
}
