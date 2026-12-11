using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace CubeGame.Avalonia.UI;

public sealed class CubeSizePanel : ThemeVariantScope
{
    private readonly Dictionary<int, Button> _sizes = new();

    public CubeSizePanel(Action<int> select)
    {
        Width = LeftPanelLayout.Width;
        Height = LeftPanelLayout.ButtonHeight;
        Margin = new Thickness(LeftPanelLayout.Left, LeftPanelLayout.SizeTop, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RequestedThemeVariant = ThemeVariant.Dark;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        foreach (int size in new[] { 3, 4, 5 })
        {
            var button = new Button
            {
                Content = $"{size}×{size}", FontSize = 13, FontWeight = FontWeight.SemiBold, Height = LeftPanelLayout.ButtonHeight,
                VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new Thickness(4, 2),
            };
            button.Click += (_, _) => select(size);
            ToolTip.SetTip(button, size == 3 ? "기본 3×3 큐브" : $"{size}×{size} 큐브 · 축소법 + AlphaCube / LBL / CFOP");
            Grid.SetColumn(button, (size - 3) * 2);
            row.Children.Add(button);
            _sizes.Add(size, button);
        }
        Child = row;
        Refresh(3, false);
    }

    public void Refresh(int selected, bool busy)
    {
        foreach (var (size, button) in _sizes)
        {
            button.IsEnabled = !busy;
            var color = size == selected ? Color.FromRgb(30, 100, 180) : Color.FromRgb(40, 45, 60);
            if (button.Tag is not bool wasSelected || wasSelected != (size == selected))
            {
                button.Background = new SolidColorBrush(color);
                button.BorderBrush = size == selected ? Brushes.White : new SolidColorBrush(Color.FromRgb(100, 110, 130));
                button.BorderThickness = new Thickness(size == selected ? 2 : 1);
                button.Tag = size == selected;
            }
        }
    }
}
