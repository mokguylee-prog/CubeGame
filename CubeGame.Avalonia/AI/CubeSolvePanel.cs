using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace CubeGame.Avalonia.AI;

/// <summary>Native controls keep mode selection, selectable codes, and status in separate rows.</summary>
public sealed class CubeSolvePanel : ThemeVariantScope
{
    private readonly SolveController _solver;
    private readonly LocalModelSetup _setup;
    private readonly Border _setupBox;
    private readonly TextBlock _setupText;
    private readonly ProgressBar _setupProgress;
    private readonly Button _setupButton;
    private readonly RadioButton _localMode;
    private readonly RadioButton _lblMode;
    private readonly RadioButton _cfopMode;
    private readonly RadioButton _historyMode;
    private bool _greenFront;
    private CubeNotationFrame _notationFrame = CubeNotationFrame.Identity;
    private CubeNotationFrame? _renderedFrame;
    private string? _renderedNotation;
    private SolveStage[]? _renderedStages;
    private int _renderedSize;
    private readonly Button _solve;
    private readonly Button _saveJson;
    private readonly Button _loadJson;
    private readonly Button _copyState;
    private readonly Button _copySolution;
    private readonly TextBox _stateCode;
    private readonly TextBox _solutionCode;
    private readonly TextBlock _model;
    private readonly TextBlock _status;
    private readonly TextBlock _solutionTitle;
    private readonly TextBlock _solutionNote;
    private bool _scrambling;
    private string? _solveTip;
    private bool _turning;
    private DateTime _stateCopiedUntil;
    private DateTime _solutionCopiedUntil;
    private List<RubikNotation.TokenSpan> _solutionSpans = new();
    private int _highlightedTurn = int.MinValue;

    /// <summary>처리·중지·역방향 재생은 스텝 패널(<see cref="UI.PlaybackBanner"/>)에 있습니다.</summary>
    private const double JsonButtonRow = 32;
    private readonly Action<int>? _seek;

    public CubeSolvePanel(SolveController solver, LocalModelSetup setup, Action solve,
        Func<string, Task<bool>> copy, Func<string, Task<bool>> copySolution,
        Action? saveJson = null, Action? loadJson = null, Action<int>? seek = null)
    {
        _seek = seek;
        _solver = solver;
        _setup = setup;
        Width = 288;
        Margin = new Thickness(0, 12, 12, 12);
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Stretch;
        RequestedThemeVariant = ThemeVariant.Dark;

        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        Child = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(245, 10, 15, 29)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(65, 103, 163)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = layout,
        };

        var controls = new StackPanel { Spacing = 6 };
        controls.Children.Add(Label("풀이 방식", 15, true));
        _localMode = ModeOption("로컬 모델로 풀기", solver.Method == SolveMethod.LocalModel);
        _lblMode = ModeOption("LBL 방식으로 풀기", solver.UseLblMode);
        _cfopMode = ModeOption("CFOP 방식으로 풀기", solver.UseCfopMode);
        _historyMode = ModeOption("기록 역순으로 풀기", solver.UseHistoryMode);
        _localMode.IsCheckedChanged += (_, _) =>
        {
            if (_localMode.IsChecked == true) _solver.SetMethod(SolveMethod.LocalModel);
            Refresh();
        };
        _lblMode.IsCheckedChanged += (_, _) =>
        {
            if (_lblMode.IsChecked == true) _solver.SetMethod(SolveMethod.Lbl);
            Refresh();
        };
        ToolTip.SetTip(_lblMode, "풀기를 누르면 기존 방식 또는 완료된 근접 단계부터 계산할지 선택합니다. 4×4·5×5는 필요하면 축소 후 LBL로 마무리합니다.");
        _cfopMode.IsCheckedChanged += (_, _) =>
        {
            if (_cfopMode.IsChecked == true) _solver.SetMethod(SolveMethod.Cfop);
            Refresh();
        };
        ToolTip.SetTip(_cfopMode, "모델 없이 Cross → F2L 쌍 맞추기 → OLL → PLL로 풉니다. OLL·PLL은 2-look이며 4×4·5×5는 축소 후 마무리합니다.");
        _historyMode.IsCheckedChanged += (_, _) =>
        {
            if (_historyMode.IsChecked == true)
            {
                _solver.UseHistoryMode = true;
                _solver.PreviewHistory();
            }
            Refresh();
        };
        _historyMode.Click += (_, _) => { _solver.PreviewHistory(); Refresh(); };
        var modes = new StackPanel();
        modes.Children.Add(_localMode);
        modes.Children.Add(_lblMode);
        modes.Children.Add(_cfopMode);
        modes.Children.Add(_historyMode);
        controls.Children.Add(modes);

