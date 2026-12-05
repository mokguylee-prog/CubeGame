using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public enum PipelineStep { None, Analysis, Centers, Edges, Parity, MovesGen, Verifying, Ready, Executing, Done, Failed }
public enum SolveMethod { LocalModel, Lbl, History }

/// <summary>Local neural inference, independent verification, and animation queues.</summary>
public class SolveController
{
    private readonly Stack<(LayerAxis Axis, int Layer, bool Clockwise)> _moveHistory = new();
    private readonly ILocalCubeSolver _localSolver;
    private readonly ILocalCubeSolver _lblSolver;
    private readonly Func<Action, Task> _dispatch;
    private Queue<(LayerAxis Axis, int Layer, bool Clockwise)>? _solutionQueue;
    private CancellationTokenSource? _cts;
    private long _requestVersion;
    private string _executionLabel = "수순 재생";
    private PreparedLocalSolution? _preparedLocal;

    private sealed class PreparedLocalSolution(IEnumerable<RubikNotation.Move> moves, string fingerprint, string label)
    {
        public Queue<RubikNotation.Move> Remaining { get; } = new(moves);
        public string Fingerprint { get; set; } = fingerprint;
        public bool TurnInFlight { get; set; }
        public string Label { get; } = label;
    }

    public SolveController(ILocalCubeSolver? localSolver = null, Func<Action, Task>? dispatch = null, ILocalCubeSolver? lblSolver = null)
    {
        _localSolver = localSolver ?? new LocalCubeSolver();
        _lblSolver = lblSolver ?? new LblCubeSolver();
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
    public int CubeSize { get; private set; } = 3;
    public SolveStage[] SolutionStages { get; private set; } = Array.Empty<SolveStage>();
    public bool IsRunning { get; private set; }
    public string StatusMessage { get; private set; } = "";
    public bool HasHistory => _moveHistory.Count > 0;
    public int HistoryCount => _moveHistory.Count;
    public bool IsHistoryPlayback { get; private set; }
    public bool HasPending => IsRunning && Step == PipelineStep.Executing &&
        (_solutionQueue is { Count: > 0 } || _preparedLocal?.Remaining.Count > 0);
    public bool CanProcess => !IsRunning && _preparedLocal is { TurnInFlight: false } prepared && prepared.Remaining.Count > 0;
    public int RemainingLocalTurns => _preparedLocal is { } prepared
        ? prepared.Remaining.Count + (prepared.TurnInFlight ? 1 : 0) : 0;
    public PipelineStep Step { get; private set; } = PipelineStep.None;
    public int Attempt { get; private set; }
    public const int MaxAttempts = 1;
    public Task PreparationTask { get; private set; } = Task.CompletedTask;
    public string ModelDescription { get; private set; } = "AlphaCube small · 로컬 신경망";
    public string LastRequest { get; private set; } = "";
    public string LastResponse { get; private set; } = "";
    // Keep the verified move sequence independent of progress, stop, and completion messages.
    public string SolutionNotation { get; private set; } = "";
    public int SolutionTurnCount { get; private set; }
    public bool IsHistorySolution { get; private set; }

    // 재생 진행: 대기열에서 꺼낸 회전(애니메이션 중인 회전 포함)의 순번과 남은 수.
    public int PlaybackRemaining => _solutionQueue?.Count ?? _preparedLocal?.Remaining.Count ?? 0;
    public int PlaybackPosition => Math.Clamp(SolutionTurnCount - PlaybackRemaining, 0, SolutionTurnCount);
    public bool IsPlaybackPaused => Step == PipelineStep.Ready && PlaybackPosition > 0;
    public bool IsPlaybackVisible => SolutionTurnCount > 0 && (Step == PipelineStep.Executing || IsPlaybackPaused);
    public string ExecutionLabel => _executionLabel;
    public string PlaybackStageName => SolutionStages.FirstOrDefault(stage => stage.EndTurn >= Math.Max(1, PlaybackPosition))?.Name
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
        else ReportStatus(UseLblMode
            ? "모델 없이 LBL 7단계 해법을 계산합니다. 풀기를 누르세요."
            : "현재 상태의 AlphaCube 해법을 계산합니다. 풀기를 누르세요.");
    }

    private string DefaultDescription() => UseLblMode
        ? CubeSize == 3 ? "LBL 7단계 · 모델 없이 계산" : $"축소법 {CubeSize}×{CubeSize} + LBL 7단계"
        : CubeSize == 3 ? "AlphaCube small · 로컬 신경망" : $"축소법 {CubeSize}×{CubeSize} + AlphaCube small";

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
        if (!fromSolver && _preparedLocal is not null)
        {
            _preparedLocal = null;
            Step = PipelineStep.None;
            ReportStatus("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
        }
        if (UseHistoryMode && !IsRunning) PreviewHistory(reportStatus: false);
    }

