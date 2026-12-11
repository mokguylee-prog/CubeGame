using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class QuickScrambleTests
{
    private static Task Dispatch(Action action) { action(); return Task.CompletedTask; }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Quick_scramble_matches_turn_by_turn_scramble(int size)
    {
        var moves = ScrambleSettings.CreateMoves(60, new Random(size * 101), size);
        var quick = new CubeNxN(size);
        var recorded = new List<RubikNotation.Move>();
        ScrambleSettings.ApplyInstantly(quick, moves, recorded.Add);

        var animated = new CubeNxN(size);
        foreach (var move in moves) animated.RotateLayer(move.Axis, move.Layer, move.Clockwise);

        Assert.Equal(moves, recorded);
        Assert.False(CubeVerifier.IsSolved(quick));
        Assert.Equal(CubeStateCodec.Fingerprint(animated), CubeStateCodec.Fingerprint(quick));
    }

    [Fact]
    public void Quick_scramble_keeps_history_so_reverse_playback_restores_the_cube()
    {
        var cube = new Cube3x3();
        var solver = new SolveController(new NoSolver(), Dispatch) { UseHistoryMode = true };
        var moves = ScrambleSettings.CreateMoves(40, new Random(7), 3);
        ScrambleSettings.ApplyInstantly(cube, moves, move => solver.RecordMove(move.Axis, move.Layer, move.Clockwise));
        Assert.Equal(40, solver.HistoryCount);

        solver.RequestSolve("", cube);
        while (solver.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.CommitHistoryUndo(axis, layer, clockwise);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(0, solver.HistoryCount);
    }

    [Fact]
    public void Default_scramble_uses_25_animated_turns()
    {
        var settings = new ScrambleSettings(ScrambleCountMode.Fixed);
        Assert.Equal(25, settings.ChooseCount(new Random(1)));
        Assert.False(settings.Quick);
        Assert.True(new ScrambleSettings(ScrambleCountMode.Fixed, Quick: true).Quick);
    }

    private sealed class NoSolver : ILocalCubeSolver
    {
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken ct)
            => throw new InvalidOperationException("history mode must not call the model");
    }
}
