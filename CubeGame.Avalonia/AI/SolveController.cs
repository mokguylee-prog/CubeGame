using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public enum PipelineStep { None, Analysis, Centers, Edges, Parity, MovesGen, Verifying, Ready, Executing, Done, Failed }
public enum SolveMethod { LocalModel, Lbl, History, Cfop }

/// <summary>Local neural inference, independent verification, and animation queues.</summary>
public class SolveController
{
    private readonly Stack<(LayerAxis Axis, int Layer, bool Clockwise)> _moveHistory = new();
    private readonly ILocalCubeSolver _localSolver;
    private readonly ILocalCubeSolver _lblSolver;
    private readonly ILocalCubeSolver _nearestLblSolver;
    private readonly ILocalCubeSolver _cfopSolver;
    private readonly Func<Action, Task> _dispatch;
    private CancellationTokenSource? _cts;
    private long _requestVersion;
    private string _executionLabel = "수순 재생";
    private PlaybackState? _playback;

    private sealed class PlaybackState(IEnumerable<RubikNotation.Move> moves, string fingerprint, string label,
        bool requiresSolved, bool history = false)
    {
        public RubikNotation.Move[] Moves { get; } = moves.ToArray();
        public int Position { get; set; }
        public int InFlightDirection { get; set; }
        public bool TurnInFlight => InFlightDirection != 0;
        public Queue<int> Navigation { get; } = new();
        public int? SeekTarget { get; set; }
        public bool AutoPlay { get; set; }
        // +1 plays toward the end (순방향), -1 plays back toward position 0 (역방향).
        public int AutoDirection { get; set; } = 1;
        public bool AutoPlayHasNext => AutoPlay && (AutoDirection > 0 ? ProjectedPosition < Moves.Length : ProjectedPosition > 0);
        public bool Started { get; set; }
        public bool StopRequested { get; set; }
        public int HighlightedTurn { get; set; } = -1;
        public string Fingerprint { get; set; } = fingerprint;
        public string Label { get; } = label;
        public bool RequiresSolved { get; } = requiresSolved;
        public bool History { get; } = history;
        public int ProjectedPosition => Position + InFlightDirection;
        public int RequestedPosition => SeekTarget ?? ProjectedPosition + Navigation.Sum();
    }

    public SolveController(ILocalCubeSolver? localSolver = null, Func<Action, Task>? dispatch = null,
        ILocalCubeSolver? lblSolver = null, ILocalCubeSolver? cfopSolver = null,
        ILocalCubeSolver? nearestLblSolver = null)
    {
        _localSolver = localSolver ?? new LocalCubeSolver();
        _lblSolver = lblSolver ?? new LblCubeSolver();
        _nearestLblSolver = nearestLblSolver ?? new LblCubeSolver(LblStartMode.NearestStage);
        _cfopSolver = cfopSolver ?? new CfopCubeSolver();
        _dispatch = dispatch ?? DispatchToUiAsync;
    }

