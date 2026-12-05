using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.Render;

namespace CubeGame.Avalonia.UI;

/// <summary>Three view-only presets occupy the former reset/dummy positions.</summary>
public sealed class ViewPresetPanel : Grid
{
    public ViewPresetPanel(Action<CubeViewPreset> choose)
    {
        Width = 254; Height = 74;
        Margin = new Thickness(20, 154, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        ColumnDefinitions = new ColumnDefinitions("126,8,120");
        RowDefinitions = new RowDefinitions("32,8,34");
        Add("시점 초기화", CubeViewPreset.Reference, 0, 0);
        Add("녹색 정면", CubeViewPreset.GreenFront, 2, 0);
        Add("녹색 왼쪽 · 빨강 오른쪽", CubeViewPreset.GreenRed, 0, 2, 3);

        void Add(string label, CubeViewPreset preset, int column, int row, int span = 1)
        {
            var button = new Button
            {
                Content = label, Tag = preset, FontSize = 12, Padding = new Thickness(5, 3),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(42, 45, 58)), Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(105, 110, 126)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
            };
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, "보는 각도만 변경합니다. 색상·입력 조건·배율·해법·회전 기록을 유지하고 자동 회전을 멈춥니다.");
            button.Click += (_, _) => choose(preset);
            SetColumn(button, column); SetColumnSpan(button, span); SetRow(button, row);
            Children.Add(button);
        }
    }
}
