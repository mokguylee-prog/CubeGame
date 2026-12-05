using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Avalonia;

public partial class MainWindow : Window
{
    private CubeNxN _cube = new(3);
    private readonly CubeRenderer _renderer = new();
    private readonly GameState _game = new();
    private readonly Input _input = new();
    private readonly Overlay _overlay = new();
    private readonly SolveController _solver = new();   // ← AI 풀기 전담
    private readonly LocalModelSetup _modelSetup = new(); // 저장소에 없는 로컬 모델 확인·다운로드
    private LayerTurnAnimation? _turn;
    private Queue<(LayerAxis Axis, int Layer, bool Clockwise)>? _scrambleQueue;
    private bool _scrambling;
    private bool _scrambleStopRequested;
    private int _scrambleTotal;
    private int _scrambleCompleted;
    private int? _previousRandomCount;
    private bool _turnIsHistoryUndo;
    private bool _turnFromSolver;
    private static readonly Random Rng = new();

    // ── 솔루션 직접 입력 — 네이티브 TextBox ──────────────────────────
    private TextBox? _solutionBox;
    private CubeSolvePanel? _solverPanel;
    private ScramblePanel? _scramblePanel;
    private CubeSizePanel? _sizePanel;
    private LayerControlPanel? _layerPanel;
    private PlaybackBanner? _playbackBanner;
    private SolvingGuideWindow? _guideWindow;

    public MainWindow()
    {
        InitializeComponent();
        Title = "3D Cube Game Simulator";
        Width = 1160; Height = 900;
        MinWidth = 1080; MinHeight = 880;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = null;

        // 창 아이콘 설정
        try
        {
            var uri = new Uri("avares://CubeGame.Avalonia/Assets/icon.png");
            using var stream = AssetLoader.Open(uri);
            Icon = new WindowIcon(new Bitmap(stream));
        }
        catch { /* 아이콘 로드 실패 시 무시 */ }

        CubeStateStore.Load(_cube, _renderer);

        // ── 레이아웃: CubeView + 수순 입력 + 오른쪽 풀이 패널 ─────────
        var cubeView = new CubeView(this);

        _solutionBox = new TextBox
        {
            AcceptsReturn            = true,
            TextWrapping             = TextWrapping.Wrap,
            PlaceholderText          = "예: R U R' U' F' B L2 D ...",
            FontFamily               = new FontFamily("Courier New"),
            FontSize                 = 12,
            Width                    = SolutionPanelOverlay.TextBoxWidth,
            Height                   = SolutionPanelOverlay.TextBoxHeight,
            HorizontalAlignment      = HorizontalAlignment.Left,
            VerticalAlignment        = VerticalAlignment.Bottom,
            Margin                   = new Thickness(
                                           SolutionPanelOverlay.TextBoxLeft, 0, 0,
                                           SolutionPanelOverlay.TextBoxMarginBottom),
            Background               = new SolidColorBrush(Color.FromArgb(160, 8, 14, 28)),
            Foreground               = new SolidColorBrush(Color.FromArgb(255, 170, 225, 255)),
            BorderBrush              = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),  // 그리기로 대체
            BorderThickness          = new Thickness(0),
            Padding                  = new Thickness(4, 3),
            CaretBrush               = new SolidColorBrush(Colors.Cyan),
            SelectionBrush           = new SolidColorBrush(Color.FromArgb(120, 0, 150, 255)),
            MaxLines                 = 2,
        };

        var grid = new Grid();
        grid.Children.Add(cubeView);
        grid.Children.Add(_solutionBox);
        grid.Children.Add(CreateSolutionButtons());
        _solverPanel = new CubeSolvePanel(_solver, _modelSetup, AiSolve, ProcessSolution, StopWork,
            CopyToClipboardAsync, CopySolutionToClipboardAsync);
        _ = _modelSetup.CheckAsync();
        _solverPanel.UpdateStateCode(CubeStateCodec.Describe(_cube));
        grid.Children.Add(_solverPanel);
        _playbackBanner = new PlaybackBanner(rightPanelWidth: 300); // 풀이 패널 288 + 여백 12
        grid.Children.Add(_playbackBanner);
        _scramblePanel = new ScramblePanel(StartScramble);
        grid.Children.Add(_scramblePanel);
        _sizePanel = new CubeSizePanel(ChangeCubeSize);
        grid.Children.Add(_sizePanel);
        _layerPanel = new LayerControlPanel(move =>
        {
            if (!_solver.IsRunning && !_scrambling && _turn is null)
                RotateLayer(move.Axis, move.Layer, move.Clockwise);
        });
        grid.Children.Add(_layerPanel);
        var help = new Button
        {
            Content = "해법 도움말 · LBL / CFOP / 축소법 (H)", FontSize = 13,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(35, 48, 73)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(344, 14, 0, 0), Padding = new Thickness(12, 7),
        };
        help.Click += (_, _) => ShowSolvingGuide();
        grid.Children.Add(help);
        Content = grid;