        // 모델은 저장소에 없으므로(.ai-models는 git 제외) 없으면 여기서 받습니다.
        _setupText = Label("", 12);
        _setupText.LineHeight = 17;
        _setupProgress = new ProgressBar
        {
            Minimum = 0, Maximum = 1, Height = 6, MinHeight = 6,
            Foreground = new SolidColorBrush(Color.FromRgb(70, 170, 255)),
            Background = new SolidColorBrush(Color.FromRgb(30, 45, 70)),
        };
        _setupButton = ActionButton("모델 다운로드", Color.FromRgb(160, 95, 20));
        _setupButton.Click += (_, _) =>
        {
            if (_setup.State is LocalModelState.Installing or LocalModelState.Downloading) _setup.Cancel();
            else _ = _setup.InstallAsync();
            Refresh();
        };
        var setupStack = new StackPanel { Spacing = 7 };
        setupStack.Children.Add(_setupText);
        setupStack.Children.Add(_setupProgress);
        setupStack.Children.Add(_setupButton);
        _setupBox = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(42, 30, 12)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(170, 115, 40)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(9, 8),
            Child = setupStack,
        };
        controls.Children.Add(_setupBox);

        // 풀기는 가장 먼저 누르는 버튼이라 밝고 선명한 녹색으로 눈에 띄게 합니다.
        _solve = ActionButton("풀기", Color.FromRgb(22, 190, 80));
        _solve.FontWeight = FontWeight.Bold;
        _solve.FontSize = 14;
        _solve.Click += (_, _) => { solve(); Refresh(); };
        ToolTip.SetTip(_solve, "로컬 모델로 해법을 계산하여 표시합니다.");
        controls.Children.Add(_solve);
        _model = Label("", 11);
        _model.Foreground = new SolidColorBrush(Color.FromRgb(150, 215, 220));
        _model.MinHeight = 30;
        controls.Children.Add(_model);
        layout.Children.Add(controls);

        _stateCode = CodeBox("", 14);
        // 아래쪽 안쪽에 JSON 저장/불러오기 버튼을 두므로 그만큼 높이와 아래 여백을 더 줍니다.
        _stateCode.Height = 132 + JsonButtonRow;
        _stateCode.Padding = new Thickness(7, 5, 7, 5 + JsonButtonRow);
        _stateCode.LineHeight = 18;
        _stateCode.TextWrapping = TextWrapping.NoWrap;
        ToolTip.SetTip(_stateCode,
            "각 면을 정면에서 보며 왼쪽 위부터 읽은 9개 색입니다. |는 행 구분입니다.\n" +
            "W 흰색, Y 노랑, O 주황, R 빨강, B 파랑, G 초록.\n" +
            "화면을 돌려 보는 것과 관계없이 고정된 U/D/L/R/B/F 면을 사용합니다.");
        _copyState = CopyButton();
        _copyState.Click += async (_, _) =>
        {
            if (await copy(_stateCode.Text ?? "")) _stateCopiedUntil = DateTime.UtcNow.AddSeconds(1.5);
            Refresh();
        };
        var state = new StackPanel { Spacing = 5, Margin = new Thickness(0, 12, 0, 12) };
        state.Children.Add(Divider());
        state.Children.Add(Heading("큐브 현재 상태 코드", _copyState));
        var stateBox = new Grid();
        stateBox.Children.Add(_stateCode);
        state.Children.Add(stateBox);
        var legend = Label("U 위 · D 아래 · L 왼쪽 · R 오른쪽 · B 뒤 · F 앞\n" +
            "W 흰색 · Y 노랑 · O 주황 · R 빨강 · B 파랑 · G 초록", 10);
        legend.LineHeight = 15;
        legend.Foreground = new SolidColorBrush(Color.FromRgb(175, 190, 215));
        state.Children.Add(legend);
        _saveJson = ActionButton("JSON 저장", Color.FromRgb(30, 80, 95));
        _loadJson = ActionButton("JSON 불러오기", Color.FromRgb(70, 60, 110));
        _saveJson.Height = _loadJson.Height = 26;
        _saveJson.FontSize = _loadJson.FontSize = 11;
        _saveJson.Click += (_, _) => saveJson?.Invoke();
        _loadJson.Click += (_, _) => loadJson?.Invoke();
        ToolTip.SetTip(_saveJson, "현재 큐브 상태 코드(여섯 면)와 조각 배치·보기·입력 조건을 고정 파일 cube-saved.json에 저장합니다.\n" +
            "파일 선택 창 없이 바로 저장하며, 이전 저장 내용은 덮어씁니다.");
        ToolTip.SetTip(_loadJson, "고정 파일 cube-saved.json의 큐브 상태를 바로 불러옵니다. 크기가 다르면 그 크기로 바꾸며,\n" +
            "준비된 해법과 회전 기록은 새 상태에 맞지 않으므로 지웁니다.");
        // 상태 코드 상자 안쪽 아래에 겹쳐 둡니다(코드 글자는 위쪽 영역만 씀).
        var files = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,6,*"),
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(7, 0, 7, 6),
        };
        files.Children.Add(_saveJson);
        Grid.SetColumn(_loadJson, 2);
        files.Children.Add(_loadJson);
        stateBox.Children.Add(files);
        Grid.SetRow(state, 1);
        layout.Children.Add(state);

        _copySolution = CopyButton();
        _copySolution.Click += async (_, _) =>
        {
            if (await copySolution(_solutionCode?.Text ?? "")) _solutionCopiedUntil = DateTime.UtcNow.AddSeconds(1.5);
            Refresh();
        };
        var solution = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        _solutionTitle = Label("해법 수순", 13, true);
        solution.Children.Add(Heading(_solutionTitle, _copySolution));
        _solutionNote = Label("풀이 시작 시점의 전체 수순", 11);
        _solutionNote.Margin = new Thickness(0, 4, 0, 6);
        _solutionNote.Foreground = new SolidColorBrush(Color.FromRgb(175, 190, 215));
        Grid.SetRow(_solutionNote, 1);
        solution.Children.Add(_solutionNote);
        _solutionCode = CodeBox("풀이를 시작하면 해법 수순이 표시됩니다.", 14);
        _solutionCode.MinHeight = 70;
        _solutionCode.IsInactiveSelectionHighlightEnabled = true;
        _solutionCode.SelectionBrush = Brushes.Yellow;
        _solutionCode.SelectionForegroundBrush = Brushes.Black;
        ToolTip.SetTip(_solutionCode, "회전 기호를 클릭하면 그 회전까지 진행한 배치로 바로 이동합니다(재생 중이면 멈춤).\n" +
            "LBL·CFOP 단계는 빈 줄로 구분합니다. 회전 기호만 있어 그대로 복사해 실행할 수 있습니다.\n중지·이전·다음·완료 후에도 전체 해법을 유지하며, 현재 기호는 노란 배경·검은 글자로 표시합니다.");
        // 클릭(끌어서 선택하지 않은 경우)한 기호의 회전까지 이동합니다. TextBox가 먼저 처리해도 받습니다.
        _solutionCode.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || _solutionCode.SelectionStart != _solutionCode.SelectionEnd) return;
            SeekToCaret(_solutionCode.CaretIndex);
        }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        Grid.SetRow(_solutionCode, 2);
        solution.Children.Add(_solutionCode);
        _status = Label("", 12);
        _status.LineHeight = 17;
        _status.MinHeight = 34;
        _status.MaxHeight = 68;
        _status.TextTrimming = TextTrimming.CharacterEllipsis;
        _status.Margin = new Thickness(0, 8, 0, 0);
        Grid.SetRow(_status, 3);
        solution.Children.Add(_status);
        Grid.SetRow(solution, 2);
        layout.Children.Add(solution);
        Refresh();
    }

    /// <summary>
    /// 해법 글자 위치(caret)에 있는 회전 기호를 찾아, 그 기호까지 적용한 위치로 이동을 요청합니다.
    /// 노란 강조는 마지막으로 적용한 기호에 표시되므로 클릭한 기호가 그대로 강조됩니다. R2는 두 회전 뒤입니다.
    /// </summary>
    internal bool SeekToCaret(int caret)
    {
        if (_seek is null || !_solver.CanSeekPlayback) return false;
        foreach (var span in _solutionSpans)
        {
            if (caret < span.Start || caret > span.Start + span.Length) continue;
            _highlightedTurn = int.MinValue; // 같은 기호를 다시 눌러도 강조를 되살립니다.
            _seek(span.FirstTurn + span.TurnCount);
            Refresh();
            return true;
        }
        return false;
    }

    public void UpdateStateCode(string code)
    {
        if (_stateCode.Text != code) _stateCode.Text = code;
        _stateCode.FontSize = _solver.CubeSize == 5 ? 12 : 14;
        ToolTip.SetTip(_stateCode, $"각 면을 정면에서 보며 왼쪽 위부터 읽은 {_solver.CubeSize * _solver.CubeSize}개 색입니다. |는 행 구분입니다.\n" +
            "U 위 · D 아래 · L 왼쪽 · R 오른쪽 · B 뒤 · F 앞\nW 흰색 · Y 노랑 · O 주황 · R 빨강 · B 파랑 · G 초록");
        _copyState.IsEnabled = !string.IsNullOrEmpty(code);
        _stateCopiedUntil = DateTime.MinValue;
    }

    public void SetNotationReference(CubeNotationFrame frame, bool greenFront)
    {
        _notationFrame = frame;
        _greenFront = greenFront;
        Refresh();
    }

    public void Refresh()
    {
        // Update only changed text so a selection/scroll position survives animation ticks.
        if (_renderedNotation != _solver.SolutionNotation || _renderedSize != _solver.CubeSize ||
            !ReferenceEquals(_renderedFrame, _notationFrame) || !ReferenceEquals(_renderedStages, _solver.SolutionStages))
        {
            _renderedNotation = _solver.SolutionNotation;
            _renderedStages = _solver.SolutionStages;
            _renderedSize = _solver.CubeSize;
            _renderedFrame = _notationFrame;
            string displayed = _notationFrame.DisplayNotation(_solver.SolutionNotation, _solver.CubeSize);
            displayed = SolutionNotationLayout.SeparateStages(displayed, _solver.SolutionStages, _solver.CubeSize);
            _solutionCode.Text = displayed;
            _solutionSpans = RubikNotation.TokenSpans(displayed, _solver.CubeSize);
            _highlightedTurn = int.MinValue;
        }
        if (_highlightedTurn != _solver.HighlightedTurnIndex)
        {
            _highlightedTurn = _solver.HighlightedTurnIndex;
            var span = _solutionSpans.FirstOrDefault(s => _highlightedTurn >= s.FirstTurn && _highlightedTurn < s.FirstTurn + s.TurnCount);
            _solutionCode.CaretIndex = span.Start + span.Length;
            _solutionCode.SelectionStart = span.Start;
            _solutionCode.SelectionEnd = span.Start + span.Length;
        }
        bool idle = !_solver.IsRunning && !_scrambling && !_turning;
        _localMode.IsEnabled = _lblMode.IsEnabled = _cfopMode.IsEnabled = _historyMode.IsEnabled = idle;
        _solve.IsEnabled = idle && (_solver.Method != SolveMethod.LocalModel || _setup.IsReady);
        RefreshSetup();
        _loadJson.IsEnabled = idle;
        string solveLabel = _solver.UseHistoryMode ? "역수순 재생 시작" : "풀기";
        if (!Equals(_solve.Content, solveLabel)) _solve.Content = solveLabel;
        string model = _solver.UseHistoryMode ? $"누적 회전 기록: {_solver.HistoryCount}회\n선택하면 역수순을 미리 보여줍니다."
            : $"{_solver.ModelDescription}\n{StepLabel(_solver.Step, _solver.CubeSize)}";
        if (_model.Text != model) _model.Text = model;
        string status = string.IsNullOrEmpty(_solver.StatusMessage)
            ? "풀이 방식을 선택한 뒤 시작하세요." : _solver.StatusMessage;
        if (_status.Text != status)
        {
            _status.Text = status;
            _status.Foreground = _solver.Step == PipelineStep.Failed ? Brushes.OrangeRed : Brushes.White;
            ToolTip.SetTip(_status, status);
        }
        _copySolution.IsEnabled = !string.IsNullOrEmpty(_solver.SolutionNotation);
        string title = _solver.IsHistorySolution ? $"역수순 · {_solver.SolutionTurnCount}회"
            : _solver.SolutionTurnCount > 0 ? $"해법 수순 · {_solver.SolutionTurnCount}회" : "해법 수순";
        if (_solutionTitle.Text != title) _solutionTitle.Text = title;
        string note = _solver.IsHistorySolution ? "기록을 줄이지 않고 순서·방향을 반대로"
            : "풀이 시작 시점의 전체 수순";
        if (_solver.SolutionStages.Any(stage => SolutionNotationLayout.IsTeachingStage(stage)))
            note += " · 단계별 빈 줄 구분";
        note += _greenFront ? "\n흰색 U · 녹색 F · 빨강 R (보기 기준)" : "\n흰색 U · 주황 F · 녹색 R (보기 기준)";
        if (_solutionNote.Text != note) _solutionNote.Text = note;
        CopyLabel(_copyState, _stateCopiedUntil);
        CopyLabel(_copySolution, _solutionCopiedUntil);
    }

    private void RefreshSetup()
    {
        LocalModelState state = _setup.State;
        string solveTip = _solver.UseHistoryMode ? "표시된 역수순을 재생합니다."
            : _solver.UseLblMode ? "기존 방식 또는 현재 완료된 근접 단계부터 계산할지 선택합니다."
            : _solver.UseCfopMode ? "모델 없이 CFOP 4단계 해법을 계산하여 표시합니다."
            : _setup.IsReady ? "로컬 모델로 해법을 계산하여 표시합니다."
            : state == LocalModelState.Checking ? "모델 파일을 확인하는 중입니다." : "먼저 위에서 모델을 받으세요.";
        if (_solveTip != solveTip)
        {
            _solveTip = solveTip;
            ToolTip.SetTip(_solve, solveTip);
        }
        // 시작 시 확인(Checking) 중에는 상자를 숨겨, 모델이 있는 경우 깜빡이지 않게 합니다.
        _setupBox.IsVisible = _solver.Method == SolveMethod.LocalModel && state is not (LocalModelState.Ready or LocalModelState.Checking);
        if (!_setupBox.IsVisible) return;
        string size = _setup.ModelBytes > 0 ? $"{_setup.ModelBytes / 1_000_000.0:F1} MB" : "";
        string text = state switch
        {
            LocalModelState.EnvironmentMissing =>
                "AI 실행 환경과 모델이 없습니다.\nPython 패키지(PyTorch 등)를 설치하고 모델을 받습니다. 시간이 몇 분 걸릴 수 있습니다.",
            LocalModelState.ModelMissing => $"{_setup.ModelName} 모델이 없습니다 ({size}).\n한 번 받으면 오프라인으로 풉니다.",
            LocalModelState.ModelCorrupt => "모델 파일이 손상되었거나 버전이 다릅니다.\n다시 받으세요.",
            _ => _setup.Message,
        };
        if (_setupText.Text != text)
        {
            _setupText.Text = text;
            ToolTip.SetTip(_setupText, _setup.Message);
        }
        _setupText.Foreground = state == LocalModelState.Failed ? Brushes.OrangeRed : Brushes.White;

        bool working = state is LocalModelState.Installing or LocalModelState.Downloading;
        double? progress = _setup.Progress;
        _setupProgress.IsVisible = working;
        _setupProgress.IsIndeterminate = progress is null;
        if (progress is { } value) _setupProgress.Value = value;

        string label = state switch
        {
            LocalModelState.Installing or LocalModelState.Downloading => "취소",
            LocalModelState.EnvironmentMissing => "AI 환경 설치 + 모델 다운로드",
            LocalModelState.Failed => "다시 시도",
            LocalModelState.Checking => "확인 중",
            _ => $"모델 다운로드 ({size})",
        };
        if (!Equals(_setupButton.Content, label)) _setupButton.Content = label;
        _setupButton.IsEnabled = state != LocalModelState.Checking;
    }

    public void SetScrambling(bool scrambling) => _scrambling = scrambling;
    public void SetTurning(bool turning) => _turning = turning;

    private static string StepLabel(PipelineStep step, int size) => step switch
    {
        PipelineStep.Analysis => "1. 현재 상태 분석 중",
        PipelineStep.Centers => "센터 정렬 중",
        PipelineStep.Edges => "모서리 짝 맞추기 중",
        PipelineStep.Parity => "패리티 보정 중",
        PipelineStep.MovesGen => "2. 해법 탐색 중",
        PipelineStep.Verifying => "3. 해법 검증 중",
        PipelineStep.Ready => "해법 준비 완료 · 스텝 패널 순방향으로 실행",
        PipelineStep.Executing => "4. 해법 재생 중",
        PipelineStep.Done => "풀이 완료",
        PipelineStep.Failed => "풀이 오류",
        _ => $"현재 {6 * size * size}개 스티커로 해법을 계산합니다.",
    };

    private static RadioButton ModeOption(string text, bool selected) => new()
    {
        Content = text, GroupName = "CubeSolveMode", IsChecked = selected,
        Foreground = Brushes.White, FontSize = 13, MinHeight = 28,
    };

    private static TextBlock Label(string text, double size, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = Brushes.White,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    private static TextBox CodeBox(string placeholder, double size)
    {
        var box = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            PlaceholderText = placeholder, FontFamily = new FontFamily("Menlo, Courier New"),
            FontSize = size, Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(6, 11, 21)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(65, 90, 130)),
            Padding = new Thickness(7, 5),
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        return box;
    }

    private static Button ActionButton(string text, Color fill) => new()
    {
        Content = text, Height = 34, HorizontalContentAlignment = HorizontalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        Background = new SolidColorBrush(fill), Foreground = Brushes.White, FontSize = 13,
        Padding = new Thickness(6, 2),
    };

    private static Button CopyButton() => new()
    {
        Content = "복사", Width = 62, Height = 26, FontSize = 11,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        Background = new SolidColorBrush(Color.FromRgb(30, 60, 105)),
        Foreground = Brushes.White, Padding = new Thickness(4, 1),
    };

    private static Grid Heading(string text, Button copy)
        => Heading(Label(text, 13, true), copy);

    private static Grid Heading(TextBlock title, Button copy)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        title.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(title);
        Grid.SetColumn(copy, 1);
        row.Children.Add(copy);
        return row;
    }

    private static Border Divider() => new()
    {
        Height = 1, Margin = new Thickness(0, 0, 0, 4),
        Background = new SolidColorBrush(Color.FromRgb(50, 70, 105)),
    };

    private static void CopyLabel(Button button, DateTime until)
    {
        string text = DateTime.UtcNow < until ? "복사됨" : "복사";
        if (!Equals(button.Content, text)) button.Content = text;
    }
}
