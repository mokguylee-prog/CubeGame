using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.Render;

namespace CubeGame.Avalonia.UI;

/// <summary>View presets, auto rotation and cube reset share the 보기 변경 group.</summary>
public sealed class ViewPresetPanel : Border
{
    private readonly Dictionary<CubeViewPreset, Button> _buttons = new();

    private readonly Button _flip;
    private readonly Button? _autoRotate;
    private bool? _shownAutoRotate;

    public ViewPresetPanel(Action<CubeViewPreset> choose, Action? flip = null,
        Action? toggleAutoRotate = null, Action? resetCube = null)
    {
        bool hasActions = toggleAutoRotate is not null || resetCube is not null;
        Width = 278; Height = hasActions ? 188 : 98;
        Margin = new Thickness(10, 340, 0, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Background = new SolidColorBrush(Color.FromArgb(235, 13, 20, 33));
        BorderBrush = new SolidColorBrush(Color.FromRgb(60, 90, 135));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = hasActions ? new Thickness(9, 6, 9, 5) : new Thickness(9, 6);
        var layout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,6,*"),
            RowDefinitions = new RowDefinitions(hasActions ? "18,4,28,4,28,17,34,8,34" : "18,4,28,4,28"),
        };
        Child = layout;
        var title = new TextBlock
        {
            Text = "보기 변경", FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
        };
        Grid.SetColumnSpan(title, 3);
        layout.Children.Add(title);
        Add("시점 초기화", CubeViewPreset.Reference, 0, 2);
        Add("녹색 정면", CubeViewPreset.GreenFront, 2, 2);
        _flip = new Button
        {
            Content = "180° 반전", FontSize = 12, Padding = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromRgb(70, 52, 105)), Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(140, 115, 190)), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
        };
        AutomationProperties.SetName(_flip, "180° 반전 보기");
        ToolTip.SetTip(_flip, "큐브를 위아래로 180° 뒤집어 흰색과 노랑의 위치를 바꿔 봅니다. 정면 면과 기울기는 그대로이며 좌우 면도 바뀝니다.\n" +
            "한 번 더 누르면 원래 보기로 돌아옵니다. " +
            "회전 표기 기준·색상·해법 진행·회전 기록은 바뀌지 않습니다.");
        _flip.Click += (_, _) => flip?.Invoke();
        Grid.SetColumn(_flip, 0); Grid.SetColumnSpan(_flip, 3); Grid.SetRow(_flip, 4);
        layout.Children.Add(_flip);
        if (hasActions)
        {
            _autoRotate = AddAction("자동 회전: 꺼짐", toggleAutoRotate, 6);
            ToolTip.SetTip(_autoRotate, "큐브 시점의 자동 회전을 켜거나 끕니다.");
            var reset = AddAction("큐브 초기화", resetCube, 8);
            ToolTip.SetTip(reset, "마지막으로 선택한 크기의 큐브를 완성 상태로 초기화합니다.");
            RefreshAutoRotate(false);
        }
        Refresh(CubeViewPreset.Reference);

        Button AddAction(string label, Action? action, int row)
        {
            var button = new Button
            {
                Content = label, FontSize = 13, FontWeight = FontWeight.Bold, Width = 254, Height = 34,
                HorizontalAlignment = HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Center,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(42, 45, 58)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(105, 110, 126)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(3), IsEnabled = action is not null,
            };
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) => action?.Invoke();
            Grid.SetColumnSpan(button, 3); Grid.SetRow(button, row);
            layout.Children.Add(button);
            return button;
        }

        void Add(string label, CubeViewPreset preset, int column, int row, int span = 1)
        {
            var button = new Button
            {
                Content = label, Tag = preset, FontSize = 12, Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(42, 45, 58)), Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(105, 110, 126)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
            };
            AutomationProperties.SetName(button, label);
            ToolTip.SetTip(button, (preset == CubeViewPreset.Reference
                ? "흰색 위(U) · 주황 앞(F) · 녹색 오른쪽(R) 기준으로 보기와 회전 표기를 맞춥니다."
                : "흰색 위(U) · 녹색 앞(F) · 빨강 오른쪽(R) 기준으로 보기와 회전 표기를 맞춥니다.") +
                "\n색상·입력 조건·배율·해법 진행·회전 기록을 유지하고 자동 회전을 멈춥니다.");
            button.Click += (_, _) => choose(preset);
            Grid.SetColumn(button, column); Grid.SetColumnSpan(button, span); Grid.SetRow(button, row);
            layout.Children.Add(button);
            _buttons.Add(preset, button);
        }
    }

    public void RefreshAutoRotate(bool enabled)
    {
        if (_autoRotate is null || _shownAutoRotate == enabled) return;
        _shownAutoRotate = enabled;
        string label = enabled ? "자동 회전: 켜짐" : "자동 회전: 꺼짐";
        _autoRotate.Content = label;
        AutomationProperties.SetName(_autoRotate, label);
        _autoRotate.Background = new SolidColorBrush(enabled ? Color.FromRgb(55, 115, 190) : Color.FromRgb(42, 45, 58));
        _autoRotate.BorderBrush = enabled ? Brushes.White : new SolidColorBrush(Color.FromRgb(105, 110, 126));
        _autoRotate.BorderThickness = new Thickness(enabled ? 2 : 1);
    }

    public void Refresh(CubeViewPreset selected)
    {
        foreach (var (preset, button) in _buttons)
        {
            bool active = preset == selected;
            button.Background = new SolidColorBrush(active ? Color.FromRgb(30, 100, 180) : Color.FromRgb(42, 45, 58));
            button.BorderBrush = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(105, 110, 126));
            button.BorderThickness = new Thickness(active ? 2 : 1);
        }
    }
}
