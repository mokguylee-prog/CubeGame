using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class SolverTests
{
    private static Task Dispatch(Action action) { action(); return Task.CompletedTask; }

    public static Cube3x3 Scrambled(string notation)
    {
        var cube = new Cube3x3();
        foreach (var move in RubikNotation.Parse(notation)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        return cube;
    }

    [Theory]
    [InlineData("U")][InlineData("D")][InlineData("L")][InlineData("R")]
    [InlineData("F")][InlineData("B")][InlineData("M")][InlineData("E")][InlineData("S")]
    public void Every_move_and_its_inverse_restore_the_actual_cube(string token)
    {
        var cube = Scrambled(token + " " + token + "'");
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(CubeStateCodec.Fingerprint(new Cube3x3()), CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData("Analysis failed: Error")][InlineData("R banana U")]
    [InlineData("Rw")][InlineData("r")][InlineData("R3")][InlineData("")]
    public void Invalid_tokens_never_turn_into_partial_move_sequences(string input)
    {
        Assert.False(RubikNotation.TryParse(input, out var moves, out _));
        Assert.Empty(moves);
    }

    [Fact]
    public void Half_turns_and_unicode_primes_preserve_their_meaning()
    {
        var cube = Scrambled("R2 U’ U R2'");
        Assert.True(CubeVerifier.IsSolved(cube));
    }

    [Fact]
    public void Blank_stickers_cannot_count_as_a_solved_face()
    {
        var cube = new Cube3x3();
        cube[0, 1, 0].SetFace(FaceDir.Up, Colors.Transparent);
        Assert.False(CubeVerifier.IsSolved(cube));
        Assert.Throws<InvalidOperationException>(() => CubeStateCodec.CaptureFaces(cube));
    }

    [Fact]
    public void Verification_does_not_change_the_live_cube()
    {
        var cube = Scrambled("R U F2");
        string before = CubeStateCodec.Fingerprint(cube);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse("F2 U' R'")));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public async Task Verified_model_moves_wait_for_the_process_button_before_playing()
    {
        var cube = Scrambled("R U F2");
        var solver = new SolveController(new FakeSolver("F2 U' R'"), Dispatch);
        Assert.False(solver.UseHistoryMode);
        string before = CubeStateCodec.Fingerprint(cube);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.False(solver.IsRunning);
        Assert.False(solver.HasPending);
        Assert.False(solver.TryDequeueNext(out _, out _, out _));
        Assert.True(solver.CanProcess);
        Assert.Equal(PipelineStep.Ready, solver.Step);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.HasPending);
        Assert.Equal(PipelineStep.Executing, solver.Step);
        while (solver.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.RecordMove(axis, layer, clockwise, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        solver.NotifyComplete(cube);
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(PipelineStep.Done, solver.Step);
        Assert.Contains("여섯 면 완성", solver.StatusMessage);
        Assert.Equal("F2 U' R'", solver.SolutionNotation);
        Assert.False(solver.CanProcess);
    }

    [Fact]
    public async Task Playback_position_counts_each_turn_and_survives_stop_and_resume()
    {
        var cube = Scrambled("R U F2");
        var solver = new SolveController(new FakeSolver("F2 U' R'"), Dispatch);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        int total = solver.SolutionTurnCount;
        Assert.True(total > 0);
        Assert.False(solver.IsPlaybackVisible); // 계산만 하고 아직 재생 전
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.IsPlaybackVisible);
        Assert.Equal(0, solver.PlaybackPosition);

        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        Assert.Equal(1, solver.PlaybackPosition);
        Assert.Equal(total - 1, solver.PlaybackRemaining);
        solver.StopSolving(); // 첫 회전이 애니메이션 중일 때 중지
        cube.RotateLayer(axis, layer, clockwise);
        solver.RecordMove(axis, layer, clockwise, fromSolver: true);
        solver.NotifyPlaybackTurnCommitted(cube);
        Assert.True(solver.IsPlaybackPaused);
        Assert.True(solver.IsPlaybackVisible);
        Assert.Equal(1, solver.PlaybackPosition);

        Assert.True(solver.ProcessSolution(cube));
        int expected = 1;
        while (solver.TryDequeueNext(out axis, out layer, out clockwise))
        {
            Assert.Equal(++expected, solver.PlaybackPosition);
            Assert.Equal(total - expected, solver.PlaybackRemaining);
            cube.RotateLayer(axis, layer, clockwise);
            solver.RecordMove(axis, layer, clockwise, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        Assert.Equal(total, expected);
        solver.NotifyComplete(cube);
        Assert.False(solver.IsPlaybackVisible);
    }

    [Fact]
    public void History_playback_reports_position_out_of_all_recorded_turns()
    {
        var cube = new Cube3x3();
        var solver = new SolveController(new FakeSolver("must not run"), Dispatch) { UseHistoryMode = true };
        foreach (var (axis, layer, clockwise) in new[] { (LayerAxis.X, 1, true), (LayerAxis.Y, 1, true), (LayerAxis.X, 0, false) })
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.RecordMove(axis, layer, clockwise);
        }
        solver.RequestSolve("", cube);
        Assert.Equal(3, solver.SolutionTurnCount);
        for (int turn = 1; turn <= 3; turn++)
        {
            Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
            Assert.Equal(turn, solver.PlaybackPosition);
            Assert.Equal(3 - turn, solver.PlaybackRemaining);
            cube.RotateLayer(axis, layer, clockwise);
            solver.CommitHistoryUndo(axis, layer, clockwise);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
    }

    [Fact]
    public async Task Stopping_playback_preserves_the_full_verified_solution()
    {
        var cube = Scrambled("R U F2");
        var solver = new SolveController(new FakeSolver("F2 U' R'"), Dispatch);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        cube.RotateLayer(axis, layer, clockwise);
        solver.NotifyPlaybackTurnCommitted(cube);
        solver.StopSolving();
        Assert.False(solver.IsRunning);
        Assert.False(solver.HasPending);
        Assert.Equal("F2 U' R'", solver.SolutionNotation);
        Assert.Contains("중지", solver.StatusMessage);
        solver.ReportStatus("다른 진행 상태");
        Assert.Equal("F2 U' R'", solver.SolutionNotation);
    }

    [Fact]
    public async Task Stopped_local_processing_resumes_only_the_remaining_turns()
    {
        var cube = Scrambled("R U F2");
        var solver = new SolveController(new FakeSolver("F2 U' R'"), Dispatch);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        solver.StopSolving(); // The first animation has started but has not committed yet.
        Assert.False(solver.CanProcess);
        Assert.False(solver.TryDequeueNext(out _, out _, out _));
        cube.RotateLayer(axis, layer, clockwise);
        solver.RecordMove(axis, layer, clockwise, fromSolver: true);
        solver.NotifyPlaybackTurnCommitted(cube);
        Assert.True(solver.CanProcess);
        Assert.Equal(3, solver.RemainingLocalTurns);
        Assert.Equal("F2 U' R'", solver.SolutionNotation);
        Assert.True(solver.ProcessSolution(cube));
        int resumed = 0;
        while (solver.TryDequeueNext(out axis, out layer, out clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.RecordMove(axis, layer, clockwise, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
            resumed++;
        }
        solver.NotifyComplete(cube);
        Assert.Equal(3, resumed);
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal("F2 U' R'", solver.SolutionNotation);
        Assert.False(solver.CanProcess);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Changed_cube_cannot_process_an_old_prepared_solution(bool recordChange)
    {
        var cube = Scrambled("R");
        var solver = new SolveController(new FakeSolver("R'"), Dispatch);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        cube.RotateLayer(LayerAxis.Y, 1, true);
        if (recordChange) solver.RecordMove(LayerAxis.Y, 1, true);
        string changed = CubeStateCodec.Fingerprint(cube);
        Assert.False(solver.ProcessSolution(cube));
        Assert.False(solver.HasPending);
        Assert.False(solver.CanProcess);
        Assert.Equal(changed, CubeStateCodec.Fingerprint(cube));
        Assert.Equal("R'", solver.SolutionNotation);
    }

    [Fact]
    public async Task History_preview_replaces_the_prepared_local_solution()
    {
        var cube = Scrambled("R");
        var solver = new SolveController(new FakeSolver("R'"), Dispatch);
        solver.RecordMove(LayerAxis.X, 1, true);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.True(solver.CanProcess);
        solver.UseHistoryMode = true;
        solver.PreviewHistory();
        Assert.True(solver.IsHistorySolution);
        Assert.False(solver.CanProcess);
        solver.UseHistoryMode = false;
        Assert.False(solver.ProcessSolution(cube));
    }

    [Fact]
    public async Task History_playback_cannot_consume_a_previously_prepared_local_solution()
    {
        var cube = Scrambled("R");
        var solver = new SolveController(new FakeSolver("R'"), Dispatch);
        solver.RecordMove(LayerAxis.X, 1, true);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        solver.UseHistoryMode = true;
        solver.RequestSolve("", cube);
        int turns = 0;
        while (solver.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.CommitHistoryUndo(axis, layer, clockwise);
            solver.NotifyPlaybackTurnCommitted(cube);
            turns++;
        }
        Assert.Equal(1, turns);
        Assert.Equal(0, solver.HistoryCount);
        Assert.True(CubeVerifier.IsSolved(cube));
    }

    [Fact]
    public void History_mode_exposes_the_actual_inverse_sequence_even_after_stop()
    {
        var cube = new Cube3x3();
        var solver = new SolveController(new FakeSolver("must not run"), Dispatch) { UseHistoryMode = true };
        foreach (var move in RubikNotation.Parse("R M U'"))
        {
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
        }
        solver.RequestSolve("", cube);
        string solution = solver.SolutionNotation;
        Assert.Equal("U M' R'", solution);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(solution)));
        solver.StopSolving();
        Assert.Equal(solution, solver.SolutionNotation);
        Assert.False(solver.HasPending);
    }

    [Fact]
    public void Stopping_manual_notation_preserves_it_but_reset_clears_it()
    {
        var solver = new SolveController(new FakeSolver("must not run"), Dispatch);
        solver.QueueFromNotation("R'", Scrambled("R"));
        solver.StopSolving();
        Assert.Equal("R'", solver.SolutionNotation);
        solver.Reset();
        Assert.Empty(solver.SolutionNotation);
    }

    [Theory]
    [InlineData("R")][InlineData("Analysis failed")]
    public async Task Bad_model_results_leave_the_cube_untouched(string response)
    {
        var cube = Scrambled("R U F2");
        string before = CubeStateCodec.Fingerprint(cube);
        var solver = new SolveController(new FakeSolver(response), Dispatch);
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.False(solver.HasPending);
        Assert.False(solver.IsRunning);
        Assert.Equal(PipelineStep.Failed, solver.Step);
        Assert.False(solver.CanProcess);
        Assert.Empty(solver.SolutionNotation);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public async Task Stopping_discards_a_late_model_result()
    {
        var fake = new DeferredSolver();
        var cube = Scrambled("R");
        var solver = new SolveController(fake, Dispatch);
        solver.RequestSolve("", cube);
        Task preparation = solver.PreparationTask;
        solver.StopSolving();
        Assert.True(fake.Token.IsCancellationRequested);
        fake.Reply.SetResult(new("R'", "AlphaCube small", "test", 1, 0));
        await preparation;
        Assert.False(solver.HasPending);
        Assert.False(solver.IsRunning);
        Assert.Equal(PipelineStep.None, solver.Step);
        Assert.Contains("중지", solver.StatusMessage);
        Assert.Empty(solver.SolutionNotation);
        Assert.False(CubeVerifier.IsSolved(cube));
    }

    [Fact]
    public async Task A_changed_cube_discards_a_result_for_the_old_snapshot()
    {
        var fake = new DeferredSolver();
        var cube = Scrambled("R");
        var solver = new SolveController(fake, Dispatch);
        solver.RequestSolve("", cube);
        cube.RotateLayer(LayerAxis.Y, 1, true);
        fake.Reply.SetResult(new("R'", "AlphaCube small", "test", 1, 0));
        await solver.PreparationTask;
        Assert.False(solver.HasPending);
        Assert.Equal(PipelineStep.Failed, solver.Step);
        Assert.Contains("변경", solver.StatusMessage);
    }

    [Fact]
    public async Task A_completed_old_request_cannot_overwrite_a_new_request()
    {
        var fake = new DeferredSolver();
        var cube = Scrambled("R");
        var solver = new SolveController(fake, Dispatch);
        solver.RequestSolve("", cube);
        Task old = solver.PreparationTask;
        var oldReply = fake.Reply;
        solver.Reset();
        fake.Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        solver.RequestSolve("", cube);
        Task current = solver.PreparationTask;
        fake.Reply.SetResult(new("R'", "AlphaCube small", "test", 1, 0));
        await current;
        oldReply.SetResult(new("R", "AlphaCube small", "test", 1, 0));
        await old;
        Assert.False(solver.HasPending);
        Assert.True(solver.CanProcess);
        Assert.Equal(PipelineStep.Ready, solver.Step);
        Assert.Equal("R'", solver.SolutionNotation);
    }

    private sealed class FakeSolver(string moves) : ILocalCubeSolver
    {
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken ct)
            => Task.FromResult(new LocalSolveResult(moves, "AlphaCube small", "test", 1, 0));
    }

    private sealed class DeferredSolver : ILocalCubeSolver
    {
        public TaskCompletionSource<LocalSolveResult> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken Token;
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken ct)
        {
            Token = ct;
            return Reply.Task;
        }
    }
}
