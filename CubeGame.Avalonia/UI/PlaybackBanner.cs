using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CubeGame.Avalonia.AI;

namespace CubeGame.Avalonia.UI;

/// <summary>
/// 스텝 패널: 해법 재생 위치(몇 번째 / 전체), 위치 슬라이더, 한 회전 이동, 순방향·중지·역방향 자동 재생과
/// 재생 속도를 한곳에 모읍니다. 위쪽 손잡이를 끌어 큐브 화면 안에서 위치를 옮길 수 있습니다.
/// </summary>
public sealed class PlaybackBanner : Border
{
    public static readonly double[] SpeedSteps = [0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4];
    private const double SideMargin = 300; // 왼쪽 조작부·오른쪽 풀이 패널 폭
    // 숨겨져 있거나 아래쪽 공간이 모자라 잘린 상태에서도 패널 전체가 들어갈 높이로 제한합니다.
    private const double MinimumPanelHeight = 250;

    private readonly TextBlock _count;
    private readonly TextBlock _detail;
    private readonly Slider _position;
    private readonly Slider _speed;
    private readonly TextBlock _speedLabel;
    private readonly Button _first;
    private readonly Button _last;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _forward;
    private readonly Button _reverse;
    private readonly Button _stop;
    private readonly Border _handle;
    private readonly Action<double>? _speedChanged;
    private readonly Action<Point>? _moved;
    private string _shown = "";
    private bool _syncingPosition;
    private IPointer? _dragPointer;
    private Point _dragStart;
    private Thickness _dragOrigin;
    private Control? _host;
    // 사용자가 놓은(또는 저장된) 위치. null이면 큐브 보드 오른쪽 위에 붙입니다.
    // 화면에 쓰는 위치는 매번 이 값에서 창 크기에 맞춰 다시 계산하므로, 시작 중 창 크기가 잠시 달라도 저장 위치를 잃지 않습니다.
    private Point? _desired;
    public const double BoardInset = 10;

    public PlaybackBanner(double rightPanelWidth, Action previous, Action next, Action<int> seek,
        Action<int>? play = null, Action? stop = null, Action<double>? speedChanged = null,
        Point? location = null, double speed = 1, Action<Point>? moved = null)
    {
        _ = rightPanelWidth; // 위치는 이제 손잡이로 옮기며, 기본값은 큐브 화면 왼쪽 위입니다.
        _speedChanged = speedChanged;
        _moved = moved;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        _desired = location;
        Margin = location is { } start ? new Thickness(start.X, start.Y, 0, 0) : new Thickness(SideMargin + BoardInset, BoardInset, 0, 0);
        Width = 360;
        Padding = new Thickness(12, 0, 12, 10);
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Color.FromArgb(235, 10, 18, 36));
        BorderBrush = new SolidColorBrush(Color.FromRgb(70, 170, 255));
        BorderThickness = new Thickness(1.5);
        IsVisible = false;
        // 처음 보이거나 크기가 바뀌면(내용 줄 수 변화) 화면 밖으로 나가지 않게 다시 맞춥니다.
        SizeChanged += (_, _) => ApplyPlacement();

        _handle = new Border
        {
            Height = 22, Margin = new Thickness(-12, 0, -12, 4), Cursor = new Cursor(StandardCursorType.SizeAll),
            Background = new SolidColorBrush(Color.FromRgb(28, 52, 88)), CornerRadius = new CornerRadius(9, 9, 0, 0),
            Child = new TextBlock
            {
                Text = "⠿  스텝 · 끌어서 이동", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(170, 210, 250)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
            },
        };
        AutomationProperties.SetName(_handle, "스텝 패널 이동 손잡이");
        ToolTip.SetTip(_handle, "손잡이를 끌어 스텝 패널을 큐브 화면 안의 원하는 위치로 옮깁니다. 위치는 저장됩니다.");
        _handle.PointerPressed += OnHandlePressed;
        _handle.PointerMoved += OnHandleMoved;
        _handle.PointerReleased += (_, e) => { if (e.Pointer == _dragPointer) EndDrag(); };
        _handle.PointerCaptureLost += (_, _) => EndDrag();

