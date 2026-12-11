using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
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
    private Grid? _root;
    private CubeResetConfirmation? _resetConfirmation;
    private CubeNxN _cube = new(3);
    private readonly CubeRenderer _renderer = new();
    private readonly GameState _game = new();
    private readonly Input _input = new();
    private readonly Overlay _overlay = new();
    private readonly FrontReferenceCaption _frontReferenceCaption = new();
    private readonly SolveController _solver = new();   // ← AI 풀기 전담
    private readonly CubeColorInput _colorInput = new();
    private readonly CubeNotationReference _notationReference = new();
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
    private float _flipRemaining;           // 180° 위아래 반전 애니메이션의 남은 각도(라디안)
    private int _flipAxis;                  // 반전 중인 큐브 축(정면을 향한 축)
    private readonly UiSettingsStore.UiSettings _uiSettings;
    private static readonly Random Rng = new();
    // ── 솔루션 직접 입력 — 네이티브 TextBox ──────────────────────────
    private TextBox? _solutionBox;
    private CubeSolvePanel? _solverPanel;
    private ScramblePanel? _scramblePanel;
    private CubeSizePanel? _sizePanel;
    private LayerControlPanel? _layerPanel;
    private LayerControlDrawer? _layerDrawer;
    private PlaybackBanner? _playbackBanner;
    private SolvingGuideWindow? _guideWindow;
    private LblSolveChoiceWindow? _lblChoiceWindow;
    private TextBlock? _zoomLabel;
    // 색상 입력을 받아들일 수 없을 때 큐브 바로 위에 띄우는 경고입니다.
    private readonly TextBlock _cubeWarningText = new()
    {
        Foreground = new SolidColorBrush(Color.FromRgb(255, 236, 200)), FontSize = 14, FontWeight = FontWeight.SemiBold,
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
    };
    private Border? _cubeWarning;
    private DateTime _cubeWarningUntil;
    internal const double CubeWarningMaxWidth = 470;
    private readonly CubeView _cubeView;
    private readonly StickerColorPicker _colorPicker;
    private readonly FacePeekPanel _facePeekPanel;
    private readonly ViewPresetPanel _viewPresetPanel;
    private readonly ViewNudgePanel _viewNudgePanel;
    private readonly string? _stateDirectory;

    public MainWindow() : this(null) { }

    internal MainWindow(string? stateDirectory)
    {
        _stateDirectory = stateDirectory;
        InitializeComponent();
        Title = "3D Cube Game Simulator";
        Width = 1160; Height = 900;
        MinWidth = 1080; MinHeight = 880;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = null;
        _uiSettings = UiSettingsStore.Load(_stateDirectory);
        RestoreWindowPlacement();

        // 창 아이콘 설정
        try
        {
            var uri = new Uri("avares://CubeGame.Avalonia/Assets/icon.png");
            using var stream = AssetLoader.Open(uri);
            Icon = new WindowIcon(new Bitmap(stream));
        }
        catch { /* 아이콘 로드 실패 시 무시 */ }

        _cube = new CubeNxN(CubeSizeStore.Load(_stateDirectory));
        _solver.SetCubeSize(_cube.Size);
        Title = $"3D Cube Game Simulator · {_cube.Size}×{_cube.Size}";
        CubeColorScheme.ResetForPlay(_cube);
        CubeStateStore.Load(_cube, _renderer, _stateDirectory, colorInput: _colorInput, notationReference: _notationReference);

        // ── 레이아웃: CubeView + 수순 입력 + 오른쪽 풀이 패널 ─────────
        _cubeView = new CubeView(this);
        _colorPicker = new StickerColorPicker(_cubeView.ChooseColor, _cubeView.CloseColorPicker,
            _cubeView.ReleaseColorInput, _cubeView.ClearColorInputs);
        _facePeekPanel = new FacePeekPanel(_cubeView.ToggleFacePeek);
        _viewPresetPanel = new ViewPresetPanel(ApplyViewPreset, StartViewFlip, ToggleAutoRotate);
        _viewNudgePanel = new ViewNudgePanel(NudgeView, largeLayout: true);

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
            VerticalAlignment        = VerticalAlignment.Top,
            Margin                   = new Thickness(
                                           SolutionPanelOverlay.TextBoxLeft, SolutionPanelOverlay.TextBoxTop, 0, 0),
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
        grid.Children.Add(_cubeView);
        grid.Children.Add(_frontReferenceCaption);
        grid.Children.Add(_solutionBox);
        _zoomLabel = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(185, 205, 225)), FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(300, 0, 300, 104), IsHitTestVisible = false,
        };
        grid.Children.Add(_zoomLabel);
        grid.Children.Add(CreateSolutionButtons());
        _solverPanel = new CubeSolvePanel(_solver, _modelSetup, AiSolve,
            CopyToClipboardAsync, CopySolutionToClipboardAsync,
            () => SaveStateJson(), () => LoadStateJson(), SeekPlayback);
        _ = _modelSetup.CheckAsync();
        _solverPanel.UpdateStateCode(CubeStateCodec.Describe(_cube));
        grid.Children.Add(_solverPanel);
        // 스텝 패널: 이전/다음·위치 이동·순방향/중지/역방향·재생 속도. 손잡이로 큐브 화면 안에서 옮깁니다.
        _playbackBanner = new PlaybackBanner(300, () => StepPlayback(-1), () => StepPlayback(1), SeekPlayback,
            ProcessSolution, StopWork,
            speed => { _uiSettings.PlaybackSpeed = speed; UiSettingsStore.Save(_uiSettings, _stateDirectory); },
            _uiSettings.StepPanelX is { } x && _uiSettings.StepPanelY is { } y ? new Point(x, y) : null,
            _uiSettings.PlaybackSpeed,
            location =>
            {
                (_uiSettings.StepPanelX, _uiSettings.StepPanelY) = (location.X, location.Y);
                UiSettingsStore.Save(_uiSettings, _stateDirectory);
            });
        grid.Children.Add(_playbackBanner);
        _scramblePanel = new ScramblePanel(StartScramble, RequestCubeReset);
        grid.Children.Add(_scramblePanel);
        _sizePanel = new CubeSizePanel(ChangeCubeSize);
        _sizePanel.Refresh(_cube.Size, false);
        grid.Children.Add(_sizePanel);
        _layerPanel = new LayerControlPanel(move =>
        {
            if (!_solver.IsRunning && !_scrambling && _turn is null)
                RotateLayer(move.Axis, move.Layer, move.Clockwise);
        }, expandedLayout: true);
        _layerPanel.Refresh(_cube.Size, false);
        _layerDrawer = new LayerControlDrawer(_layerPanel);
        grid.Children.Add(_layerDrawer);
        SyncNotationReference();
        var help = new Button
        {
            Content = "해법 도움말 (H)", FontSize = 13, Width = LeftPanelLayout.Width, Height = LeftPanelLayout.ButtonHeight,
            Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(35, 48, 73)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(LeftPanelLayout.Left, LeftPanelLayout.HelpTop, 0, 0), Padding = new Thickness(8, 4),
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        ToolTip.SetTip(help, "LBL·CFOP·4×4/5×5 축소법 도움말을 엽니다. 단축키: H");
        help.Click += (_, _) => ShowSolvingGuide();
        grid.Children.Add(help);
        grid.Children.Add(_viewPresetPanel);
        grid.Children.Add(_viewNudgePanel);
        grid.Children.Add(_facePeekPanel);
        _cubeWarning = new Border
        {
            Child = _cubeWarningText, MaxWidth = CubeWarningMaxWidth, IsVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(235, 92, 38, 12)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(255, 170, 60)), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 9),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(_cubeWarning, "클릭하면 닫힙니다.");
        _cubeWarning.PointerPressed += (_, e) => { HideCubeWarning(); e.Handled = true; };
        grid.Children.Add(_cubeWarning);
        grid.Children.Add(_colorPicker);
        grid.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (_colorPicker.IsVisible && !new Rect(_colorPicker.Bounds.Size).Contains(e.GetPosition(_colorPicker)))
                _cubeView.CloseColorPicker();
        }, RoutingStrategies.Tunnel);
        Content = grid;
        _root = grid;

        KeyDown += OnKeyDown;
        KeyUp   += (_, e) => _input.OnKeyUp(e);
        Deactivated += (_, _) => _input.Reset();
        Closing += (_, _) => { _resetConfirmation?.Cancel(); _lblChoiceWindow?.Close(); _guideWindow?.Close(); _modelSetup.Cancel(); _solver.StopSolving(); SaveCubeState(); SaveWindowPlacement(); };
    }

    // ── 큐브 위 경고 ───────────────────────────────────────────────────
    private void ShowCubeWarning(string message)
    {
        if (_cubeWarning is null) return;
        _cubeWarningText.Text = "⚠ " + message;
        _cubeWarningUntil = DateTime.UtcNow.AddSeconds(8);
        _cubeWarning.IsVisible = true;
    }

    private void HideCubeWarning()
    {
        if (_cubeWarning is not null) _cubeWarning.IsVisible = false;
    }

    /// <summary>경고를 큐브(위쪽 숨은 면 버튼 포함) 바로 위 가운데에 두고, 양옆 300px 패널과 스텝 패널을 피합니다.</summary>
    private void PlaceCubeWarning(Rect cube, IEnumerable<Rect> faceButtons, double w, double h)
    {
        if (_cubeWarning is not { IsVisible: true } warning) return;
        if (DateTime.UtcNow >= _cubeWarningUntil) { warning.IsVisible = false; return; }
        double width = warning.Bounds.Width > 0 ? warning.Bounds.Width : CubeWarningMaxWidth;
        double height = warning.Bounds.Height > 0 ? warning.Bounds.Height : 60;
        double top = cube.Top;
        foreach (var b in faceButtons)
            if (b.Right > cube.Left && b.Left < cube.Right && b.Bottom <= cube.Top + 1) top = Math.Min(top, b.Top);
        double left = Math.Clamp(cube.Center.X - width / 2, 300, Math.Max(300, w - 300 - width));
        double y = Math.Max(10, top - height - 10);
        var rect = new Rect(left, y, width, height);
        if (_playbackBanner is { IsVisible: true } step && step.Bounds.Width > 0 && rect.Intersects(step.Bounds.Inflate(6)))
            y = Math.Max(y, step.Bounds.Bottom + 8);
        warning.Margin = new Thickness(left, Math.Min(y, Math.Max(10, h - height - 10)), 0, 0);
    }

    // ── 창 크기·위치·최대화 상태 기억 ────────────────────────────────────
    private WindowState _restoreWindowState = WindowState.Normal;

    /// <summary>지난번 보통 창 크기·위치를 적용하고, 최대화·전체 화면이었다면 창이 열린 뒤 다시 그 상태로 바꿉니다.</summary>
    private void RestoreWindowPlacement()
    {
        if (_uiSettings.WindowWidth is { } w && _uiSettings.WindowHeight is { } h)
        {
            Width = Math.Clamp(w, MinWidth, 16000);
            Height = Math.Clamp(h, MinHeight, 16000);
        }
        if (_uiSettings.WindowX is { } x && _uiSettings.WindowY is { } y)
        {
            // 모니터 구성이 바뀌어 저장 위치가 어느 화면에도 없으면 가운데에 엽니다.
            var screens = Screens?.All;
            var corner = new PixelPoint(x + 40, y + 20);
            if (screens is { Count: > 0 } && System.Linq.Enumerable.Any(screens, s => s.WorkingArea.Contains(corner)))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = new PixelPoint(x, y);
            }
        }
        _restoreWindowState = _uiSettings.WindowState switch
        {
            nameof(WindowState.Maximized) => WindowState.Maximized,
            nameof(WindowState.FullScreen) => WindowState.FullScreen,
            _ => WindowState.Normal,
        };
        Opened += (_, _) =>
        {
            if (_restoreWindowState != WindowState.Normal) WindowState = _restoreWindowState;
        };
        // 보통 상태일 때의 크기·위치만 기억합니다. 최대화 전환 중 크기 변화가 먼저 올 수 있어 한 박자 늦게 확인합니다.
        PropertyChanged += (_, e) =>
        {
            if (e.Property != ClientSizeProperty) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (WindowState != WindowState.Normal || !IsVisible || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
                (_uiSettings.WindowWidth, _uiSettings.WindowHeight) = (ClientSize.Width, ClientSize.Height);
            }, DispatcherPriority.Background);
        };
        PositionChanged += (_, e) => Dispatcher.UIThread.Post(() =>
        {
            if (WindowState != WindowState.Normal || !IsVisible) return;
            (_uiSettings.WindowX, _uiSettings.WindowY) = (Position.X, Position.Y);
        }, DispatcherPriority.Background);
    }

    private void SaveWindowPlacement()
    {
        if (WindowState == WindowState.Normal && ClientSize.Width > 0 && ClientSize.Height > 0)
        {
            (_uiSettings.WindowWidth, _uiSettings.WindowHeight) = (ClientSize.Width, ClientSize.Height);
            (_uiSettings.WindowX, _uiSettings.WindowY) = (Position.X, Position.Y);
        }
        _uiSettings.WindowState = WindowState is WindowState.Maximized or WindowState.FullScreen
            ? WindowState.ToString() : nameof(WindowState.Normal);
        UiSettingsStore.Save(_uiSettings, _stateDirectory);
    }

    // ── 키 입력 ─────────────────────────────────────────────────────────
    private void OnKeyDown(object? _, KeyEventArgs e)
    {
        if (_resetConfirmation is not null)
        {
            if (e.Key == Key.Escape) { _resetConfirmation.Cancel(); e.Handled = true; }
            return;
        }
        if (_cubeView.IsColorPickerOpen)
        {
            if (e.Key == Key.Escape) { _cubeView.CloseColorPicker(); e.Handled = true; }
            return;
        }
        if (e.Key == Key.Escape && _renderer.PeekFace is not null)
        { _cubeView.CloseFacePeek(); e.Handled = true; return; }
        if (_solutionBox?.IsKeyboardFocusWithin == true || _solverPanel?.IsKeyboardFocusWithin == true ||
            _scramblePanel?.IsKeyboardFocusWithin == true || _playbackBanner?.IsKeyboardFocusWithin == true) return;
        _input.OnKeyDown(e);
        switch (e.Key)
        {
            case Key.H:     ShowSolvingGuide(); break;
            case Key.T:     _game.ToggleAutoRotate(); break;
            case Key.U: RotateViewLayer(LayerAxis.Y,  1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.I: RotateViewLayer(LayerAxis.Y,  0, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.O: RotateViewLayer(LayerAxis.Y, -1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.J: RotateViewLayer(LayerAxis.X, -1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.K: RotateViewLayer(LayerAxis.X,  0, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.L: RotateViewLayer(LayerAxis.X,  1, !e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.Escape: Close(); break;
        }
    }

    // ── 큐브 조작 ───────────────────────────────────────────────────────
    private void ChangeCubeColor(CubeRenderer.StickerHit hit, Color target)
    {
        if (_turn is not null || _scrambling || _solver.IsRunning) return;
        var cubie = hit.Cubie;
        if (!_cube.IsLayer(cubie.GX) || !_cube.IsLayer(cubie.GY) || !_cube.IsLayer(cubie.GZ) ||
            !ReferenceEquals(_cube[cubie.GX, cubie.GY, cubie.GZ], cubie)) return;
        bool changed;
        int changedPieces;
        try
        {
            if (_cube.Size == 3)
            {
                var change = _colorInput.ChangeColor(_cube, cubie, hit.Face, target);
                changed = change.Changed; changedPieces = change.ChangedPieces;
            }
            else
            {
                var change = CubieColorEditor.ChangeColor(_cube, cubie, hit.Face, target);
                changed = change.Changed; changedPieces = change.ChangedPieces;
            }
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        { ShowCubeWarning(error.Message); return; }
        HideCubeWarning();
        if (changed)
        {
            _solver.Reset();
            _scrambleTotal = _scrambleCompleted = 0;
        }
        _solver.ReportStatus(_cube.Size == 3
            ? $"직접 지정 {_colorInput.Count}칸 유지 · 조각 {changedPieces}개 갱신\n미지정 칸은 가능한 배치로 계산합니다. 실물과 다르면 그 칸도 지정하세요."
            : $"조각 {changedPieces}개 교환 · 가운데 기준색 유지\n풀기로 해법을 다시 계산하세요.");
        SaveCubeState();
    }

    private void RotateLayer(LayerAxis axis, int layer, bool clockwise, bool fromSolver = false)
    {
        if (_turn is not null) return;
        _renderer.ClosePeek();

        _turnIsHistoryUndo = fromSolver && _solver.ConsumeHistoryOnCommit;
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
    private void ApplyViewPreset(CubeViewPreset preset)
    {
        _cubeView.CloseColorPicker();
        _flipRemaining = 0;
        var previous = _notationReference.ActiveFrame;
        var previousView = _renderer.ViewBasis; // 진행 중인 애니메이션의 현재 각도에서 이어서 돌립니다.
        if (!_notationReference.TryApplyViewPreset(preset, _cube, _renderer))
        {
            _solver.ReportStatus("센터색이 섞여 있어 녹색·빨강 기준 시점을 정할 수 없습니다. 시점 초기화 또는 마우스 드래그를 사용하세요.");
            return;
        }
        // Preserve the physical meaning of an already entered/copied sequence in the new view reference.
        if (_solutionBox is not null && previous.TryModelNotation(_solutionBox.Text ?? "", _cube.Size, out var model, out _))
            _solutionBox.Text = _notationReference.ActiveFrame.DisplayNotation(model, _cube.Size);
        SyncNotationReference();
        if (_game.AutoRotate) _game.ToggleAutoRotate();
        _cubeView.Focus();
        SaveCubeState();                         // 목적지 각도를 저장합니다.
        _renderer.AnimateViewFrom(previousView); // 색만 바뀌지 않고 큐브가 돌아가며 새 시점으로 이동합니다.
    }

    /// <summary>보기 조절 버튼: 앞면이 화살표 방향으로 움직이도록(오른쪽 버튼 드래그와 같은 방향) 5°씩 돌리고 부드럽게 이동합니다.</summary>
    internal void NudgeView(ViewNudgePanel.Nudge nudge)
    {
        _cubeView.CloseColorPicker();
        if (_game.AutoRotate) { _game.ToggleAutoRotate(); _viewPresetPanel.RefreshAutoRotate(false); }
        var from = _renderer.ViewBasis;       // 진행 중인 애니메이션의 현재 각도에서 이어서 돌립니다.
        float step = (float)(ViewNudgePanel.StepDegrees * Math.PI / 180);
        switch (nudge)
        {
            case ViewNudgePanel.Nudge.Up: _renderer.Rotate(step, 0); break;
            case ViewNudgePanel.Nudge.Down: _renderer.Rotate(-step, 0); break;
            case ViewNudgePanel.Nudge.Left: _renderer.Rotate(0, step); break;
            case ViewNudgePanel.Nudge.Right: _renderer.Rotate(0, -step); break;
            case ViewNudgePanel.Nudge.Clockwise: _renderer.RotateScreen(step); break;
            case ViewNudgePanel.Nudge.CounterClockwise: _renderer.RotateScreen(-step); break;
        }
        SaveCubeState();                      // 목적지 각도를 저장합니다.
        _renderer.AnimateViewFrom(from);
        _cubeView.Focus();
    }

    /// <summary>큐브를 위아래로 180° 뒤집어 보여 줍니다(흰색↔노랑). 다시 누르면 원래 보기로 돌아옵니다.</summary>
    private void StartViewFlip()
    {
        _cubeView.CloseColorPicker();
        if (_game.AutoRotate) _game.ToggleAutoRotate();
        // 정면을 향한 큐브 축으로 180° 돌려 윗면과 아랫면(흰색↔노랑)을 바꿉니다. 정면 면과 기울기는 유지합니다.
        if (_flipRemaining <= 0) _flipAxis = _renderer.UpsideDownFlipAxis();
        _flipRemaining += MathF.PI;
        _cubeView.Focus();
    }

    private void ChangeCubeSize(int size)
    {
        if (size == _cube.Size || _turn is not null || _scrambling || _solver.IsRunning) return;
        HideCubeWarning();
        _renderer.ClosePeek();
        SaveCubeState();
        _solver.SetCubeSize(size);
        _cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(_cube);
        _renderer.ResetView();
        bool loaded = CubeStateStore.Load(_cube, _renderer, _stateDirectory, colorInput: _colorInput, notationReference: _notationReference);
        if (size > 3)
        {
            CubeColorScheme.AlignForPlay(_cube);
        }
        _notationReference.RestoreSelectedView(_cube, _renderer);
        SyncNotationReference();
        _scrambleQueue = null;
        _scrambleTotal = _scrambleCompleted = 0;
        string finish = _solver.UseLblMode ? "LBL" : _solver.UseCfopMode ? "CFOP" : "AlphaCube";
        string guide = _solver.UseHistoryMode ? "섞거나 회전하여 이 크기의 새 기록을 만드세요."
            : size == 3 ? $"풀기로 {finish} 해법을 계산하세요." : $"센터 → 모서리 → 패리티 → {finish} 순서로 풉니다.";
        _solver.ReportStatus($"{size}×{size} 선택 · {(loaded ? "저장 상태 불러옴" : "새 큐브")}\n" + guide);
        Title = $"3D Cube Game Simulator · {size}×{size}";
        SaveCubeState();
    }

    private void ToggleAutoRotate()
    {
        _game.ToggleAutoRotate();
        _viewPresetPanel.RefreshAutoRotate(_game.AutoRotate);
        _cubeView.Focus();
    }

    private void RequestCubeReset()
    {
        if (_resetConfirmation is not null) return;
        _input.Reset();
        _resetConfirmation = new CubeResetConfirmation(CubeSizeStore.Load(_stateDirectory, _cube.Size), confirmed =>
        {
            if (_resetConfirmation is not { } dialog) return;
            _root!.Children.Remove(dialog);
            _resetConfirmation = null;
            if (confirmed) ResetCube();
            else _cubeView.Focus();
        });
        _root!.Children.Add(_resetConfirmation);
    }

    private void ResetCube()
    {
        HideCubeWarning();
        int size = CubeSizeStore.Load(_stateDirectory, _cube.Size);
        _renderer.ClosePeek();
        _turn = null;
        _flipRemaining = 0;
        _scrambleQueue = null;
        _scrambling = false;
        _scrambleStopRequested = false;
        _scrambleTotal = _scrambleCompleted = 0;
        _solver.SetCubeSize(size);
        if (_cube.Size != size) _cube = new CubeNxN(size);
        _colorInput.Clear();
        CubeColorScheme.ResetForPlay(_cube); // Physical reference: white U, orange F, green R.
        _renderer.ResetViewAngle();          // 사용자가 맞춘 확대·축소 배율은 유지합니다.
        _notationReference.RestoreSelectedView(_cube, _renderer);
        SyncNotationReference();
        if (_game.AutoRotate) _game.ToggleAutoRotate();
        _viewPresetPanel.RefreshAutoRotate(false);
        _sizePanel?.Refresh(size, false);
        _layerPanel?.Refresh(size, false);
        Title = $"3D Cube Game Simulator · {size}×{size}";
        SaveCubeState();
        _cubeView.Focus();
    }

    // ── 고정 / 범위 내 랜덤 섞기 ─────────────────────────────────────────
    private void StartScramble(ScrambleSettings settings)
    {
        if (_solver.IsRunning || _scrambling || _turn is not null) return;
        _renderer.ClosePeek();
        int count;
        try { count = settings.ChooseCount(Rng, _previousRandomCount); }
        catch (ArgumentException error) { _solver.ReportStatus(error.Message); return; }
        if (settings.Mode == ScrambleCountMode.Random) _previousRandomCount = count;
        _solver.Reset(clearHistory: false);
        var moves = ScrambleSettings.CreateMoves(count, Rng, _cube.Size);
        if (settings.Quick)
        {
            // 애니메이션 없이 즉시 적용. 회전 기록은 회전 섞기와 똑같이 남겨 역순 풀기가 가능합니다.
            ScrambleSettings.ApplyInstantly(_cube, moves, move =>
            {
                _colorInput.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                _solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
            });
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
    private async void AiSolve()
    {
        if (_lblChoiceWindow is not null) { _lblChoiceWindow.Activate(); return; }
        if (_turn is not null || _scrambling || _solver.IsRunning)
        {
            _solver.ReportStatus("회전이나 섞기가 끝난 후 풀이를 시작하세요.");
            return;
        }
        LblStartMode startMode = LblStartMode.FromBeginning;
        if (_solver.UseLblMode && !CubeVerifier.IsSolved(_cube))
        {
            string fingerprint = CubeStateCodec.Fingerprint(_cube);
            try
            {
                var analysis = LblStageAnalyzer.Analyze(_cube);
                _lblChoiceWindow = new LblSolveChoiceWindow(analysis.Description);
                var choice = await _lblChoiceWindow.ShowDialog<LblStartMode?>(this);
                if (choice is null) return;
                if (!_solver.UseLblMode || _turn is not null || _scrambling || _solver.IsRunning ||
                    CubeStateCodec.Fingerprint(_cube) != fingerprint)
                {
                    _solver.ReportStatus("선택 중 큐브나 풀이 방식이 바뀌었습니다. 풀기를 다시 눌러 주세요.");
                    return;
                }
                startMode = choice.Value;
            }
            catch (System.Exception error)
            { _solver.ReportStatus($"LBL 단계 확인 실패: {error.Message}"); return; }
            finally { _lblChoiceWindow = null; }
        }
        _renderer.ClosePeek();
        _solver.RequestSolve(CubeStateCodec.Describe(_cube), _cube,
            _notationReference.Enabled ? _notationReference.GreenFrame : null, startMode);
    }

    /// <summary>스텝 패널의 순방향(+1)·역방향(-1) 자동 재생.</summary>
    private void ProcessSolution(int direction)
    {
        if (_turn is not null || _scrambling)
        {
            _solver.ReportStatus("회전이나 섞기가 끝난 후 재생을 시작하세요.");
            return;
        }
        _renderer.ClosePeek();
        _solver.ProcessSolution(_cube, direction, _notationReference.Enabled ? _notationReference.GreenFrame : null);
    }

    private void StepPlayback(int direction)
    {
        if (_scrambling || _turn is not null && !_turnFromSolver)
        {
            _solver.ReportStatus("수동 회전이나 섞기가 끝난 후 수순을 이동하세요.");
            return;
        }
        _solver.RequestPlaybackStep(direction, _cube,
            _notationReference.Enabled ? _notationReference.GreenFrame : null);
    }

    private void SeekPlayback(int position)
    {
        if (_scrambling || _cubeView.IsColorPickerOpen || _turn is not null && !_turnFromSolver) return;
        _renderer.ClosePeek();
        if (_game.AutoRotate) _game.ToggleAutoRotate();
        if (!_solver.RequestPlaybackSeek(position, _cube,
            _notationReference.Enabled ? _notationReference.GreenFrame : null)) return;
        if (_turn is null && _solver.TryApplyPlaybackSeek(_cube, _colorInput)) SaveCubeState();
    }

    // ── 큐브 상태 JSON 저장 / 불러오기 ───────────────────────────────────
    /// <summary>JSON 저장·불러오기에 쓰는 고정 파일(파일 선택 창 없이 항상 같은 이름).</summary>
    internal string SavedJsonPath => Path.Combine(CubeStateStore.StateDirectory(_stateDirectory), CubeStateStore.SavedJsonFileName);

    internal bool SaveStateJson()
    {
        try
        {
            File.WriteAllText(SavedJsonPath, CubeStateStore.Serialize(_cube, _renderer, _colorInput, _notationReference));
            _solver.ReportStatus($"큐브 상태를 저장했습니다 · {_cube.Size}×{_cube.Size}\n{CubeStateStore.SavedJsonFileName}");
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _solver.ReportStatus($"JSON 저장 실패: {error.Message}");
            return false;
        }
    }

    internal bool LoadStateJson()
    {
        if (IsStateBusy) { _solver.ReportStatus("회전·섞기·풀이가 끝난 후 불러오세요."); return false; }
        if (!File.Exists(SavedJsonPath))
        {
            _solver.ReportStatus($"저장된 JSON이 없습니다. 먼저 JSON 저장을 누르세요.\n{CubeStateStore.SavedJsonFileName}");
            return false;
        }
        string json;
        try { json = File.ReadAllText(SavedJsonPath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _solver.ReportStatus($"JSON 불러오기 실패: {error.Message}");
            return false;
        }
        return ImportStateJson(json, CubeStateStore.SavedJsonFileName);
    }

    private bool IsStateBusy => _turn is not null || _scrambling || _solver.IsRunning || _cubeView.IsColorPickerOpen;

    /// <summary>JSON 큐브 상태를 적용합니다. 검증에 실패하면 현재 큐브·보기·기록을 그대로 둡니다.</summary>
    internal bool ImportStateJson(string json, string name = "")
    {
        if (IsStateBusy) { _solver.ReportStatus("회전·섞기·풀이가 끝난 후 불러오세요."); return false; }
        var cube = new CubeNxN(3);
        var renderer = new CubeRenderer();
        var input = new CubeColorInput();
        var reference = new CubeNotationReference();
        bool hadView;
        try
        {
            cube = new CubeNxN(CubeStateStore.ReadSize(json));
            CubeColorScheme.ResetForPlay(cube);
            renderer.RestoreView(_renderer.CaptureView());
            hadView = CubeStateStore.Import(json, cube, renderer, input, reference);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            _solver.ReportStatus($"JSON 불러오기 실패: {error.Message}");
            return false;
        }

        _resetConfirmation?.Cancel();
        _renderer.ClosePeek();
        _flipRemaining = 0;
        if (cube.Size != _cube.Size)
        {
            SaveCubeState();               // 지금 크기의 상태는 크기별 저장 파일에 남깁니다.
            _solver.SetCubeSize(cube.Size);
            Title = $"3D Cube Game Simulator · {cube.Size}×{cube.Size}";
        }
        else _solver.Reset();              // 준비된 해법·회전 기록은 새 상태와 맞지 않습니다.
        _cube = cube;
        _renderer.RestoreView(renderer.CaptureView());
        _notationReference.CopyFrom(reference);
        if (!hadView) _notationReference.RestoreSelectedView(_cube, _renderer);
        _colorInput.Restore(_cube, input.Confirmed);
        _scrambleQueue = null;
        _scrambleTotal = _scrambleCompleted = 0;
        if (_game.AutoRotate) _game.ToggleAutoRotate();
        SyncNotationReference();
        SaveCubeState();
        _solver.ReportStatus($"JSON 큐브 상태를 불러왔습니다 · {_cube.Size}×{_cube.Size}" +
            (string.IsNullOrEmpty(name) ? "" : $"\n{name}") + " · 풀기로 해법을 계산하세요.");
        return true;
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
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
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
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(SolutionPanelOverlay.TextBoxLeft, SolutionPanelOverlay.ButtonsTop, 0, 0),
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
        if (!_notationReference.ActiveFrame.TryModelNotation(text, _cube.Size, out var modelNotation, out string error))
        {
            _solver.SolutionStatus = $"❌ {error}";
            return;
        }
        _solver.QueueFromNotation(modelNotation, _cube,
            _notationReference.Enabled ? _notationReference.GreenFrame : null);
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
        UpdateDisplayedState();
        try
        {
            CubeStateStore.Save(_cube, _renderer, _stateDirectory, colorInput: _colorInput, notationReference: _notationReference);
            CubeSizeStore.Save(_cube.Size, _stateDirectory);
        }
        catch (Exception error) { _solver.ReportStatus($"저장 실패: {error.Message}"); }
    }

    private void SyncNotationReference()
    {
        var frame = _notationReference.ActiveFrame;
        _renderer.NotationFrame = frame;
        _viewPresetPanel.Refresh(_notationReference.ViewPreset);
        _solverPanel?.SetNotationReference(frame, _notationReference.Enabled);
        _layerPanel?.SetNotationReference(frame);
        _frontReferenceCaption.SetReference(_notationReference.Enabled);
        if (_solutionBox is not null)
            ToolTip.SetTip(_solutionBox, _notationReference.Enabled
                ? "흰색 위(U) · 녹색 앞(F) · 빨강 오른쪽(R) 기준으로 수순을 입력하세요."
                : "흰색 위(U) · 주황 앞(F) · 녹색 오른쪽(R) 기준으로 수순을 입력하세요.");
        UpdateDisplayedState();
    }

    private void UpdateDisplayedState() => _solverPanel?.UpdateStateCode(CubeStateCodec.Describe(
        _notationReference.ActiveFrame.IsIdentity ? _cube : _notationReference.ActiveFrame.Reorient(_cube)));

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
        private DateTime? _zoomSaveAfter;
        private float _shownZoom = float.NaN;
        private bool _shownPeek;
        private CubeRenderer.StickerHit? _selectedSticker;
        public bool IsColorPickerOpen => _w._colorPicker.IsVisible;

        public CubeView(MainWindow w)
        {
            _w = w;
            Focusable = true;
            LostFocus += (_, _) => _w._input.Reset();
            PointerPressed += OnPointerPressed;
            PointerMoved += OnPointerMoved;
            PointerReleased += OnPointerReleased;
            PointerCaptureLost += (_, _) => EndViewDrag();
            PointerWheelChanged += OnPointerWheelChanged;
            _timer.Tick += (_, _) => { Tick(); InvalidateVisual(); };
            _timer.Start();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            _timer.Stop();
            base.OnDetachedFromVisualTree(e);
        }

        // ── 마우스 클릭 ──────────────────────────────────────────────────
        private void OnPointerPressed(object? _, PointerPressedEventArgs e)
        {
            var point = e.GetCurrentPoint(this);
            var pt = point.Position;
            if (IsColorPickerOpen) CloseColorPicker();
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

            if (pt.X < 300 || pt.X >= Bounds.Width - 300) return;
            if (_w._turn is not null || _w._scrambling || _w._solver.IsRunning) return;
            if (_w._renderer.HitTestSticker(pt, (int)Bounds.Width, (int)Bounds.Height, _w._cube) is { } hit)
            {
                if (_w._game.AutoRotate) _w._game.ToggleAutoRotate();
                if (CubieColorEditor.IsCenter(hit.Cubie))
                {
                    _w._solver.ReportStatus("가운데 조각은 기준색이므로 고정되어 있습니다.");
                    Consume(e);
                    return;
                }
                _selectedSticker = hit;
                _w._colorPicker.Open(hit.Cubie.FaceColors[(int)hit.Face], pt, Bounds.Size,
                    _w._cube.Size == 3, _w._colorInput.IsConfirmed(hit.Cubie, hit.Face), _w._colorInput.Count);
                Consume(e);
            }
        }

        public void ChooseColor(Color color)
        {
            if (_selectedSticker is { } hit) _w.ChangeCubeColor(hit, color);
            CloseColorPicker();
        }

        public void ToggleFacePeek(FaceDir face)
        {
            if (_w._turn is not null || _w._scrambling || _w._solver.IsRunning || IsColorPickerOpen) return;
            if (_w._game.AutoRotate) _w._game.ToggleAutoRotate();
            _w._renderer.TogglePeek(face);
            Focus(); InvalidateVisual();
        }

        public void CloseFacePeek()
        {
            CloseColorPicker();
            _w._renderer.ClosePeek();
            Focus(); InvalidateVisual();
        }

        public void ReleaseColorInput()
        {
            if (_selectedSticker is { } hit) _w._colorInput.Release(hit.Cubie, hit.Face);
            FinishReleasingInputs();
        }

        public void ClearColorInputs()
        {
            _w._colorInput.Clear();
            FinishReleasingInputs();
        }

        private void FinishReleasingInputs()
        {
            _w.HideCubeWarning();
            _w._solver.ReportStatus($"직접 지정 {_w._colorInput.Count}칸 · 현재 색상은 유지합니다.\n다음 색상 선택부터 남은 입력 조건으로 계산합니다.");
            _w.SaveCubeState();
            CloseColorPicker();
        }

        public void CloseColorPicker()
        {
            _w._colorPicker.IsVisible = false;
            _selectedSticker = null;
            InvalidateVisual();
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
                _w._renderer.Rotate(-(float)delta.Y * DragRadiansPerPixel, -(float)delta.X * DragRadiansPerPixel);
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

        private void OnPointerWheelChanged(object? _, PointerWheelEventArgs e)
        {
            var point = e.GetPosition(this);
            if (point.X < 300 || point.X >= Bounds.Width - 300 || e.Delta.Y == 0) return;
            if (_w._renderer.ZoomByWheel(e.Delta.Y))
            {
                // Trackpad scrolls arrive rapidly; save once the gesture pauses.
                _zoomSaveAfter = DateTime.UtcNow.AddMilliseconds(250);
                InvalidateVisual();
            }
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
            bool peeking = _w._renderer.PeekFace is not null;
            if (_w._zoomLabel is not null) _w._zoomLabel.IsVisible = _w._layerDrawer?.IsOpen != true;
            if (_shownZoom != _w._renderer.Zoom || _shownPeek != peeking)
            {
                _shownZoom = _w._renderer.Zoom;
                _shownPeek = peeking;
                if (_w._zoomLabel is not null) _w._zoomLabel.Text = peeking
                    ? "숨은 면 편집 중 · 접으면 원래 크기로 복귀"
                    : $"휠 확대/축소 · {_shownZoom * 100:F0}%";
            }
            if (_zoomSaveAfter is { } deadline && DateTime.UtcNow >= deadline)
            {
                _zoomSaveAfter = null;
                _w.SaveCubeState();
            }
            // 뷰 회전
            var inp = _w._input;
            var r   = _w._renderer;
            if (!IsColorPickerOpen) r.AdvancePeek(0.016f);
            r.AdvanceViewTransition(0.016f);
            // 스텝 패널과 겹치지 않도록 큐브를 남는 공간으로 부드럽게 옮깁니다.
            r.Obstacle = _w._playbackBanner is { IsVisible: true } stepPanel && stepPanel.Bounds.Width > 0 ? stepPanel.Bounds : null;
            r.BottomOverlayHeight = _w._layerDrawer is { IsOpen: true } drawer ? drawer.Bounds.Height + 18 : 0;
            r.AdvanceLayout(0.016f);
            if (_w._flipRemaining > 0)
            {
                float step = MathF.Min(_w._flipRemaining, 0.13f);
                r.RotateAboutModelAxis(_w._flipAxis, step);
                _w._flipRemaining -= step;
                if (_w._flipRemaining <= 0.0001f) { _w._flipRemaining = 0; _w.SaveCubeState(); }
            }
            if (!IsColorPickerOpen)
            {
                if (inp.Left)  r.Rotate(0,  RotSpeed);
                if (inp.Right) r.Rotate(0, -RotSpeed);
                if (inp.Up)    r.Rotate(-RotSpeed, 0);
                if (inp.Down)  r.Rotate( RotSpeed, 0);
                if (_w._game.AutoRotate && !inp.Left && !inp.Right && !inp.Up && !inp.Down)
                    r.Rotate(0.003f, 0.005f);
            }

            // 레이어 애니메이션 진행
            if (_w._turn is not null)
            {
                float speed = _w._scrambling ? 0.13f : _w._cube.Size > 3 && _w._turnFromSolver ? 0.22f : 0.042f;
                // 스텝 패널의 재생 속도는 해법 재생 회전에만 적용합니다 (수동 회전·섞기는 그대로).
                if (_w._turnFromSolver && !_w._scrambling && _w._playbackBanner is { } banner)
                    speed = MathF.Min(1f, speed * (float)banner.Speed);
                _w._turn.Advance(speed);

                if (_w._turn.IsComplete)
                {
                    _w._cube.RotateLayer(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise);
                    _w._colorInput.RotateLayer(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise);
                    if (_w._turnIsHistoryUndo)
                        _w._solver.CommitHistoryUndo(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise);
                    else
                        _w._solver.RecordMove(_w._turn.Axis, _w._turn.Layer, _w._turn.Clockwise, fromSolver: _w._turnFromSolver);
                    if (_w._turnFromSolver) _w._solver.NotifyPlaybackTurnCommitted(_w._cube);
                    _w._turn = null;
                    _w._solver.TryApplyPlaybackSeek(_w._cube, _w._colorInput);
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
                else if (_w._solver.TryApplyPlaybackSeek(_w._cube, _w._colorInput))
                    _w.SaveCubeState();
                else if (_w._solver.HasPending)
                {
                    if (_w._solver.TryDequeueNext(out var a, out var l, out var cw))
                        _w.RotateLayer(a, l, cw, fromSolver: true);
                }
            }
            _w._solverPanel?.SetScrambling(_w._scrambling);
            _w._solverPanel?.SetTurning(_w._turn is not null || IsColorPickerOpen);
            _w._solverPanel?.Refresh();
            _w._playbackBanner?.Refresh(_w._solver, IsColorPickerOpen || _w._scrambling || _w._turn is not null && !_w._turnFromSolver,
                _w._scrambling);
            _w._scramblePanel?.Refresh(IsColorPickerOpen || _w._scrambling || _w._turn is not null || _w._solver.IsRunning,
                _w._scrambling, _w._scrambleCompleted, _w._scrambleTotal, _w._solver.HistoryCount);
            bool busy = IsColorPickerOpen || _w._scrambling || _w._turn is not null || _w._solver.IsRunning;
            _w._sizePanel?.Refresh(_w._cube.Size, busy);
            _w._viewPresetPanel.RefreshAutoRotate(_w._game.AutoRotate);
            _w._layerPanel?.Refresh(_w._cube.Size, busy);
            var faceButtons = r.FaceButtonBounds((int)Bounds.Width, (int)Bounds.Height, _w._cube);
            _w._facePeekPanel.Refresh(faceButtons, r.PeekFace, busy, _w._notationReference.ActiveFrame);
            if (_w._cubeWarning is { IsVisible: true })
                _w.PlaceCubeWarning(r.InspectionLayoutBounds((int)Bounds.Width, (int)Bounds.Height, _w._cube),
                    faceButtons.Values, Bounds.Width, Bounds.Height);
        }

        // ── 렌더 ─────────────────────────────────────────────────────────
        public override void Render(DrawingContext dc)
        {
            double w = Bounds.Width, h = Bounds.Height;
            if (w < 1 || h < 1) return;

            DrawSpaceTunnel(dc, w, h, _w._renderer.LayoutShift);
            _w._renderer.Render(dc, (int)w, (int)h, _w._cube, _w._turn, _selectedSticker);
            _w._overlay.Draw(dc, (int)w, (int)h, _w._game,
                _w._renderer.GetFrontFaceName(),
                _w._solver, showFrontFace: _w._renderer.PeekFace is null && _w._layerDrawer?.IsOpen != true,
                greenFront: _w._notationReference.Enabled, bottomControlsHeight: 70);
        }

        // ── 우주 터널 배경 ────────────────────────────────────────────────
        private static void DrawSpaceTunnel(DrawingContext dc, double w, double h, Vector shift)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(9, 10, 20)), null, new Rect(0, 0, w, h));

            // 배경 터널의 중심도 큐브를 따라갑니다.
            var cx = CubeRenderer.GetCubeCenterX((int)w) + shift.X;
            var cy = CubeRenderer.GetCubeCenterY((int)h) - 10 + shift.Y;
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
