using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
    private readonly List<Button> _buttons = new();
    private readonly TextBlock _title;
    private CubeNotationFrame _frame = CubeNotationFrame.Identity;
    private int _size;
    private readonly bool _expandedLayout;

    public LayerControlPanel(Action<RubikNotation.Move> turn, bool expandedLayout = false)
    {
        _turn = turn;
        _expandedLayout = expandedLayout;
        Width = expandedLayout ? double.NaN : 278;
        Height = expandedLayout ? double.NaN : 146;
        Margin = expandedLayout ? default : new Thickness(10, 532, 0, 0);
        HorizontalAlignment = expandedLayout ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        RequestedThemeVariant = ThemeVariant.Dark;
        _rows.Spacing = expandedLayout ? 8 : 5;
        var content = new StackPanel { Spacing = expandedLayout ? 10 : 5 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _title = new TextBlock
        {
            Text = "층 회전", Foreground = Brushes.White, FontSize = expandedLayout ? 16 : 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        header.Children.Add(_title);
        var reverseHint = new TextBlock
        {
            Text = "우클릭: 역방향", Foreground = Brushes.White, FontSize = expandedLayout ? 12 : 10,
            VerticalAlignment = VerticalAlignment.Center, MinHeight = 24,
        };
        Grid.SetColumn(reverseHint, 1);
        header.Children.Add(reverseHint);
        content.Children.Add(header);
        content.Children.Add(_rows);
        Child = new Border
        {
            Child = content, Padding = expandedLayout ? new Thickness(12) : new Thickness(9, 6), CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(expandedLayout ? (byte)255 : (byte)235, 13, 20, 33)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(60, 90, 135)), BorderThickness = new Thickness(1),
        };
        Refresh(3, false);
    }

    public void SetNotationReference(CubeNotationFrame frame) => _frame = frame;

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
                        Content = label, Tag = move, Foreground = Brushes.White, FontSize = _expandedLayout ? 22 : 12,
                        Height = _expandedLayout ? 64 : 28, MinWidth = _expandedLayout ? 64 : 0,
                        Margin = new Thickness(_expandedLayout ? 4 : 2, 0), Padding = new Thickness(2),
                        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                    };
                    AutomationProperties.SetName(button, $"{label} 층 회전");
                    ToolTip.SetTip(button, $"{label}: 해당 면에서 {(Math.Abs(coordinates[index]) == cube.Radius ? "바깥" : "안쪽")} 층을 90° 회전\n" +
                        "왼쪽 클릭: 정방향 · 오른쪽 클릭 / Shift+왼쪽 클릭: 역방향");
                    // Handle each press once; Button.Click remains for keyboard/accessibility activation.
                    button.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                    {
                        if (!button.IsEnabled) return;
                        var properties = e.GetCurrentPoint(button).Properties;
                        if (properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
                        {
                            _turn(_frame.ToModel(move with { Clockwise = !move.Clockwise }));
                            e.Handled = true;
                        }
                        else if (properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                        {
                            // A right+left chord has already turned on the right press.
                            if (!properties.IsRightButtonPressed)
                                _turn(_frame.ToModel(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? move with { Clockwise = !move.Clockwise } : move));
                            e.Handled = true;
                        }
                    }, RoutingStrategies.Tunnel);
                    button.Click += (_, _) => _turn(_frame.ToModel(move)); // Keyboard/accessibility activation.
                    Grid.SetColumn(button, index);
                    row.Children.Add(button);
                    _buttons.Add(button);
                }
                _rows.Children.Add(row);
            }
        }
        foreach (var button in _buttons) button.IsEnabled = !busy;
    }
}
