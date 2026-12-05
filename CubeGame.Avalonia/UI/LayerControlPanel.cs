using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.UI;

public sealed class LayerControlPanel : ThemeVariantScope
{
    private readonly Action<RubikNotation.Move> _turn;
    private readonly StackPanel _rows = new() { Spacing = 5 };
    private readonly CheckBox _reverse;
    private readonly List<Button> _buttons = new();
    private int _size;

    public LayerControlPanel(Action<RubikNotation.Move> turn)
    {
        _turn = turn;
        Width = 278;
        Height = 146;
        Margin = new Thickness(10, 532, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RequestedThemeVariant = ThemeVariant.Dark;
        var content = new StackPanel { Spacing = 5 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = "층 회전 · 고정면 기준", Foreground = Brushes.White, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        });
        _reverse = new CheckBox { Content = "역방향", Foreground = Brushes.White, FontSize = 11, MinHeight = 24 };
        Grid.SetColumn(_reverse, 1);
        header.Children.Add(_reverse);
        content.Children.Add(header);
        content.Children.Add(_rows);
        Child = new Border
        {
            Child = content, Padding = new Thickness(9, 6), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(235, 13, 20, 33)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(60, 90, 135)), BorderThickness = new Thickness(1),
        };
        Refresh(3, false);
    }

    public void Refresh(int size, bool busy)
    {
        if (_size != size)
        {
            _size = size;
            _rows.Children.Clear();
            _buttons.Clear();
            var cube = new CubeNxN(size);
            foreach (var axis in new[] { LayerAxis.Y, LayerAxis.X, LayerAxis.Z })
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", size))) };
                var coordinates = axis == LayerAxis.Y ? cube.Layers.Reverse().ToArray() : cube.Layers.ToArray();
                for (int index = 0; index < coordinates.Length; index++)
                {
                    var move = new RubikNotation.Move(axis, coordinates[index], coordinates[index] > 0);
                    string label = RubikNotation.ToNotation(move, size);
                    var button = new Button
                    {
                        Content = label, Foreground = Brushes.White, FontSize = 12, Height = 28,
                        Margin = new Thickness(2, 0), Padding = new Thickness(2),
                        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                    };
                    ToolTip.SetTip(button, $"{label}: 해당 면에서 {(Math.Abs(coordinates[index]) == cube.Radius ? "바깥" : "안쪽")} 층을 90° 회전");
                    button.Click += (_, _) => _turn(_reverse.IsChecked == true ? move with { Clockwise = !move.Clockwise } : move);
                    Grid.SetColumn(button, index);
                    row.Children.Add(button);
                    _buttons.Add(button);
                }
                _rows.Children.Add(row);
            }
        }
        _reverse.IsEnabled = !busy;
        foreach (var button in _buttons) button.IsEnabled = !busy;
    }
}