        _count = new TextBlock
        {
            FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _detail = new TextBlock
        {
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(170, 215, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _position = new Slider
        {
            Minimum = 0, Maximum = 1, MinHeight = 28,
            SmallChange = 1, LargeChange = 10, TickFrequency = 1, IsSnapToTickEnabled = true,
            Margin = new Thickness(0, 2, 0, 0),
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
        stack.Children.Add(_handle);
        stack.Children.Add(_detail);
        stack.Children.Add(_count);
        stack.Children.Add(_position);

        var navigation = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,6,*,6,*,6,*"),
            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 2, 0, 0),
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
        AddColumn(navigation, _first, 0);
        AddColumn(navigation, _previous, 2);
        AddColumn(navigation, _next, 4);
        AddColumn(navigation, _last, 6);
        stack.Children.Add(navigation);

        var playback = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,6,*,6,*"),
            HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0),
        };
        _reverse = NavigationButton("◀◀ 역방향", Color.FromRgb(120, 75, 20));
        _stop = NavigationButton("■ 중지", Color.FromRgb(135, 35, 35));
        _forward = NavigationButton("순방향 ▶▶", Color.FromRgb(25, 105, 65));
        _reverse.Click += (_, _) => play?.Invoke(-1);
        _stop.Click += (_, _) => stop?.Invoke();
        _forward.Click += (_, _) => play?.Invoke(1);
        ToolTip.SetTip(_reverse, "현재 위치에서 처음(0회)까지 수순을 거꾸로 자동 재생합니다.");
        ToolTip.SetTip(_stop, "해법 계산, 수순 재생 또는 섞기를 중지합니다. 해법과 현재 위치는 유지됩니다.");
        ToolTip.SetTip(_forward, "현재 위치에서 마지막까지 수순을 자동 재생합니다. 중지 후에는 남은 수순을 이어서 실행합니다.");
        AddColumn(playback, _reverse, 0);
        AddColumn(playback, _stop, 2);
        AddColumn(playback, _forward, 4);
        stack.Children.Add(playback);

        var speedRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,54"), Margin = new Thickness(0, 6, 0, 0) };
        speedRow.Children.Add(new TextBlock
        {
            Text = "재생 속도", FontSize = 12, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        _speed = new Slider
        {
            Minimum = 0, Maximum = SpeedSteps.Length - 1, SmallChange = 1, LargeChange = 1, TickFrequency = 1,
            IsSnapToTickEnabled = true, MinHeight = 26, Value = SpeedIndex(speed),
            Foreground = new SolidColorBrush(Color.FromRgb(90, 200, 130)),
            Background = new SolidColorBrush(Color.FromRgb(30, 45, 70)),
        };
        AutomationProperties.SetName(_speed, "재생 속도");
        ToolTip.SetTip(_speed, "순방향·역방향·이전·다음 회전 애니메이션 속도입니다 (0.25× ~ 4×). 수동 회전 속도는 바뀌지 않습니다.");
        _speedLabel = new TextBlock
        {
            FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
        };
        _speed.ValueChanged += (_, _) => { UpdateSpeedLabel(); _speedChanged?.Invoke(Speed); };
        UpdateSpeedLabel();
        AddColumn(speedRow, _speed, 1);
        AddColumn(speedRow, _speedLabel, 2);
        stack.Children.Add(speedRow);
        // 다른 패널처럼 어두운 테마를 써서 비활성 버튼도 읽을 수 있게 합니다.
        Child = new ThemeVariantScope { RequestedThemeVariant = ThemeVariant.Dark, Child = stack };
    }

    public double Speed => SpeedSteps[Math.Clamp((int)Math.Round(_speed.Value), 0, SpeedSteps.Length - 1)];

    /// <summary>패널 왼쪽 위 모서리(부모 기준)입니다.</summary>
    public Point Location => new(Margin.Left, Margin.Top);

    private static int SpeedIndex(double speed)
    {
        int best = 0;
        for (int i = 1; i < SpeedSteps.Length; i++)
            if (Math.Abs(SpeedSteps[i] - speed) < Math.Abs(SpeedSteps[best] - speed)) best = i;
        return best;
    }

    private void UpdateSpeedLabel() => _speedLabel.Text = $"{Speed:0.##}×";

    private static void AddColumn(Grid grid, Control control, int column)
    {
        Grid.SetColumn(control, column);
        grid.Children.Add(control);
    }

    private static Button NavigationButton(string label, Color? fill = null) => new()
    {
        Content = label, Foreground = Brushes.White, Background = new SolidColorBrush(fill ?? Color.FromRgb(35, 65, 105)),
        FontSize = 12, MinHeight = 30, Padding = new Thickness(4, 3),
        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
    };

    // ── 손잡이로 이동 ────────────────────────────────────────────────────
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = Parent as Control;
        if (_host is not null) _host.SizeChanged += OnHostSizeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_host is not null) _host.SizeChanged -= OnHostSizeChanged;
        _host = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnHostSizeChanged(object? sender, SizeChangedEventArgs e) => ApplyPlacement();

    private void OnHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_host is null || !e.GetCurrentPoint(_handle).Properties.IsLeftButtonPressed) return;
        _dragPointer = e.Pointer;
        _dragStart = e.GetPosition(_host);
        _dragOrigin = Margin;
        e.Pointer.Capture(_handle);
        e.Handled = true;
    }

    private void OnHandleMoved(object? sender, PointerEventArgs e)
    {
        if (_host is null || e.Pointer != _dragPointer) return;
        var delta = e.GetPosition(_host) - _dragStart;
        MoveTo(new Point(_dragOrigin.Left + delta.X, _dragOrigin.Top + delta.Y));
        e.Handled = true;
    }

    private void EndDrag()
    {
        var pointer = _dragPointer;
        if (pointer is null) return;
        _dragPointer = null;
        if (pointer.Captured == _handle) pointer.Capture(null);
        _moved?.Invoke(Location);
    }

    /// <summary>사용자가 정한 위치로 옮깁니다(드래그·저장 복원). 실제 표시 위치는 큐브 화면 안으로 제한됩니다.</summary>
    public void MoveTo(Point target)
    {
        _desired = target;
        ApplyPlacement();
    }

    /// <summary>
    /// 저장 위치(없으면 보드 오른쪽 위)를 큐브 화면(왼쪽·오른쪽 조작부 사이) 안으로 제한해 표시합니다.
    /// 공간이 부족하면 창 안으로만 제한합니다.
    /// </summary>
    private void ApplyPlacement()
    {
        double hostWidth = _host?.Bounds.Width ?? 0, hostHeight = _host?.Bounds.Height ?? 0;
        double width = Bounds.Width > 0 ? Bounds.Width : Width;
        double height = Math.Max(Bounds.Height, MinimumPanelHeight);
        var target = _desired ?? (hostWidth > 0
            ? new Point(hostWidth - SideMargin - width - BoardInset, BoardInset)
            : new Point(Margin.Left, Margin.Top));
        double x = target.X, y = target.Y;
        if (hostWidth > 0)
        {
            double minX = SideMargin, maxX = hostWidth - SideMargin - width;
            if (maxX < minX) { minX = 0; maxX = Math.Max(0, hostWidth - width); }
            x = Math.Clamp(x, minX, maxX);
        }
        if (hostHeight > 0) y = Math.Clamp(y, 0, Math.Max(0, hostHeight - height));
        else y = Math.Max(0, y);
        if (x != Margin.Left || y != Margin.Top) Margin = new Thickness(x, y, 0, 0);
    }

    public void Refresh(SolveController solver, bool externalBusy = false, bool scrambling = false)
    {
        bool computing = solver.IsRunning && !solver.IsPlaybackVisible;
        IsVisible = solver.IsPlaybackVisible || solver.HasNavigableSolution || computing || scrambling;
        _stop.IsEnabled = solver.IsRunning || scrambling;
        if (!IsVisible)
        {
            _position.IsEnabled = _first.IsEnabled = _last.IsEnabled = _previous.IsEnabled = _next.IsEnabled = false;
            _forward.IsEnabled = _reverse.IsEnabled = false;
            return;
        }
        _position.IsEnabled = !externalBusy && solver.CanSeekPlayback;
        _first.IsEnabled = !externalBusy && solver.CanStepBackward;
        _last.IsEnabled = !externalBusy && solver.CanStepForward;
        _previous.IsEnabled = !externalBusy && solver.CanStepBackward;
        _next.IsEnabled = !externalBusy && solver.CanStepForward;
        _forward.IsEnabled = !externalBusy && solver.CanPlayForward;
        _reverse.IsEnabled = !externalBusy && solver.CanPlayBackward;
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
        string state = scrambling ? "섞는 중 · 중지로 멈출 수 있습니다"
            : computing ? "해법 계산 중 · 중지로 취소할 수 있습니다"
            : solver.PlaybackSeekTarget is { } target ? $"수순 위치 이동 · {target}회"
            : solver.Step == PipelineStep.Done ? "재생 완료 · 역방향/처음/슬라이더로 이동 가능"
            : solver.IsPlaybackPaused ? "중지됨 · 순방향/역방향으로 이어서 재생"
            : solver.IsReversePlayback ? $"{solver.ExecutionLabel} 역방향 재생 중"
            : solver.IsRunning ? $"{solver.ExecutionLabel} 재생 중" : "수순 준비 · 순방향 ▶▶ 또는 다음으로 이동";
        if (!string.IsNullOrEmpty(phase) && !scrambling && !computing) state = phase + "\n" + state;
        string key = $"{state}|{position}|{total}|{solver.IsReversePlayback}";
        if (key == _shown) return;
        _shown = key;
        _detail.Text = state;
        _count.Text = total > 0 ? $"{position} / {total}회 · 남은 {remaining}회" : "수순 없음";
        BorderBrush = new SolidColorBrush(solver.IsPlaybackPaused ? Color.FromRgb(200, 150, 60)
            : solver.IsReversePlayback ? Color.FromRgb(230, 150, 50) : Color.FromRgb(70, 170, 255));
    }
}