        KeyDown += OnKeyDown;
        KeyUp   += (_, e) => _input.OnKeyUp(e);
        Closing += (_, _) => { _guideWindow?.Close(); _modelSetup.Cancel(); _solver.StopSolving(); SaveCubeState(); };
    }

    // ── 키 입력 ─────────────────────────────────────────────────────────
    private void OnKeyDown(object? _, KeyEventArgs e)
    {
        if (_solutionBox?.IsKeyboardFocusWithin == true || _solverPanel?.IsKeyboardFocusWithin == true ||
            _scramblePanel?.IsKeyboardFocusWithin == true) return;
        _input.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.Space: SelectCurrentFace(); break;
            case Key.R:     _game.Reset();       break;
            case Key.H:     ShowSolvingGuide(); break;
            case Key.T:     _game.ToggleAutoRotate(); break;
            case Key.U: RotateViewLayer(LayerAxis.Y,  1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.I: RotateViewLayer(LayerAxis.Y,  0, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.O: RotateViewLayer(LayerAxis.Y, -1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.J: RotateViewLayer(LayerAxis.X, -1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.K: RotateViewLayer(LayerAxis.X,  0, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.L: RotateViewLayer(LayerAxis.X,  1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.D1: case Key.NumPad1: _game.SetMode(CubeMode.Standard); break;
            case Key.D2: case Key.NumPad2: _game.SetMode(CubeMode.Current);  break;
            case Key.Escape: Close(); break;
        }
    }

    // ── 큐브 조작 ───────────────────────────────────────────────────────
    private void SelectCurrentFace() => _game.CheckMatch(_renderer.GetFrontFaceName());

    private void RotateLayer(LayerAxis axis, int layer, bool clockwise, bool fromSolver = false)
    {
        if (_turn is not null) return;

        _turnIsHistoryUndo = fromSolver && _solver.IsHistoryPlayback;
        _turnFromSolver = fromSolver;
        _turn = new LayerTurnAnimation(axis, layer, clockwise);
        if (_game.AutoRotate) _game.ToggleAutoRotate();
    }

    private void RotateViewLayer(LayerAxis viewGroup, int visualLayer, bool clockwise)
    {
        if (_solver.IsRunning || _scrambling) return;
        int coordinate = visualLayer == 0 ? (_cube.Size % 2 == 1 ? 0 : _cube.Layers[_cube.Size / 2])
            : visualLayer * _cube.Radius;
        var (axis, layer) = _renderer.ResolveViewLayer(viewGroup, coordinate);
        RotateLayer(axis, layer, clockwise);
    }

    // ── 큐브 리셋 ───────────────────────────────────────────────────────
    private void ChangeCubeSize(int size)
    {
        if (size == _cube.Size || _turn is not null || _scrambling || _solver.IsRunning) return;
        SaveCubeState();
        _solver.SetCubeSize(size);
        _cube = new CubeNxN(size);
        _renderer.ResetView();
        bool loaded = CubeStateStore.Load(_cube, _renderer);
        _scrambleQueue = null;
        _scrambleTotal = _scrambleCompleted = 0;
        string finish = _solver.UseLblMode ? "LBL" : "AlphaCube";
        string guide = _solver.UseHistoryMode ? "섞거나 회전하여 이 크기의 새 기록을 만드세요."
            : size == 3 ? $"풀기로 {finish} 해법을 계산하세요." : $"센터 → 모서리 → 패리티 → {finish} 순서로 풉니다.";
        _solver.ReportStatus($"{size}×{size} 선택 · {(loaded ? "저장 상태 불러옴" : "새 큐브")}\n" + guide);
        Title = $"3D Cube Game Simulator · {size}×{size}";
        SaveCubeState();
    }

    private void ResetCube()
    {
        _turn = null;
        _scrambleQueue = null;
        _scrambling = false;
        _scrambleTotal = _scrambleCompleted = 0;
        _solver.Reset();          // AI 풀기 상태 초기화
        _cube.Reset();
        _renderer.ResetView();
        SaveCubeState();
    }

    // ── 고정 / 범위 내 랜덤 섞기 ─────────────────────────────────────────
    private void StartScramble(ScrambleSettings settings)
    {
        if (_solver.IsRunning || _scrambling || _turn is not null) return;
        int count;
        try { count = settings.ChooseCount(Rng, _previousRandomCount); }
        catch (ArgumentException error) { _solver.ReportStatus(error.Message); return; }
        if (settings.Mode == ScrambleCountMode.Random) _previousRandomCount = count;
        _solver.Reset(clearHistory: false);
        var moves = ScrambleSettings.CreateMoves(count, Rng, _cube.Size);
        if (settings.Quick)
        {
            // 애니메이션 없이 즉시 적용. 회전 기록은 회전 섞기와 똑같이 남겨 역순 풀기가 가능합니다.
            ScrambleSettings.ApplyInstantly(_cube, moves, move => _solver.RecordMove(move.Axis, move.Layer, move.Clockwise));
            _scrambleQueue = null;
            _scrambleTotal = _scrambleCompleted = count;
            _scrambleStopRequested = false;
            SaveCubeState();
            _solver.ReportStatus($"Quick 섞기 완료 · {count}회 즉시 적용\n누적 회전 기록: {_solver.HistoryCount}회");
            return;
        }
        _scrambleQueue = new Queue<(LayerAxis, int, bool)>();
        foreach (var move in moves)
            _scrambleQueue.Enqueue((move.Axis, move.Layer, move.Clockwise));
        _scrambleTotal = count;
        _scrambleCompleted = 0;
        _scrambleStopRequested = false;
        _scrambling = true;
        _solver.ReportStatus($"{(settings.Mode == ScrambleCountMode.Fixed ? "고정" : "랜덤")} {count}회 섞기를 시작합니다.");
    }

    private void FinishScramble()
    {
        _scrambling = false;
        _scrambleQueue = null;
        _solver.ReportStatus($"섞기 {(_scrambleStopRequested ? "중지" : "완료")} · 실제 {_scrambleCompleted}회\n" +
            $"누적 회전 기록: {_solver.HistoryCount}회");
    }

    private void StopWork()
    {
        if (_scrambling)
        {
            _scrambleQueue?.Clear();
            _scrambleStopRequested = true;
            if (_turn is null) FinishScramble();
        }
        else _solver.StopSolving();
    }

    private void ShowSolvingGuide()
    {
        if (_guideWindow is not null) { _guideWindow.Activate(); return; }
        _guideWindow = new SolvingGuideWindow();
        _guideWindow.Closed += (_, _) => _guideWindow = null;
        _guideWindow.Show(this);
    }

    // ── AI 풀기 ─────────────────────────────────────────────────────────
    private void AiSolve()
    {
        if (_turn is not null || _scrambling)
        {
            _solver.ReportStatus("회전이나 섞기가 끝난 후 풀이를 시작하세요.");
            return;
        }
        _solver.RequestSolve(CubeStateCodec.Describe(_cube), _cube);
    }

    private void ProcessSolution()
    {
        if (_turn is not null || _scrambling)
        {
            _solver.ReportStatus("회전이나 섞기가 끝난 후 처리를 시작하세요.");
            return;
        }
        _solver.ProcessSolution(_cube);
    }

    // ── 클립보드 복사 ────────────────────────────────────────────────────
    internal async Task<bool> CopyToClipboardAsync(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null) return false;
        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch { return false; }
    }

    private async Task<bool> CopySolutionToClipboardAsync(string text)
    {
        if (!await CopyToClipboardAsync(text)) return false;
        SetSolutionInput(text);
        _solver.SolutionStatus = "해법을 복사하고 직접 입력란에 넣었습니다.";
        return true;
    }

    private async Task PasteSolutionFromClipboardAsync()
    {
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            string? text = clipboard is null ? null : await clipboard.TryGetTextAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                _solver.SolutionStatus = "클립보드에 붙여넣을 텍스트가 없습니다.";
                return;
            }
            SetSolutionInput(text);
            _solver.SolutionStatus = "클립보드 수순을 붙여넣었습니다. 실행을 누르세요.";
        }
        catch { _solver.SolutionStatus = "클립보드를 읽지 못했습니다. 다시 시도하세요."; }
    }

    private void SetSolutionInput(string text)
    {
        if (_solutionBox is null) return;
        _solutionBox.Text = text;
        _solutionBox.CaretIndex = 0;
        _solutionBox.Focus();
    }

    private Control CreateSolutionButtons()
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,*,4,*") };
        var paste = SolutionButton("붙여넣기", Color.FromRgb(25, 65, 115));
        var run = SolutionButton("▶ 실행", Color.FromRgb(20, 110, 55));
        var clear = SolutionButton("지우기", Color.FromRgb(65, 35, 35));
        paste.Click += async (_, _) => await PasteSolutionFromClipboardAsync();
        run.Click += (_, _) => ExecuteSolutionText();
        clear.Click += (_, _) => ClearSolutionText();
        ToolTip.SetTip(paste, "클립보드의 텍스트로 입력 내용을 바꿉니다. 입력란에서 ⌘V / Ctrl+V도 사용할 수 있습니다.");
        row.Children.Add(paste);
        Grid.SetColumn(run, 2);
        row.Children.Add(run);
        Grid.SetColumn(clear, 4);
        row.Children.Add(clear);
        return new ThemeVariantScope
        {
            RequestedThemeVariant = ThemeVariant.Dark, Child = row,
            Width = SolutionPanelOverlay.TextBoxWidth, Height = 26,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(SolutionPanelOverlay.TextBoxLeft, 0, 0, 60),
        };
    }

    private static Button SolutionButton(string label, Color color) => new()
    {
        Content = label, Background = new SolidColorBrush(color), Foreground = Brushes.White,
        FontSize = 12, Padding = new Thickness(3, 1), MinHeight = 26,
        HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
    };

    // ── 솔루션 직접 입력 실행 ───────────────────────────────────────────
    internal void ExecuteSolutionText()
    {
        if (_turn is not null || _scrambling)
        {
            _solver.SolutionStatus = "회전이나 섞기가 끝난 후 수순을 실행하세요.";
            return;
        }
        var text = _solutionBox?.Text ?? "";
        _solver.QueueFromNotation(text, _cube);
    }

    // ── 솔루션 입력 지우기 ──────────────────────────────────────────────
    internal void ClearSolutionText()
    {
        if (_solutionBox != null) _solutionBox.Text = "";
        _solver.SolutionStatus = "";
    }

    // ── 저장 ────────────────────────────────────────────────────────────
    private void SaveCubeState()
    {
        _solverPanel?.UpdateStateCode(CubeStateCodec.Describe(_cube));
        CubeStateStore.Save(_cube, _renderer);
    }

    // ════════════════════════════════════════════════════════════════════
    //  렌더링 + 게임 루프
    // ════════════════════════════════════════════════════════════════════
    private sealed class CubeView : Control
    {
        private readonly MainWindow _w;
        private readonly DispatcherTimer _timer = new(DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(16) };
        private const float RotSpeed = 0.04f;
        private const float DragRadiansPerPixel = 0.008f;
        private IPointer? _viewDragPointer;
        private Point _viewDragPosition;
        private bool _viewDragChanged;

        public CubeView(MainWindow w)
        {
            _w = w;
            Focusable = true;
            PointerPressed += OnPointerPressed;
            PointerMoved += OnPointerMoved;
            PointerReleased += OnPointerReleased;
            PointerCaptureLost += (_, _) => EndViewDrag();
            _timer.Tick += (_, _) => { Tick(); InvalidateVisual(); };
            _timer.Start();
        }

        // ── 마우스 클릭 ──────────────────────────────────────────────────
        private void OnPointerPressed(object? _, PointerPressedEventArgs e)
        {
            var point = e.GetCurrentPoint(this);
            var pt = point.Position;
            if (point.Properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
            {
                if (pt.X < 300 || pt.X >= Bounds.Width - 300) return;
                Focus();
                _viewDragPointer = e.Pointer;
                _viewDragPosition = pt;
                _viewDragChanged = false;
                e.Pointer.Capture(this);
                Cursor = new Cursor(StandardCursorType.SizeAll);
                if (_w._game.AutoRotate) _w._game.ToggleAutoRotate();
                Consume(e);
                return;
            }
            // A right click on the drawn controls must never run their left-click action.
            if (point.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
            Focus();

            if (Overlay.TryHitModeButton(pt, out var mode))
                { _w._game.SetMode(mode); Consume(e); return; }

            if (Overlay.HitSelectButton(pt))
                { _w.SelectCurrentFace(); Consume(e); return; }

            if (Overlay.HitRotationButton(pt))
                { _w._game.ToggleAutoRotate(); Consume(e); return; }

            if (Overlay.HitCubeResetButton(pt))
                { _w.ResetCube(); Consume(e); return; }

        }

        private void OnPointerMoved(object? _, PointerEventArgs e)
        {
            if (_viewDragPointer?.Id != e.Pointer.Id) return;
            var point = e.GetCurrentPoint(this);
            if (!point.Properties.IsRightButtonPressed) { EndViewDrag(); return; }
            var delta = point.Position - _viewDragPosition;
            _viewDragPosition = point.Position;
            if (delta.X != 0 || delta.Y != 0)
            {
                _w._renderer.Rotate((float)delta.Y * DragRadiansPerPixel, -(float)delta.X * DragRadiansPerPixel);
                _viewDragChanged = true;
                InvalidateVisual();
            }
            e.Handled = true;
        }

        private void OnPointerReleased(object? _, PointerReleasedEventArgs e)
        {
            if (_viewDragPointer?.Id != e.Pointer.Id || e.InitialPressMouseButton != MouseButton.Right) return;
            EndViewDrag();
            e.Handled = true;
        }

        private void EndViewDrag()
        {
            var pointer = _viewDragPointer;
            if (pointer is null) return;
            _viewDragPointer = null;
            Cursor = null;
            if (pointer.Captured == this) pointer.Capture(null);
            if (_viewDragChanged) _w.SaveCubeState();
            _viewDragChanged = false;
        }

        private void Consume(PointerPressedEventArgs e)
        { e.Handled = true; InvalidateVisual(); }

        // ── 게임 틱 ──────────────────────────────────────────────────────
        private void Tick()
        {
            // 뷰 회전
            var inp = _w._input;
            var r   = _w._renderer;
            if (inp.Left)  r.Rotate(0,  RotSpeed);
            if (inp.Right) r.Rotate(0, -RotSpeed);
            if (inp.Up)    r.Rotate(-RotSpeed, 0);
            if (inp.Down)  r.Rotate( RotSpeed, 0);
            if (_w._game.AutoRotate && !inp.Left && !inp.Right && !inp.Up && !inp.Down)
                r.Rotate(0.003f, 0.005f);

            // 레이어 애니메이션 진행
            if (_w._turn is not null)
            {
                float speed = _w._scrambling ? 0.13f : _w._cube.Size > 3 && _w._turnFromSolver ? 0.22f : 0.042f;
                _w._turn.Advance(speed);

                if (_w._turn.IsComplete)
                {
                    _w._cube.RotateLayer(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise);
                    if (_w._turnIsHistoryUndo)
                        _w._solver.CommitHistoryUndo(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise);
                    else
                        _w._solver.RecordMove(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise, fromSolver: _w._turnFromSolver);
                    if (_w._turnFromSolver) _w._solver.NotifyPlaybackTurnCommitted(_w._cube);
                    _w._turn = null;
                    if (_w._scrambling) _w._scrambleCompleted++;
                    _w.SaveCubeState();
                    if (_w._scrambling && _w._scrambleQueue is not { Count: > 0 })
                        _w.FinishScramble();

                    // ── 스크램블 큐 우선 ──────────────────────────────────
                    if (_w._scrambleQueue is { Count: > 0 })
                    {
                        var (sa, sl, scw) = _w._scrambleQueue.Dequeue();
                        _w.RotateLayer(sa, sl, scw);
                    }
                    // ── 솔루션 큐 ─────────────────────────────────────────
                    else if (_w._solver.TryDequeueNext(out var a, out var l, out var cw))
                        _w.RotateLayer(a, l, cw, fromSolver: true);
                    else if (!_w._solver.HasPending && _w._solver.IsRunning)
                        _w._solver.NotifyComplete(_w._cube);
                }
            }
            // 첫 이동 시작 (turn 없을 때)
            else if (_w._turn is null)
            {
                if (_w._scrambleQueue is { Count: > 0 })
                {
                    var (sa, sl, scw) = _w._scrambleQueue.Dequeue();
                    _w.RotateLayer(sa, sl, scw);
                }
                else if (_w._solver.HasPending)
                {
                    if (_w._solver.TryDequeueNext(out var a, out var l, out var cw))
                        _w.RotateLayer(a, l, cw, fromSolver: true);
                }
            }
            _w._solverPanel?.SetScrambling(_w._scrambling);
            _w._solverPanel?.SetTurning(_w._turn is not null);
            _w._solverPanel?.Refresh();
            _w._playbackBanner?.Refresh(_w._solver);
            _w._scramblePanel?.Refresh(_w._scrambling || _w._turn is not null || _w._solver.IsRunning,
                _w._scrambling, _w._scrambleCompleted, _w._scrambleTotal, _w._solver.HistoryCount);
            bool busy = _w._scrambling || _w._turn is not null || _w._solver.IsRunning;
            _w._sizePanel?.Refresh(_w._cube.Size, busy);
            _w._layerPanel?.Refresh(_w._cube.Size, busy);
        }

        // ── 렌더 ─────────────────────────────────────────────────────────
        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w < 1 || h < 1) return;

            DrawSpaceTunnel(dc, w, h);
            _w._renderer.Render(dc, (int)w, (int)h, _w._cube, _w._turn);
            _w._overlay.Draw(dc, (int)w, (int)h, _w._game,
                _w._renderer.GetDisplayLabel(_w._cube, _w._game.Mode),
                _w._solver);   // ← SolveController 전달
        }

        // ── 우주 터널 배경 ────────────────────────────────────────────────
        private static void DrawSpaceTunnel(DrawingContext dc, double w, double h)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(9, 10, 20)), null, new Rect(0, 0, w, h));

            var cx = CubeRenderer.GetCubeCenterX((int)w);
            var cy = CubeRenderer.GetCubeCenterY((int)h) - 10;
            var maxR = Math.Sqrt(w * w + h * h);

            for (int i = 0; i < 30; i++)
            {
                var angle  = i * Math.PI * 2 / 30.0;
                var wobble = Math.Sin(i * 1.73) * 0.16;
                var ex = cx + Math.Cos(angle + wobble) * maxR;
                var ey = cy + Math.Sin(angle + wobble) * maxR * 0.72;
                var color = i % 3 == 0 ? Color.FromArgb(82, 0, 214, 255)
                                       : Color.FromArgb(48, 148, 92, 255);
                dc.DrawLine(new Pen(new SolidColorBrush(color), i % 5 == 0 ? 1.5 : 0.8),
                    new Point(cx, cy), new Point(ex, ey));
            }

            for (int i = 1; i <= 13; i++)
            {
                var rx    = i * maxR / 14.0;
                var ry    = rx * 0.48;
                var alpha = (byte)Math.Max(16, 94 - i * 5);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(alpha, 0, 232, 255)), 1.1),
                    new Point(cx, cy), rx, ry);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.7), 130, 80, 255)), 0.9),
                    new Point(cx, cy), rx * 0.78, ry * 1.16);
            }

            for (int i = 0; i < 90; i++)
            {
                var x     = (i * 73)  % Math.Max(1, (int)w);
                var y     = (i * 151) % Math.Max(1, (int)h);
                var alpha = (byte)(80 + (i * 17) % 120);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 205, 242, 255)),
                    null, new Point(x, y), i % 7 == 0 ? 1.4 : 0.8, i % 7 == 0 ? 1.4 : 0.8);
            }

            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 0, 180, 255)),
                null, new Point(cx, cy), 72, 42);
        }
    }
}
