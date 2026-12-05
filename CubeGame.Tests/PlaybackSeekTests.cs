using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class PlaybackSeekTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Absolute_jumps_match_every_prefix_and_preserve_annotations_history_and_resume(int size)
    {
        var (cube, solver, moves) = await Prepare(size);
        var initial = CubeVerifier.Clone(cube);
        string notation = solver.SolutionNotation;
        int initialHistory = solver.HistoryCount;
        var input = Pin(cube);
        var initialPins = input.Confirmed;
        foreach (int position in new[] { moves.Count, 3, 1, moves.Count - 1, 0, moves.Count, 0, 2 })
        {
            Assert.True(solver.RequestPlaybackSeek(position, cube));
            Assert.True(solver.TryApplyPlaybackSeek(cube, input));
            AssertPrefix(initial, cube, moves, position);
            Assert.Equal(position, solver.PlaybackPosition);
            Assert.Equal(position - 1, solver.HighlightedTurnIndex);
            Assert.Equal(initialHistory + position, solver.HistoryCount);
            Assert.False(solver.IsRunning); Assert.False(solver.HasPending);
            Assert.Equal(notation, solver.SolutionNotation);
            Assert.All(input.Confirmed, pin => Assert.Equal(pin.Color, cube[pin.X, pin.Y, pin.Z].FaceColors[(int)pin.Face]));
            if (position == 0) Assert.Equal(initialPins, input.Confirmed);
            Assert.Equal(position < moves.Count, solver.CanProcess);
        }
        Assert.True(solver.ProcessSolution(cube));
        while (solver.TryDequeueNext(out var axis, out int layer, out bool cw)) Commit(cube, solver, axis, layer, cw);
        solver.NotifyComplete(cube);
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(PipelineStep.Done, solver.Step);
    }

    [Fact]
    public async Task A_drag_during_an_in_flight_turn_uses_only_the_latest_absolute_destination()
    {
        var (cube, solver, moves) = await Prepare(3);
        var initial = CubeVerifier.Clone(cube);
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
        Assert.True(solver.RequestPlaybackSeek(moves.Count, cube));
        Assert.True(solver.RequestPlaybackSeek(0, cube));
        Assert.True(solver.RequestPlaybackSeek(3, cube));
        Assert.False(solver.TryApplyPlaybackSeek(cube));
        AssertPrefix(initial, cube, moves, 0);
        Assert.Equal(3, solver.PlaybackSeekTarget);
        Assert.True(solver.RequestPlaybackStep(1, cube)); // Adjust the pending jump rather than the old cursor.
        Assert.Equal(4, solver.PlaybackSeekTarget);
        Commit(cube, solver, axis, layer, cw);
        Assert.True(solver.TryApplyPlaybackSeek(cube));
        AssertPrefix(initial, cube, moves, 4);
        Assert.Equal(4, solver.PlaybackPosition);
        Assert.Null(solver.PlaybackSeekTarget);
        Assert.False(solver.TryDequeueNext(out _, out _, out _));
    }

    [Fact]
    public async Task Stop_cancels_a_pending_jump_but_finishes_the_current_turn()
    {
        var (cube, solver, moves) = await Prepare(3);
        var initial = CubeVerifier.Clone(cube);
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
        Assert.True(solver.RequestPlaybackSeek(moves.Count, cube));
        solver.StopSolving();
        Commit(cube, solver, axis, layer, cw);
        Assert.False(solver.TryApplyPlaybackSeek(cube));
        AssertPrefix(initial, cube, moves, 1);
        Assert.Equal(1, solver.PlaybackPosition);
        Assert.True(solver.CanProcess);
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void History_preview_seeks_both_ways_and_keeps_the_exact_remaining_history(int size)
    {
        var cube = new CubeNxN(size);
        var solver = new SolveController { UseHistoryMode = true };
        solver.SetCubeSize(size);
        foreach (var move in RubikNotation.Parse(size == 3 ? "R M U2 F' S" : "R 2R U2 2F' B", size))
        {
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
        }
        var initial = CubeVerifier.Clone(cube);
        var inverse = RubikNotation.Parse(solver.SolutionNotation, size);
        string notation = solver.SolutionNotation;
        var pins = Pin(cube);
        foreach (int position in new[] { inverse.Count, 0, 3, 1, inverse.Count, 0 })
        {
            Assert.True(solver.RequestPlaybackSeek(position, cube));
            Assert.True(solver.TryApplyPlaybackSeek(cube, pins));
            AssertPrefix(initial, cube, inverse, position);
            Assert.Equal(inverse.Count - position, solver.HistoryCount);
            Assert.Equal(notation, solver.SolutionNotation);
            Assert.All(pins.Confirmed, pin => Assert.Equal(pin.Color, cube[pin.X, pin.Y, pin.Z].FaceColors[(int)pin.Face]));
        }
        Assert.True(solver.RequestPlaybackStep(1, cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
        Commit(cube, solver, axis, layer, cw);
        AssertPrefix(initial, cube, inverse, 1);
        Assert.Equal(inverse.Count - 1, solver.HistoryCount);
    }

    [Fact]
    public async Task Invalid_positions_and_stale_cubes_never_apply_a_jump()
    {
        var (cube, solver, moves) = await Prepare(3);
        string before = CubeStateCodec.Fingerprint(cube);
        Assert.False(solver.RequestPlaybackSeek(-1, cube));
        Assert.False(solver.RequestPlaybackSeek(moves.Count + 1, cube));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        cube.RotateLayer(LayerAxis.Y, 1, true);
        string changed = CubeStateCodec.Fingerprint(cube);
        int history = solver.HistoryCount;
        Assert.False(solver.RequestPlaybackSeek(moves.Count, cube));
        Assert.Equal(changed, CubeStateCodec.Fingerprint(cube));
        Assert.Equal(history, solver.HistoryCount);
        Assert.False(solver.HasNavigableSolution);
    }

    [Fact]
    public async Task A_bad_history_rejects_the_entire_jump_without_changing_colors_or_pins()
    {
        var (cube, solver, moves) = await Prepare(3);
        var input = Pin(cube);
        Assert.True(solver.RequestPlaybackSeek(1, cube));
        Assert.True(solver.TryApplyPlaybackSeek(cube, input));
        var move = moves[0];
        solver.CommitHistoryUndo(move.Axis, move.Layer, !move.Clockwise); // Simulate inconsistent bookkeeping.
        string before = CubeStateCodec.Fingerprint(cube);
        var pins = input.Confirmed;
        int history = solver.HistoryCount;
        Assert.True(solver.RequestPlaybackSeek(0, cube));
        Assert.False(solver.TryApplyPlaybackSeek(cube, input));
        Assert.Equal(PipelineStep.Failed, solver.Step);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.Equal(pins, input.Confirmed);
        Assert.Equal(history, solver.HistoryCount);
    }

    private static async Task<(CubeNxN Cube, SolveController Solver, List<RubikNotation.Move> Moves)> Prepare(int size)
    {
        string notation = size == 3 ? "R2 U' M F' S2 D" : "2R2 U' 2F 2B' D R2";
        var moves = RubikNotation.Parse(notation, size);
        var cube = new CubeNxN(size);
        var solver = new SolveController(new PreparedSolver(notation), action => { action(); return Task.CompletedTask; });
        solver.SetCubeSize(size);
        foreach (var move in moves.AsEnumerable().Reverse())
        {
            cube.RotateLayer(move.Axis, move.Layer, !move.Clockwise);
            solver.RecordMove(move.Axis, move.Layer, !move.Clockwise);
        }
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.Equal(PipelineStep.Ready, solver.Step);
        return (cube, solver, moves);
    }

    private static CubeColorInput Pin(CubeNxN cube)
    {
        var input = new CubeColorInput();
        if (cube.Size == 3)
        {
            var corner = cube.AllCubies.First(p => p.FaceColors.Count(color => color.A != 0) == 3);
            var face = Enum.GetValues<FaceDir>().First(f => corner.FaceColors[(int)f].A != 0);
            input.ChangeColor(cube, corner, face, corner.FaceColors[(int)face]);
        }
        return input;
    }
    private static void Commit(CubeNxN cube, SolveController solver, LayerAxis axis, int layer, bool cw)
    {
        bool undo = solver.ConsumeHistoryOnCommit;
        cube.RotateLayer(axis, layer, cw);
        if (undo) solver.CommitHistoryUndo(axis, layer, cw);
        else solver.RecordMove(axis, layer, cw, fromSolver: true);
        solver.NotifyPlaybackTurnCommitted(cube);
    }
    private static void AssertPrefix(CubeNxN initial, CubeNxN actual, IReadOnlyList<RubikNotation.Move> moves, int position)
    {
        var expected = CubeVerifier.Clone(initial);
        foreach (var move in moves.Take(position)) expected.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        Assert.Equal(CubeStateCodec.Fingerprint(expected), CubeStateCodec.Fingerprint(actual));
    }
    private sealed class PreparedSolver(string notation) : ILocalCubeSolver
    {
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
            => Task.FromResult(new LocalSolveResult(notation, "seek test", "test", 0, 0));
    }
}
