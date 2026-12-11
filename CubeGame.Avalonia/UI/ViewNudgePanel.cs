using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CubeGame.Avalonia.UI;

/// <summary>왼쪽의 보기 조절 버튼: 위·아래·좌·우 기울이기와 화면 기준 시계·반시계 회전을 한 번에 일정 각도씩 합니다.</summary>
public sealed class ViewNudgePanel : Border
{
    public enum Nudge { Up, Down, Left, Right, Clockwise, CounterClockwise }

    public const double StepDegrees = 5;
    public const double PanelLeft = 310, PanelTop = 70;
    private const double Cell = 34, Gap = 4;

    public ViewNudgePanel(Action<Nudge> nudge, bool largeLayout = false)
    {
        double cell = largeLayout ? 64 : Cell;
        double gap = largeLayout ? 8 : Gap;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = largeLayout ? new Thickness(LeftPanelLayout.Left, LeftPanelLayout.NudgeTop, 0, 0) : new Thickness(PanelLeft, PanelTop, 0, 0);
        if (largeLayout)
        {
            Width = LeftPanelLayout.Width;
            Height = LeftPanelLayout.NudgeHeight;
        }
        Background = new SolidColorBrush(Color.FromArgb(200, 13, 20, 33));
        BorderBrush = new SolidColorBrush(Color.FromRgb(60, 90, 135));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = largeLayout ? new Thickness(LeftPanelLayout.Padding) : new Thickness(6, 4, 6, 6);
        var layout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(largeLayout ? "*,8,*,8,*" : $"{cell},{gap},{cell},{gap},{cell}"),
            RowDefinitions = new RowDefinitions(largeLayout ? $"18,8,{cell},{gap},{cell}" : $"18,{cell},{gap},{cell},{gap},{cell}"),
        };
        Child = layout;
        var title = new TextBlock
        {
            Text = $"보기 조절 · {StepDegrees:0}°", FontSize = largeLayout ? 13 : 11, FontWeight = FontWeight.SemiBold,
            Foreground = largeLayout ? Brushes.White : new SolidColorBrush(Color.FromRgb(185, 205, 225)),
            HorizontalAlignment = largeLayout ? HorizontalAlignment.Left : HorizontalAlignment.Center,
        };
        Grid.SetColumnSpan(title, 5);
        layout.Children.Add(title);

        Add(RotateIcon(clockwise: false), Nudge.CounterClockwise, largeLayout ? 2 : 1, 0, "반시계 방향 회전", "큐브를 화면에서 반시계 방향으로 돌립니다.");
        Add("▲", Nudge.Up, largeLayout ? 2 : 1, 2, "위로 돌리기", "큐브 앞면을 위로 굴려 아랫면이 더 보이게 합니다(오른쪽 버튼으로 위로 끄는 방향).");
        Add(RotateIcon(clockwise: true), Nudge.Clockwise, largeLayout ? 2 : 1, 4, "시계 방향 회전", "큐브를 화면에서 시계 방향으로 돌립니다.");
        Add("◀", Nudge.Left, largeLayout ? 4 : 3, 0, "왼쪽으로 돌리기", "큐브 앞면을 세로축 기준으로 왼쪽으로 돌립니다(오른쪽 버튼으로 왼쪽으로 끄는 방향).");
        Add("▶", Nudge.Right, largeLayout ? 4 : 3, 4, "오른쪽으로 돌리기", "큐브 앞면을 세로축 기준으로 오른쪽으로 돌립니다(오른쪽 버튼으로 오른쪽으로 끄는 방향).");
        Add("▼", Nudge.Down, largeLayout ? 4 : 5, 2, "아래로 돌리기", "큐브 앞면을 아래로 굴려 윗면이 더 보이게 합니다(오른쪽 버튼으로 아래로 끄는 방향).");

        void Add(object glyph, Nudge kind, int row, int column, string name, string tip)
        {
            if (largeLayout && glyph is Control icon)
                glyph = new Viewbox { Child = icon, Width = 26, Height = 26 };
            var button = new Button
            {
                Content = glyph, Width = largeLayout ? double.NaN : cell, Height = cell,
                Padding = new Thickness(0), FontSize = largeLayout ? 26 : 16,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(35, 48, 73)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(80, 110, 160)), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Focusable = false, Tag = kind,
            };
            AutomationProperties.SetName(button, name);
            ToolTip.SetTip(button, $"{tip} 한 번에 {StepDegrees:0}°씩 움직입니다.");
            button.Click += (_, _) => nudge(kind);
            Grid.SetRow(button, row); Grid.SetColumn(button, column);
            layout.Children.Add(button);
        }
    }

    /// <summary>회전 화살표를 글꼴 대신 벡터로 그립니다(iPad 내장 글꼴에는 ↻·↺ 글리프가 없음). 300° 호 + 화살촉.</summary>
    private static Control RotateIcon(bool clockwise)
    {
        // 중심(8,8) 반지름 5.5: 왼쪽 위(−150°)에서 시계 방향으로 왼쪽 아래(150°)까지. 반시계는 좌우 대칭.
        string X(double x) => (clockwise ? x : 16 - x).ToString(System.Globalization.CultureInfo.InvariantCulture);
        int sweep = clockwise ? 1 : 0;
        var arc = new global::Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse($"M {X(3.24)},5.25 A 5.5,5.5 0 1 {sweep} {X(3.24)},10.75"),
            Stroke = Brushes.White, StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round,
        };
        var head = new global::Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse($"M {X(1.7)},8.1 L {X(5.4)},9.5 L {X(1.2)},12.2 Z"),
            Fill = Brushes.White,
        };
        var icon = new Grid { Width = 16, Height = 16, IsHitTestVisible = false };
        icon.Children.Add(arc);
        icon.Children.Add(head);
        return icon;
    }
}