    public SolveMethod Method { get; private set; }
    public bool UseHistoryMode
    {
        get => Method == SolveMethod.History;
        set => SetMethod(value ? SolveMethod.History : UseHistoryMode ? SolveMethod.LocalModel : Method);
    }
    public bool UseLblMode
    {
        get => Method == SolveMethod.Lbl;
        set => SetMethod(value ? SolveMethod.Lbl : UseLblMode ? SolveMethod.LocalModel : Method);
    }
    public bool UseCfopMode
    {
        get => Method == SolveMethod.Cfop;
        set => SetMethod(value ? SolveMethod.Cfop : UseCfopMode ? SolveMethod.LocalModel : Method);
    }
    public int CubeSize { get; private set; } = 3;
    public SolveStage[] SolutionStages { get; private set; } = Array.Empty<SolveStage>();
    public bool IsRunning { get; private set; }
    public string StatusMessage { get; private set; } = "";
    public bool HasHistory => _moveHistory.Count > 0;
    public int HistoryCount => _moveHistory.Count;
    public bool IsHistoryPlayback => _playback?.History == true && IsRunning;
    public bool ConsumeHistoryOnCommit => _playback is { TurnInFlight: true } playback &&
        (playback.History ? playback.InFlightDirection > 0 : playback.InFlightDirection < 0);
    public bool HasPending => IsRunning && Step == PipelineStep.Executing &&
        _playback is { } playback && (playback.SeekTarget is not null || playback.Navigation.Count > 0 || playback.AutoPlayHasNext);
    public bool CanProcess => !IsRunning && _playback is { TurnInFlight: false } playback && playback.Position < playback.Moves.Length;
    // 스텝 패널의 순방향/역방향 자동 재생 버튼 상태. 기록 역순은 재생 전에도 순방향으로 시작할 수 있습니다.
    public bool CanPlayForward => CanProcess || !IsRunning && _playback is null && IsHistorySolution && HasHistory;
    public bool CanPlayBackward => !IsRunning && _playback is { TurnInFlight: false } playback && playback.Position > 0;
    public bool IsReversePlayback => IsRunning && _playback is { AutoPlay: true, AutoDirection: < 0 };
    public int RemainingLocalTurns => _playback is { } playback ? playback.Moves.Length - playback.Position : 0;
    public bool HasNavigableSolution => _playback is { Moves.Length: > 0 } || IsHistorySolution && SolutionTurnCount > 0;
    public bool CanSeekPlayback => HasNavigableSolution;
    public int? PlaybackSeekTarget => _playback?.SeekTarget;
    public bool CanStepBackward => _playback is { } playback && playback.RequestedPosition > 0;
    public bool CanStepForward => _playback is { } playback ? playback.RequestedPosition < playback.Moves.Length
        : !IsRunning && IsHistorySolution && SolutionTurnCount > 0;
    public int HighlightedTurnIndex => _playback?.HighlightedTurn ?? -1;
    public PipelineStep Step { get; private set; } = PipelineStep.None;
    public int Attempt { get; private set; }
    public const int MaxAttempts = 1;
    public Task PreparationTask { get; private set; } = Task.CompletedTask;
    public string ModelDescription { get; private set; } = "AlphaCube small · 로컬 신경망";
    public string LastRequest { get; private set; } = "";
    public string LastResponse { get; private set; } = "";
    // Keep the verified move sequence independent of progress, stop, and completion messages.
    public string SolutionNotation { get; private set; } = "";
    // Freeze the holding reference at the source state, even if playback later moves centers.
    public CubeNotationFrame? SolutionReferenceFrame { get; private set; }
    public int SolutionTurnCount { get; private set; }
    public bool IsHistorySolution { get; private set; }

    // 재생 진행: 대기열에서 꺼낸 회전(애니메이션 중인 회전 포함)의 순번과 남은 수.
    public int PlaybackRemaining => SolutionTurnCount - PlaybackPosition;
    public int PlaybackPosition => Math.Clamp(_playback?.ProjectedPosition ?? 0, 0, SolutionTurnCount);
    public bool IsPlaybackPaused => Step == PipelineStep.Ready && _playback?.Started == true;
    public bool IsPlaybackVisible => SolutionTurnCount > 0 && (Step == PipelineStep.Executing || IsPlaybackPaused);
    public string ExecutionLabel => _executionLabel;
    public string PlaybackStageName => SolutionStages.FirstOrDefault(stage => stage.EndTurn >=
        (_playback is { TurnInFlight: true } playback ? playback.HighlightedTurn + 1 : Math.Max(1, PlaybackPosition)))?.Name
        ?? SolutionStages.LastOrDefault()?.Name ?? "";
    public string SolutionStatus { get; set; } = "";

    public void SetMethod(SolveMethod method)
    {
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        if (Method == method) return;
        Reset(clearHistory: false);
        Method = method;
        ModelDescription = DefaultDescription();
        if (UseHistoryMode) PreviewHistory();
        else ReportStatus(Method switch
        {
            SolveMethod.Lbl => "모델 없이 LBL 7단계 해법을 계산합니다. 풀기를 누르세요.",
            SolveMethod.Cfop => "모델 없이 CFOP 4단계 해법을 계산합니다. 풀기를 누르세요.",
            _ => "현재 상태의 AlphaCube 해법을 계산합니다. 풀기를 누르세요.",
        });
    }

