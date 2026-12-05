using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.AI;

namespace CubeGame.Avalonia.UI;

/// <summary>화면 상단 가운데에 해법 재생 순번(몇 번째 / 전체)과 남은 회전 수를 표시합니다.</summary>
public sealed class PlaybackBanner : Border
{
    private readonly TextBlock _count;
    private readonly TextBlock _detail;
    private readonly Slider _position;
    private readonly Button _first;
    private readonly Button _last;
    private readonly Button _previous;
    private readonly Button _next;
    private string _shown = "";
    private bool _syncingPosition;

    public PlaybackBanner(double rightPanelWidth, Action previous, Action next, Action<int> seek)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        // 왼쪽 조작부와 오른쪽 풀이 패널 사이의 상단에 둡니다.
        Margin = new Thickness(300, 64, rightPanelWidth, 0);
        MinWidth = 396;
        Padding = new Thickness(18, 8, 18, 10);
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Color.FromArgb(235, 10, 18, 36));
        BorderBrush = new SolidColorBrush(Color.FromRgb(70, 170, 255));
        BorderThickness = new Thickness(1.5);
        IsVisible = false;

        _count = new TextBlock
        {
            FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _detail = new TextBlock
        {
            FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(170, 215, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _position = new Slider
        {
            Minimum = 0, Maximum = 1, Width = 360, MinHeight = 28,
            SmallChange = 1, LargeChange = 10, TickFrequency = 1, IsSnapToTickEnabled = true,
            Margin = new Thickness(0, 4, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(70, 170, 255)),
            Background = new SolidColorBrush(Color.FromRgb(30, 45, 70)),
        };
        AutomationProperties.SetName(_position, "수순 위치");
        ToolTip.SetTip(_position, "손잡이를 끌어 원하는 회전 위치로 이동합니다. 0은 처음, 오른쪽 끝은 마지막이며 R2는 두 회전입니다.");
        _position.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (_position.IsEnabled && e.GetCurrentPoint(_position).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
                seek((int)Math.Round(_position.Value, MidpointRounding.AwayFromZero));
        }, RoutingStrategies.Tunnel); // Pause on grab, even before the thumb moves.
        _position.ValueChanged += (_, e) =>
        {
            if (!_syncingPosition && _position.IsEnabled) seek((int)Math.Round(e.NewValue, MidpointRounding.AwayFromZero));
        };
        var stack = new StackPanel { Spacing = 1 };
        stack.Children.Add(_detail);
        stack.Children.Add(_count);
        stack.Children.Add(_position);
        var navigation = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,6,*,6,*,6,*"), Width = 360,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
        };
        _first = NavigationButton("처음으로");
        _previous = NavigationButton("◀ 이전");
        _next = NavigationButton("다음 ▶");
        _last = NavigationButton("마지막으로");
        _first.Click += (_, _) => seek(0);
        _previous.Click += (_, _) => previous();
        _next.Click += (_, _) => next();
        _last.Click += (_, _) => seek((int)_position.Maximum);
        ToolTip.SetTip(_first, "수순 시작 전 배치(0회)로 바로 이동합니다.");
        ToolTip.SetTip(_last, "전체 수순을 적용한 마지막 배치로 바로 이동합니다.");
        ToolTip.SetTip(_previous, "자동 재생을 멈추고 직전 90° 회전을 역방향으로 되돌립니다.");
        ToolTip.SetTip(_next, "자동 재생을 멈추고 다음 90° 회전을 한 번 진행합니다. R2는 두 회전입니다.");
        navigation.Children.Add(_first);
        Grid.SetColumn(_previous, 2);
        navigation.Children.Add(_previous);
        Grid.SetColumn(_next, 4);
        navigation.Children.Add(_next);
        Grid.SetColumn(_last, 6);
        navigation.Children.Add(_last);
        stack.Children.Add(navigation);
        Child = stack;
    }

    private static Button NavigationButton(string label) => new()
    {
        Content = label, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(35, 65, 105)),
        FontSize = 12, MinHeight = 30, Padding = new Thickness(5, 3),
        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
    };

    public void Refresh(SolveController solver, bool externalBusy = false)
    {
        IsVisible = solver.IsPlaybackVisible || solver.HasNavigableSolution;
        if (!IsVisible)
        {
            _position.IsEnabled = _first.IsEnabled = _last.IsEnabled = _previous.IsEnabled = _next.IsEnabled = false;
            return;
        }
        _position.IsEnabled = !externalBusy && solver.CanSeekPlayback;
        _first.IsEnabled = !externalBusy && solver.CanStepBackward;
        _last.IsEnabled = !externalBusy && solver.CanStepForward;
        _previous.IsEnabled = !externalBusy && solver.CanStepBackward;
        _next.IsEnabled = !externalBusy && solver.CanStepForward;
        int total = solver.SolutionTurnCount;
        int position = solver.PlaybackPosition;
        int remaining = total - position;
        _syncingPosition = true;
        try
        {
            _position.Maximum = Math.Max(1, total);
            _position.Value = solver.PlaybackSeekTarget ?? position;
        }
        finally { _syncingPosition = false; }
        string phase = solver.PlaybackStageName;
        string state = solver.PlaybackSeekTarget is { } target ? $"수순 위치 이동 · {target}회"
            : solver.Step == PipelineStep.Done ? "재생 완료 · 처음/슬라이더로 이동 가능"
            : solver.IsPlaybackPaused ? "중지됨 · 처리로 이어서 / 슬라이더로 이동"
            : solver.IsRunning ? $"{solver.ExecutionLabel} 재생 중" : "수순 준비 · 슬라이더/다음으로 이동";
        if (!string.IsNullOrEmpty(phase)) state = phase + "\n" + state;
        string key = $"{state}|{position}|{total}";
        if (key == _shown) return;
        _shown = key;
        _detail.Text = state;
        _count.Text = $"{position} / {total}회 · 남은 {remaining}회";
        BorderBrush = new SolidColorBrush(solver.IsPlaybackPaused
            ? Color.FromRgb(200, 150, 60) : Color.FromRgb(70, 170, 255));
    }
}