    public void NotifyPlaybackTurnCommitted(CubeNxN cube)
    {
        if (_preparedLocal is not { TurnInFlight: true } prepared) return;
        prepared.TurnInFlight = false;
        prepared.Fingerprint = CubeStateCodec.Fingerprint(cube);
        if (IsRunning)
        {
            int done = SolutionTurnCount - RemainingLocalTurns;
            string stage = SolutionStages.FirstOrDefault(s => s.EndTurn > done)?.Name
                ?? SolutionStages.LastOrDefault()?.Name ?? "해법 재생";
            ReportStatus($"처리 중 · {stage}\n{done}/{SolutionTurnCount}회 회전 완료");
        }
        if (!IsRunning && prepared.Remaining.Count == 0) _preparedLocal = null;
    }

    // Called after the animation commits, including the final in-flight turn after Stop.
    public void CommitHistoryUndo(LayerAxis axis, int layer, bool clockwise)
    {
        if (!_moveHistory.TryPeek(out var original) || original.Axis != axis ||
            original.Layer != layer || original.Clockwise == clockwise)
            throw new InvalidOperationException("역수순과 실제 회전 기록이 일치하지 않습니다.");
        _moveHistory.Pop();
    }

    public void PreviewHistory(bool reportStatus = true)
    {
        if (IsRunning) return;
        _preparedLocal = null;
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

    public void RequestSolve(string cubeStateDesc, CubeNxN? cube = null)
    {
        if (IsRunning) return;
        if (cube is not null && cube.Size != CubeSize) SetCubeSize(cube.Size);
        if (UseHistoryMode) { StartHistoryMode(); return; }
        _preparedLocal = null;
        _solutionQueue = null;
        if (cube is null)
        {
            Step = PipelineStep.Failed;
            ReportStatus("현재 큐브 상태를 읽을 수 없습니다.");
            return;
        }
        if (CubeVerifier.IsSolved(cube))
        {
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
        SolutionStages = Array.Empty<SolveStage>();
        SolutionTurnCount = 0;
        IsHistorySolution = false;
        IsHistoryPlayback = false;
        IsRunning = true;
        Step = PipelineStep.Analysis;
        Attempt = 1;
        bool lbl = UseLblMode;
        ReportStatus(lbl ? "현재 6면 상태로 LBL 7단계 풀이를 시작합니다." : "현재 6면 상태로 AlphaCube 로컬 풀이를 시작합니다.");
        PreparationTask = RunLocalPipelineAsync(snapshot, cube, source, version, lbl);
    }

    private void StartHistoryMode()
    {
        _preparedLocal = null;
        if (_moveHistory.Count == 0)
        {
            PreviewHistory();
            return;
        }
        var queue = new Queue<(LayerAxis, int, bool)>();
        foreach (var (axis, layer, clockwise) in _moveHistory)
            queue.Enqueue((axis, layer, !clockwise));
        _solutionQueue = queue;
        SolutionNotation = RubikNotation.ToNotationString(queue.Select(move =>
            new RubikNotation.Move(move.Item1, move.Item2, move.Item3)), CubeSize);
        SolutionTurnCount = queue.Count;
        IsHistorySolution = true;
        IsHistoryPlayback = true;
        _executionLabel = "기록 복원";
        IsRunning = true;
        Step = PipelineStep.Executing;
        LastRequest = $"이동 기록 {queue.Count}회 역방향 재생";
        ReportStatus($"기록 {queue.Count}회를 역순으로 복원합니다.");
    }

    private async Task RunLocalPipelineAsync(CubeNxN snapshot, CubeNxN liveCube,
        CancellationTokenSource source, long version, bool lbl)
    {
        var ct = source.Token;
        try
        {
            LocalSolveResult result = await (lbl ? _lblSolver : _localSolver).SolveAsync(snapshot, progress =>
                PublishAsync(ct, version, () =>
                {
                    Step = progress.Stage switch
                    {
                        "centers" => PipelineStep.Centers,
                        "edges" => PipelineStep.Edges,
                        "parity" => PipelineStep.Parity,
                        "searching" => PipelineStep.MovesGen,
                        "lbl" => PipelineStep.MovesGen,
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
                string label = lbl ? "LBL 풀이" : "AlphaCube 풀이";
                _preparedLocal = new PreparedLocalSolution(moves, CubeStateCodec.Fingerprint(snapshot), label);
                SolutionNotation = result.Moves.Trim();
                SolutionStages = result.Stages ?? Array.Empty<SolveStage>();
                SolutionTurnCount = moves.Count;
                IsHistorySolution = false;
                IsHistoryPlayback = false;
                _executionLabel = label;
                IsRunning = false;
                Step = PipelineStep.Ready;
                ReportStatus($"✅ 해법 준비 완료 · {moves.Count}회 회전\n" +
                    $"{result.Device.ToUpperInvariant()} · {result.Seconds:F1}초 · {result.Nodes:N0}개 탐색\n" +
                    "처리 버튼을 누르면 수순을 실행합니다.");
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception error)
        {
            await PublishAsync(ct, version, () =>
            {
                IsRunning = false;
                Step = PipelineStep.Failed;
                ReportStatus($"{(lbl ? "LBL" : "로컬")} 풀이 실패: {error.Message}");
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

    public bool ProcessSolution(CubeNxN cube)
    {
        if (IsRunning) return false;
        if (_preparedLocal is not { TurnInFlight: false } prepared || prepared.Remaining.Count == 0)
        {
            ReportStatus("먼저 풀기 버튼으로 현재 큐브의 해법을 계산하세요.");
            return false;
        }
        try
        {
            if (CubeStateCodec.Fingerprint(cube) != prepared.Fingerprint ||
                !CubeVerifier.VerifySolution(cube, prepared.Remaining))
                throw new InvalidOperationException("큐브가 변경되었습니다. 풀기로 현재 상태의 해법을 다시 계산하세요.");
        }
        catch (Exception error)
        {
            _preparedLocal = null;
            Step = PipelineStep.Failed;
            ReportStatus(error.Message);
            return false;
        }
        _solutionQueue = null;
        _executionLabel = prepared.Label;
        IsHistoryPlayback = false;
        IsRunning = true;
        Step = PipelineStep.Executing;
        ReportStatus($"해법 처리 중 · 남은 {prepared.Remaining.Count}회 회전");
        return true;
    }

    public bool TryDequeueNext(out LayerAxis axis, out int layer, out bool clockwise)
    {
        if (IsRunning && Step == PipelineStep.Executing &&
            _preparedLocal is { TurnInFlight: false } prepared && prepared.Remaining.TryDequeue(out var localMove))
        {
            prepared.TurnInFlight = true;
            (axis, layer, clockwise) = (localMove.Axis, localMove.Layer, localMove.Clockwise);
            return true;
        }
        if (IsRunning && Step == PipelineStep.Executing && _solutionQueue is { Count: > 0 })
        {
            var move = _solutionQueue.Dequeue();
            (axis, layer, clockwise) = move;
            return true;
        }
        axis = default; layer = 0; clockwise = false;
        return false;
    }

    public void NotifyComplete(CubeNxN cube)
    {
        bool requiresSolved = _preparedLocal is not null;
        _solutionQueue = null;
        _preparedLocal = null;
        IsRunning = false;
        IsHistoryPlayback = false;
        bool solved = CubeVerifier.IsSolved(cube);
        Step = solved || !requiresSolved ? PipelineStep.Done : PipelineStep.Failed;
        ReportStatus(solved ? $"✅ {_executionLabel} 완료 · 여섯 면 완성!"
            : $"{_executionLabel} 재생 완료 · 큐브는 아직 미완성입니다.");
    }

    public void StopSolving()
    {
        ++_requestVersion;
        _cts?.Cancel();
        _solutionQueue = null;
        Step = _preparedLocal?.Remaining.Count > 0 ? PipelineStep.Ready : PipelineStep.None;
        IsRunning = false;
        IsHistoryPlayback = false;
        ReportStatus(_preparedLocal?.Remaining.Count > 0
            ? $"중지했습니다. 전체 해법은 위에 남아 있습니다.\n처리를 누르면 남은 {_preparedLocal.Remaining.Count}회를 이어서 실행합니다."
            : string.IsNullOrEmpty(SolutionNotation)
            ? "풀이를 중지했습니다. 아직 계산된 해법이 없습니다."
            : "풀이를 중지했습니다. 계산된 전체 해법은 위에 남아 있습니다.");
    }

    public void QueueFromNotation(string notation, CubeNxN? cube)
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
        _preparedLocal = null;
        SolutionStages = Array.Empty<SolveStage>();
        var queue = new Queue<(LayerAxis, int, bool)>();
        foreach (var move in moves) queue.Enqueue((move.Axis, move.Layer, move.Clockwise));
        _solutionQueue = queue;
        SolutionNotation = notation.Trim();
        SolutionTurnCount = moves.Count;
        IsHistorySolution = false;
        IsHistoryPlayback = false;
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
        _solutionQueue = null;
        _preparedLocal = null;
        if (clearHistory) _moveHistory.Clear();
        Step = PipelineStep.None;
        Attempt = 0;
        IsRunning = false;
        IsHistoryPlayback = false;
        IsHistorySolution = false;
        SolutionTurnCount = 0;
        SolutionStages = Array.Empty<SolveStage>();
        StatusMessage = LastRequest = LastResponse = SolutionNotation = SolutionStatus = "";
    }
}