    private string DefaultDescription() => Method switch
    {
        SolveMethod.Lbl => CubeSize == 3 ? "LBL 7단계 · 모델 없이 계산" : $"축소법 {CubeSize}×{CubeSize} + LBL 7단계",
        SolveMethod.Cfop => CubeSize == 3 ? "CFOP 4단계 · 2-look · 모델 없이 계산" : $"축소법 {CubeSize}×{CubeSize} + CFOP 4단계 · 2-look",
        _ => CubeSize == 3 ? "AlphaCube small · 로컬 신경망" : $"축소법 {CubeSize}×{CubeSize} + AlphaCube small",
    };

    public void SetCubeSize(int size)
    {
        if (size is not (3 or 4 or 5)) throw new ArgumentOutOfRangeException(nameof(size));
        Reset();
        CubeSize = size;
        ModelDescription = DefaultDescription();
    }

    public void RecordMove(LayerAxis axis, int layer, bool clockwise, bool fromSolver = false)
    {
        _moveHistory.Push((axis, layer, clockwise));
        if (!fromSolver && _playback is not null)
        {
            _playback = null;
            Step = PipelineStep.None;
            ReportStatus("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
        }
        if (UseHistoryMode && !IsRunning && !fromSolver) PreviewHistory(reportStatus: false);
    }

    public void NotifyPlaybackTurnCommitted(CubeNxN cube)
    {
        if (_playback is not { TurnInFlight: true } playback) return;
        int direction = playback.InFlightDirection;
        playback.Position += direction;
        playback.InFlightDirection = 0;
        playback.Fingerprint = CubeStateCodec.Fingerprint(cube);
        if (playback.AutoPlay && playback.AutoDirection < 0 && playback.Position == 0 &&
            playback.Navigation.Count == 0 && playback.SeekTarget is null)
        {
            playback.AutoPlay = false;
            playback.AutoDirection = 1;
            IsRunning = false;
            Step = PipelineStep.Ready;
            ReportStatus($"역방향 재생 완료 · 처음 위치 0/{SolutionTurnCount}회\n순방향으로 다시 재생하거나 다음으로 한 회전씩 이동하세요.");
            return;
        }
        if (!playback.AutoPlay && playback.Navigation.Count == 0 && playback.SeekTarget is null)
        {
            IsRunning = false;
            if (playback.Position == playback.Moves.Length) { NotifyComplete(cube); return; }
            Step = PipelineStep.Ready;
            string action = playback.StopRequested ? "중지했습니다" : direction < 0 ? "이전 회전으로 되돌림" : "한 회전 진행 완료";
            ReportStatus($"{action} · {playback.Position}/{SolutionTurnCount}회\n" +
                "이전·다음으로 이동하거나 순방향/역방향으로 이어서 재생하세요.");
        }
        else if (IsRunning)
        {
            int done = playback.Position;
            string stage = SolutionStages.FirstOrDefault(s => s.EndTurn > done)?.Name
                ?? SolutionStages.LastOrDefault()?.Name ?? "해법 재생";
            string mode = playback.AutoPlay && playback.AutoDirection < 0 ? "역방향 처리 중" : "처리 중";
            ReportStatus($"{mode} · {stage}\n{done}/{SolutionTurnCount}회 회전 완료");
        }
    }

    // Called after the animation commits, including the final in-flight turn after Stop.
    public void CommitHistoryUndo(LayerAxis axis, int layer, bool clockwise)
        => PopHistoryUndo(_moveHistory, axis, layer, clockwise);

    private static void PopHistoryUndo(Stack<(LayerAxis Axis, int Layer, bool Clockwise)> history,
        LayerAxis axis, int layer, bool clockwise)
    {
        if (!history.TryPeek(out var original) || original.Axis != axis ||
            original.Layer != layer || original.Clockwise == clockwise)
            throw new InvalidOperationException("역수순과 실제 회전 기록이 일치하지 않습니다.");
        history.Pop();
    }

    public void PreviewHistory(bool reportStatus = true)
    {
        if (IsRunning) return;
        _playback = null;
        SolutionReferenceFrame = null;
        SolutionStages = Array.Empty<SolveStage>();
        SolutionNotation = RubikNotation.ToNotationString(_moveHistory.Select(move =>
            new RubikNotation.Move(move.Axis, move.Layer, !move.Clockwise)), CubeSize);
        SolutionTurnCount = HistoryCount;
        IsHistorySolution = true;
        Step = PipelineStep.None;
        if (reportStatus)
            ReportStatus(HasHistory
                ? $"누적 회전 기록 {HistoryCount}회 · 역수순 {HistoryCount}회\n수순을 확인한 뒤 재생 시작을 누르세요."
                : "되돌릴 회전 기록이 없습니다. 먼저 큐브를 섞거나 회전하세요.");
    }

    public void ReportStatus(string message) => LastResponse = StatusMessage = message;

    public void RequestSolve(string cubeStateDesc, CubeNxN? cube = null, CubeNotationFrame? referenceFrame = null,
        LblStartMode lblStartMode = LblStartMode.FromBeginning)
    {
        if (!Enum.IsDefined(lblStartMode)) throw new ArgumentOutOfRangeException(nameof(lblStartMode));
        if (IsRunning) return;
        if (cube is not null && cube.Size != CubeSize) SetCubeSize(cube.Size);
        if (UseHistoryMode) { StartHistoryMode(cube, referenceFrame); return; }
        _playback = null;
        if (cube is null)
        {
            Step = PipelineStep.Failed;
            ReportStatus("현재 큐브 상태를 읽을 수 없습니다.");
            return;
        }
        if (CubeVerifier.IsSolved(cube))
        {
            SolutionNotation = "";
            SolutionReferenceFrame = null;
            SolutionTurnCount = 0;
            SolutionStages = Array.Empty<SolveStage>();
            Step = PipelineStep.Done;
            ReportStatus("✅ 이미 여섯 면이 완성되어 있습니다.");
            return;
        }
        CubeNxN snapshot;
        try
        {
            snapshot = CubeVerifier.Clone(cube);
            LastRequest = CubeStateCodec.Describe(snapshot);
        }
        catch (Exception error)
        {
            Step = PipelineStep.Failed;
            ReportStatus($"큐브 상태 오류: {error.Message}");
            return;
        }
        _cts?.Cancel();
        var source = new CancellationTokenSource();
        _cts = source;
        long version = ++_requestVersion;
        SolutionNotation = "";
        SolutionReferenceFrame = referenceFrame ?? CubeNotationFrame.GreenFront(snapshot);
        SolutionStages = Array.Empty<SolveStage>();
        SolutionTurnCount = 0;
        IsHistorySolution = false;
        IsRunning = true;
        Step = PipelineStep.Analysis;
        Attempt = 1;
        var method = Method;
        ReportStatus(method switch
        {
            SolveMethod.Lbl when lblStartMode == LblStartMode.NearestStage => "현재 완료된 LBL 단계를 판별해 남은 단계를 계산합니다.",
            SolveMethod.Lbl => "현재 6면 상태로 LBL 7단계 풀이를 시작합니다.",
            SolveMethod.Cfop => "현재 6면 상태로 CFOP 4단계 풀이를 시작합니다.",
            _ => "현재 6면 상태로 AlphaCube 로컬 풀이를 시작합니다.",
        });
        PreparationTask = RunLocalPipelineAsync(snapshot, cube, source, version, method, lblStartMode);
    }

    private void StartHistoryMode(CubeNxN? cube, CubeNotationFrame? referenceFrame)
    {
        if (cube is not null && _playback is { History: true, TurnInFlight: false } existing && existing.Position < existing.Moves.Length)
        { ProcessSolution(cube); return; }
        if (_moveHistory.Count == 0)
        {
            PreviewHistory();
            return;
        }
        var moves = _moveHistory.Select(move => new RubikNotation.Move(move.Axis, move.Layer, !move.Clockwise)).ToArray();
        SolutionReferenceFrame = referenceFrame ?? (cube is null ? null : CubeNotationFrame.GreenFront(cube));
        _playback = new PlaybackState(moves, cube is null ? "" : CubeStateCodec.Fingerprint(cube), "기록 복원", false, history: true)
            { AutoPlay = true, Started = true };
        SolutionNotation = RubikNotation.ToNotationString(moves, CubeSize);
        SolutionTurnCount = moves.Length;
        IsHistorySolution = true;
        _executionLabel = "기록 복원";
        IsRunning = true;
        Step = PipelineStep.Executing;
        LastRequest = $"이동 기록 {moves.Length}회 역방향 재생";
        ReportStatus($"기록 {moves.Length}회를 역순으로 복원합니다.");
    }

    private async Task RunLocalPipelineAsync(CubeNxN snapshot, CubeNxN liveCube,
        CancellationTokenSource source, long version, SolveMethod method, LblStartMode lblStartMode)
    {
        var ct = source.Token;
        string name = method switch
        {
            SolveMethod.Lbl when lblStartMode == LblStartMode.NearestStage => "LBL 근접 단계",
            SolveMethod.Lbl => "LBL", SolveMethod.Cfop => "CFOP", _ => "AlphaCube",
        };
        try
        {
            var solver = method switch
            {
                SolveMethod.Lbl when lblStartMode == LblStartMode.NearestStage => _nearestLblSolver,
                SolveMethod.Lbl => _lblSolver, SolveMethod.Cfop => _cfopSolver, _ => _localSolver,
            };
            LocalSolveResult result = await solver.SolveAsync(snapshot, progress =>
                PublishAsync(ct, version, () =>
                {
                    Step = progress.Stage switch
                    {
                        "centers" => PipelineStep.Centers,
                        "edges" => PipelineStep.Edges,
                        "parity" => PipelineStep.Parity,
                        "searching" => PipelineStep.MovesGen,
                        "lbl" => PipelineStep.MovesGen,
                        "cfop" => PipelineStep.MovesGen,
                        _ => PipelineStep.Analysis,
                    };
                    ReportStatus(progress.Message);
                }), ct);
            ct.ThrowIfCancellationRequested();
            await PublishAsync(ct, version, () =>
            {
                Step = PipelineStep.Verifying;
                ModelDescription = $"{result.Model} · {result.Device.ToUpperInvariant()}";
                ReportStatus("해법 수순을 C# 큐브에서 검증하는 중");
            });
            if (!RubikNotation.TryParse(result.Moves, out var moves, out string error, snapshot.Size))
                throw new InvalidOperationException(error);
            if (!CubeVerifier.VerifySolution(snapshot, moves))
                throw new InvalidOperationException("해법 수순이 여섯 면을 완성하지 못해 실행하지 않았습니다.");
            await PublishAsync(ct, version, () =>
            {
                if (CubeStateCodec.Fingerprint(liveCube) != CubeStateCodec.Fingerprint(snapshot))
                {
                    IsRunning = false;
                    Step = PipelineStep.Failed;
                    ReportStatus("계산 중 큐브가 변경되었습니다. 현재 상태로 다시 풀어 주세요.");
                    return;
                }
                string label = name + " 풀이";
                _playback = new PlaybackState(moves, CubeStateCodec.Fingerprint(snapshot), label, requiresSolved: true);
                SolutionNotation = result.Moves.Trim();
                SolutionStages = result.Stages ?? Array.Empty<SolveStage>();
                SolutionTurnCount = moves.Count;
                IsHistorySolution = false;
                _executionLabel = label;
                IsRunning = false;
                Step = PipelineStep.Ready;
                ReportStatus($"✅ 해법 준비 완료 · {moves.Count}회 회전\n" +
                    $"{result.Device.ToUpperInvariant()} · {result.Seconds:F1}초 · {result.Nodes:N0}개 탐색\n" +
                    "스텝 패널의 순방향 ▶▶ 버튼을 누르면 수순을 실행합니다.");
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error)
        {
            await PublishAsync(ct, version, () =>
            {
                IsRunning = false;
                Step = PipelineStep.Failed;
                ReportStatus($"{name} 풀이 실패: {error.Message}");
            });
        }
        finally
        {
            await _dispatch(() => { if (ReferenceEquals(_cts, source)) _cts = null; });
            source.Dispose();
        }
    }

    private Task PublishAsync(CancellationToken ct, long version, Action update)
        => _dispatch(() => { if (!ct.IsCancellationRequested && version == _requestVersion) update(); });

    private static async Task DispatchToUiAsync(Action action)
        => await Dispatcher.UIThread.InvokeAsync(action);

    /// <summary>순방향(+1)은 남은 수순을, 역방향(-1)은 지금까지 진행한 수순을 거꾸로 되돌리며 자동 재생합니다.</summary>
    public bool ProcessSolution(CubeNxN cube, int direction = 1, CubeNotationFrame? referenceFrame = null)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (IsRunning) return false;
        // 기록 역순은 미리보기 상태에서도 바로 재생을 시작할 수 있습니다.
        if (_playback is null && IsHistorySolution && HasHistory && NavigationPlayback(cube, referenceFrame) is null) return false;
        if (_playback is not { TurnInFlight: false } playback)
        {
            ReportStatus("먼저 풀기 버튼으로 현재 큐브의 해법을 계산하세요.");
            return false;
        }
        if (direction > 0 && playback.Position == playback.Moves.Length)
        {
            ReportStatus("이미 수순의 마지막 위치입니다. 역방향이나 처음으로를 사용하세요.");
            return false;
        }
        if (direction < 0 && playback.Position == 0)
        {
            ReportStatus("이미 수순의 처음 위치입니다. 순방향으로 재생하세요.");
            return false;
        }
        try
        {
            if (!MatchesPlaybackState(cube, playback) || direction > 0 && playback.RequiresSolved &&
                !CubeVerifier.VerifySolution(cube, playback.Moves.Skip(playback.Position)))
                throw new InvalidOperationException("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
        }
        catch (Exception error)
        {
            _playback = null;
            Step = PipelineStep.Failed;
            ReportStatus(error.Message);
            return false;
        }
        playback.AutoPlay = true;
        playback.AutoDirection = direction;
        playback.Started = true;
        playback.StopRequested = false;
        playback.Navigation.Clear();
        playback.SeekTarget = null;
        _executionLabel = playback.Label;
        IsRunning = true;
        Step = PipelineStep.Executing;
        ReportStatus(direction > 0 ? $"해법 순방향 처리 중 · 남은 {playback.Moves.Length - playback.Position}회 회전"
            : $"해법 역방향 처리 중 · 처음까지 {playback.Position}회 회전");
        return true;
    }

    public bool RequestPlaybackStep(int direction, CubeNxN cube, CubeNotationFrame? referenceFrame = null)
    {
        if (direction is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (NavigationPlayback(cube, referenceFrame) is not { } playback) return false;
        int target = playback.RequestedPosition + direction;
        if (target < 0 || target > playback.Moves.Length) return false;
        playback.AutoPlay = false;
        playback.Started = true;
        playback.StopRequested = false;
        if (playback.SeekTarget is not null) playback.SeekTarget = target;
        else playback.Navigation.Enqueue(direction);
        _executionLabel = playback.Label;
        IsRunning = true;
        Step = PipelineStep.Executing;
        ReportStatus(direction < 0 ? "현재 회전 완료 후 이전 회전을 역방향으로 되돌립니다." : "다음 회전을 한 번 진행합니다.");
        return true;
    }

    private PlaybackState? NavigationPlayback(CubeNxN cube, CubeNotationFrame? referenceFrame)
    {
        if (cube.Size != CubeSize) { ReportStatus("큐브 크기가 달라 수순을 이동할 수 없습니다."); return null; }
        if (_playback is null && !IsRunning && IsHistorySolution && HasHistory)
        {
            SolutionReferenceFrame = referenceFrame ?? CubeNotationFrame.GreenFront(cube);
            var moves = _moveHistory.Select(move => new RubikNotation.Move(move.Axis, move.Layer, !move.Clockwise));
            _playback = new PlaybackState(moves, CubeStateCodec.Fingerprint(cube), "기록 복원", false, history: true);
        }
        if (_playback is not { } playback) { ReportStatus("먼저 풀기로 수순을 준비하세요."); return null; }
        if (!MatchesPlaybackState(cube, playback))
        {
            _playback = null; IsRunning = false; Step = PipelineStep.Failed;
            ReportStatus("큐브가 변경되었습니다. 현재 상태로 수순을 다시 준비하세요.");
            return null;
        }
        return playback;
    }

    public bool RequestPlaybackSeek(int position, CubeNxN cube, CubeNotationFrame? referenceFrame = null)
    {
        if (position < 0 || position > SolutionTurnCount) return false;
        if (NavigationPlayback(cube, referenceFrame) is not { } playback) return false;
        playback.AutoPlay = false;
        playback.Started = true;
        playback.StopRequested = false;
        playback.Navigation.Clear();
        playback.SeekTarget = position; // Repeated slider events replace the destination, never queue jumps.
        _executionLabel = playback.Label;
        IsRunning = true;
        Step = PipelineStep.Executing;
        ReportStatus($"수순 위치 이동 · {position}/{SolutionTurnCount}회");
        return true;
    }

    /// <summary>Apply one absolute jump after an in-flight animation commits. Plan all state before committing.</summary>
    public bool TryApplyPlaybackSeek(CubeNxN cube, CubeColorInput? colorInput = null)
    {
        if (_playback is not { TurnInFlight: false, SeekTarget: { } target } playback) return false;
        try
        {
            if (!MatchesPlaybackState(cube, playback))
                throw new InvalidOperationException("큐브가 변경되었습니다. 현재 상태로 수순을 다시 준비하세요.");
            int direction = Math.Sign(target - playback.Position);
            var delta = direction >= 0 ? playback.Moves.Skip(playback.Position).Take(target - playback.Position).ToArray()
                : playback.Moves.Skip(target).Take(playback.Position - target).Reverse()
                    .Select(move => move with { Clockwise = !move.Clockwise }).ToArray();
            var plannedCube = CubeVerifier.Clone(cube);
            var plannedHistory = new Stack<(LayerAxis Axis, int Layer, bool Clockwise)>(_moveHistory.Reverse());
            CubeColorInput? plannedInput = colorInput is null ? null : new CubeColorInput();
            plannedInput?.Restore(cube, colorInput!.Confirmed);
            foreach (var move in delta)
            {
                plannedCube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                plannedInput?.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                if (playback.History ? direction > 0 : direction < 0)
                    PopHistoryUndo(plannedHistory, move.Axis, move.Layer, move.Clockwise);
                else plannedHistory.Push((move.Axis, move.Layer, move.Clockwise));
            }
            if (playback.RequiresSolved && target == playback.Moves.Length && !CubeVerifier.IsSolved(plannedCube))
                throw new InvalidOperationException("수순 마지막 상태 검증에 실패했습니다. 현재 배치를 유지합니다.");
            // Validate annotations against the destination before replacing any live state.
            plannedInput?.Restore(plannedCube, plannedInput.Confirmed);
            string fingerprint = CubeStateCodec.Fingerprint(plannedCube);
            cube.Restore(plannedCube.AllCubies);
            if (colorInput is not null) colorInput.Restore(cube, plannedInput!.Confirmed);
            _moveHistory.Clear();
            foreach (var move in plannedHistory.Reverse()) _moveHistory.Push(move);
            playback.Position = target;
            playback.SeekTarget = null;
            playback.Navigation.Clear();
            playback.AutoPlay = false;
            playback.HighlightedTurn = target - 1;
            playback.Fingerprint = fingerprint;
            IsRunning = false;
            if (target == playback.Moves.Length) NotifyComplete(cube);
            else
            {
                Step = PipelineStep.Ready;
                ReportStatus($"수순 위치 이동 완료 · {target}/{SolutionTurnCount}회\n순방향/역방향을 누르면 이 위치에서 이어서 재생합니다.");
            }
            return true;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            _playback = null; IsRunning = false; Step = PipelineStep.Failed;
            ReportStatus(error.Message);
            return false;
        }
    }

    private static bool MatchesPlaybackState(CubeNxN cube, PlaybackState playback)
    {
        string current = CubeStateCodec.Fingerprint(cube);
        if (playback.Fingerprint.Length == 0) playback.Fingerprint = current;
        return current == playback.Fingerprint;
    }

    public bool TryDequeueNext(out LayerAxis axis, out int layer, out bool clockwise)
    {
        if (IsRunning && Step == PipelineStep.Executing && _playback is { TurnInFlight: false, SeekTarget: null } playback)
        {
            int direction = playback.Navigation.TryDequeue(out int queued) ? queued
                : !playback.AutoPlay ? 0
                : playback.AutoDirection > 0 ? (playback.Position < playback.Moves.Length ? 1 : 0)
                : playback.Position > 0 ? -1 : 0;
            if (direction != 0)
            {
                int index = direction > 0 ? playback.Position : playback.Position - 1;
                var move = playback.Moves[index];
                playback.InFlightDirection = direction;
                playback.HighlightedTurn = index;
                (axis, layer, clockwise) = (move.Axis, move.Layer, direction > 0 ? move.Clockwise : !move.Clockwise);
                return true;
            }
        }
        axis = default; layer = 0; clockwise = false;
        return false;
    }

    public void NotifyComplete(CubeNxN cube)
    {
        bool requiresSolved = _playback?.RequiresSolved == true;
        if (_playback is { } playback) { playback.AutoPlay = false; playback.AutoDirection = 1; playback.Navigation.Clear(); playback.SeekTarget = null; }
        IsRunning = false;
        bool solved = CubeVerifier.IsSolved(cube);
        Step = solved || !requiresSolved ? PipelineStep.Done : PipelineStep.Failed;
        ReportStatus(solved ? $"✅ {_executionLabel} 완료 · 여섯 면 완성!"
            : $"{_executionLabel} 재생 완료 · 큐브는 아직 미완성입니다.");
    }

    public void StopSolving()
    {
        ++_requestVersion;
        _cts?.Cancel();
        if (_playback is { } playback)
        { playback.AutoPlay = false; playback.AutoDirection = 1; playback.StopRequested = true; playback.Navigation.Clear(); playback.SeekTarget = null; }
        Step = _playback is null ? PipelineStep.None : PipelineStep.Ready;
        IsRunning = false;
        ReportStatus(_playback is not null
            ? $"중지했습니다. 전체 해법은 위에 남아 있습니다.\n순방향을 누르면 남은 {RemainingLocalTurns}회를 이어서 실행합니다."
            : string.IsNullOrEmpty(SolutionNotation)
            ? "풀이를 중지했습니다. 아직 계산된 해법이 없습니다."
            : "풀이를 중지했습니다. 계산된 전체 해법은 위에 남아 있습니다.");
    }

    public void QueueFromNotation(string notation, CubeNxN? cube, CubeNotationFrame? referenceFrame = null)
    {
        if (IsRunning)
        {
            SolutionStatus = "현재 풀이가 진행 중입니다. 중지한 후 다시 시도하세요.";
            return;
        }
        if (!RubikNotation.TryParse(notation, out var moves, out string error, cube?.Size ?? CubeSize))
        {
            SolutionStatus = $"❌ {error}";
            return;
        }
        bool verified = cube is not null && CubeVerifier.VerifySolution(cube, moves);
        SolutionReferenceFrame = referenceFrame ?? (cube is null ? null : CubeNotationFrame.GreenFront(cube));
        _playback = new PlaybackState(moves, cube is null ? "" : CubeStateCodec.Fingerprint(cube), "입력 수순", false)
            { AutoPlay = true, Started = true };
        SolutionStages = Array.Empty<SolveStage>();
        SolutionNotation = notation.Trim();
        SolutionTurnCount = moves.Count;
        IsHistorySolution = false;
        _executionLabel = "입력 수순";
        IsRunning = true;
        Step = PipelineStep.Executing;
        SolutionStatus = verified ? $"✅ 완성 수순 검증 · {moves.Count}회 회전"
            : $"{moves.Count}회 회전 재생 · 완성 수순은 아닙니다.";
        ReportStatus(SolutionStatus);
    }

    public void Reset(bool clearHistory = true)
    {
        ++_requestVersion;
        _cts?.Cancel();
        _playback = null;
        SolutionReferenceFrame = null;
        if (clearHistory) _moveHistory.Clear();
        Step = PipelineStep.None;
        Attempt = 0;
        IsRunning = false;
        IsHistorySolution = false;
        SolutionTurnCount = 0;
        SolutionStages = Array.Empty<SolveStage>();
        StatusMessage = LastRequest = LastResponse = SolutionNotation = SolutionStatus = "";
    }
}
