using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class LblSolverTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Theory]
    [InlineData(0)] [InlineData(60)] [InlineData(120)]
    [InlineData(180)] [InlineData(240)] [InlineData(300)]
    public async Task Three_by_three_solves_360_scrambles_and_every_teaching_phase_preserves_its_goals(int start)
    {
        var solver = new LblCubeSolver();
        var counts = new List<int>();
        for (int seed = start; seed < start + 60; seed++)
        {
            var cube = Scramble(3, seed, 20 + seed % 61);
            string original = CubeStateCodec.Fingerprint(cube);
            var result = await solver.SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.Equal(original, CubeStateCodec.Fingerprint(cube));
            Assert.Contains("LBL", result.Model);
            Assert.Equal(7, result.Stages!.Count(stage => stage.Name.StartsWith("LBL")));
            AssertStages(cube, result, $"3x3 seed {seed}");
            counts.Add(result.Stages![^1].EndTurn);
        }
        output.WriteLine($"LBL 3x3 seeds {start}..{start + 59}: min={counts.Min()}, mean={counts.Average():F1}, max={counts.Max()} quarter-turns");
    }

    [Theory]
    [InlineData(4)] [InlineData(5)]
    public async Task Reduction_and_lbl_need_no_model_and_solve_twenty_states_per_size(int size)
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var cube = Scramble(size, seed + 700, 40);
            var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.Contains("축소법", result.Model);
            AssertStages(cube, result, $"{size}x{size} seed {seed}");
        }
    }

    [Theory]
    [InlineData(4, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2")]
    [InlineData(4, "R")]
    [InlineData(5, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2")]
    public async Task Parity_cases_finish_with_lbl_in_the_actual_size(int size, string notation)
    {
        var cube = new CubeNxN(size);
        foreach (var move in RubikNotation.Parse(notation, size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Contains(result.Stages!, stage => stage.Name.Contains("패리티"));
        AssertStages(cube, result, notation);
    }

    [Fact]
    public async Task A_cancelled_lbl_request_never_changes_the_cube()
    {
        var cube = Scramble(3, 99, 40);
        string original = CubeStateCodec.Fingerprint(cube);
        using var source = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LblCubeSolver().SolveAsync(cube, progress =>
        {
            source.Cancel(); return Task.CompletedTask;
        }, source.Token));
        Assert.Equal(original, CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Lbl_mode_never_calls_the_model_and_keeps_phases_when_stopped_and_resumed(int size)
    {
        var cube = Scramble(size, 885 + size, 40);
        string initial = CubeStateCodec.Fingerprint(cube);
        var model = new ForbiddenModel();
        var controller = new SolveController(model, action => { action(); return Task.CompletedTask; }) { UseLblMode = true };
        controller.RequestSolve("", cube);
        await controller.PreparationTask;
        Assert.Equal(PipelineStep.Ready, controller.Step);
        Assert.True(controller.UseLblMode);
        Assert.False(controller.UseHistoryMode);
        Assert.Equal(initial, CubeStateCodec.Fingerprint(cube));
        Assert.False(controller.HasPending);
        Assert.False(model.Called);
        Assert.True(controller.ProcessSolution(cube));
        Assert.Equal("LBL 풀이", controller.ExecutionLabel);
        Assert.True(controller.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        string notation = controller.SolutionNotation;
        controller.StopSolving();
        cube.RotateLayer(axis, layer, clockwise);
        controller.RecordMove(axis, layer, clockwise, fromSolver: true);
        controller.NotifyPlaybackTurnCommitted(cube);
        Assert.True(controller.IsPlaybackPaused);
        Assert.Equal(notation, controller.SolutionNotation);
        Assert.True(controller.ProcessSolution(cube));
        var seen = new HashSet<string>();
        while (controller.TryDequeueNext(out axis, out layer, out clockwise))
        {
            seen.Add(controller.PlaybackStageName);
            cube.RotateLayer(axis, layer, clockwise);
            controller.RecordMove(axis, layer, clockwise, fromSolver: true);
            controller.NotifyPlaybackTurnCommitted(cube);
        }
        controller.NotifyComplete(cube);
        Assert.Equal(PipelineStep.Done, controller.Step);
        Assert.Contains("LBL 풀이 완료", controller.StatusMessage);
        Assert.Contains(seen, name => name.StartsWith("LBL 7단계"));
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(notation, controller.SolutionNotation);
    }

    [Fact]
    public async Task Changing_methods_is_exclusive_and_discards_prepared_moves_without_losing_history()
    {
        var cube = new CubeNxN();
        var controller = new SolveController(new ForbiddenModel(), action => { action(); return Task.CompletedTask; });
        foreach (var move in ScrambleSettings.CreateMoves(20, new Random(321)))
        { cube.RotateLayer(move.Axis, move.Layer, move.Clockwise); controller.RecordMove(move.Axis, move.Layer, move.Clockwise); }
        controller.UseLblMode = true;
        controller.RequestSolve("", cube); await controller.PreparationTask;
        Assert.True(controller.CanProcess);
        controller.SetMethod(SolveMethod.LocalModel);
        Assert.False(controller.CanProcess);
        Assert.False(controller.UseLblMode);
        Assert.Equal(20, controller.HistoryCount);
        controller.UseHistoryMode = true;
        Assert.False(controller.UseLblMode);
        Assert.Equal(20, controller.SolutionTurnCount);
        controller.UseLblMode = true;
        Assert.False(controller.UseHistoryMode);
        Assert.False(controller.CanProcess);
        Assert.Equal(20, controller.HistoryCount);
    }

    [Fact]
    public async Task A_superseded_lbl_calculation_cannot_replace_a_new_model_solution()
    {
        var cube = SolverTests.Scrambled("R");
        var deferred = new DeferredLbl();
        var controller = new SolveController(new OneMoveModel(), action => { action(); return Task.CompletedTask; }, deferred)
            { UseLblMode = true };
        controller.RequestSolve("", cube);
        Task old = controller.PreparationTask;
        controller.SetMethod(SolveMethod.LocalModel);
        controller.RequestSolve("", cube); await controller.PreparationTask;
        deferred.Finish(); await old;
        Assert.Equal("R'", controller.SolutionNotation);
        Assert.Equal(PipelineStep.Ready, controller.Step);
        Assert.False(controller.UseLblMode);
    }

    [Fact]
    public async Task Lbl_completion_cannot_report_success_without_actual_six_face_completion()
    {
        var cube = Scramble(3, 123, 40);
        var controller = new SolveController(new ForbiddenModel(), action => { action(); return Task.CompletedTask; }) { UseLblMode = true };
        controller.RequestSolve("", cube); await controller.PreparationTask;
        Assert.True(controller.ProcessSolution(cube));
        controller.NotifyComplete(cube);
        Assert.Equal(PipelineStep.Failed, controller.Step);
    }

    [Fact]
    public async Task An_impossible_single_flipped_edge_is_rejected_without_changing_the_input()
    {
        var cube = new CubeNxN();
        foreach (int layer in cube.Layers)
        { cube.RotateLayer(LayerAxis.Z, layer, true); cube.RotateLayer(LayerAxis.Z, layer, true); }
        var edge = cube[0, 1, -1];
        (edge.FaceColors[(int)FaceDir.Up], edge.FaceColors[(int)FaceDir.Front]) = (edge.FaceColors[(int)FaceDir.Front], edge.FaceColors[(int)FaceDir.Up]);
        string before = CubeStateCodec.Fingerprint(cube);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    private sealed class ForbiddenModel : ILocalCubeSolver
    {
        public bool Called { get; private set; }
        public Task<LocalSolveResult> SolveAsync(CubeNxN cube, Func<LocalSolveProgress, Task> progress, CancellationToken ct)
        { Called = true; throw new InvalidOperationException("The LBL path must not use the model."); }
    }
    private sealed class OneMoveModel : ILocalCubeSolver
    {
        public Task<LocalSolveResult> SolveAsync(CubeNxN cube, Func<LocalSolveProgress, Task> progress, CancellationToken ct)
            => Task.FromResult(new LocalSolveResult("R'", "test model", "test", 0, 0));
    }
    private sealed class DeferredLbl : ILocalCubeSolver
    {
        private readonly TaskCompletionSource<LocalSolveResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<LocalSolveResult> SolveAsync(CubeNxN cube, Func<LocalSolveProgress, Task> progress, CancellationToken ct) => _result.Task;
        public void Finish() => _result.SetResult(new("R", "old LBL", "test", 0, 0));
    }

    private static CubeNxN Scramble(int size, int seed, int count)
    {
        var cube = new CubeNxN(size);
        foreach (var move in ScrambleSettings.CreateMoves(count, new Random(seed), size))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        return cube;
    }

    private static void AssertStages(CubeNxN cube, LocalSolveResult result, string context)
    {
        Assert.True(RubikNotation.TryParse(result.Moves, out var moves, out string error, cube.Size), error);
        Assert.True(CubeVerifier.VerifySolution(cube, moves), context);
        Assert.Equal(moves.Count, result.Stages![^1].EndTurn);
        var replay = CubeVerifier.Clone(cube);
        int committed = 0;
        foreach (var stage in result.Stages)
        {
            Assert.InRange(stage.EndTurn, committed, moves.Count);
            while (committed < stage.EndTurn)
            {
                var move = moves[committed++]; replay.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            }
            if (!stage.Name.StartsWith("LBL")) continue;
            int number = stage.Name[4] - '0';
            var faces = CubeStateCodec.CaptureFaces(replay).ToDictionary(pair => pair.Key, pair => SampleThree(pair.Value, replay.Size));
            Assert.Equal('W', faces["D"][4]); Assert.Equal('G', faces["F"][4]);
            Assert.True(new[] { 1, 3, 5, 7 }.All(i => faces["D"][i] == 'W'), context + stage.Name);
            Assert.True(new[] { "F", "R", "B", "L" }.All(f => faces[f][7] == faces[f][4]), context + stage.Name);
            if (number >= 2)
            {
                Assert.All(faces["D"], color => Assert.Equal('W', color));
                Assert.True(new[] { "F", "R", "B", "L" }.All(f => Enumerable.Range(6, 3).All(i => faces[f][i] == faces[f][4])), context + stage.Name);
            }
            if (number >= 3)
                Assert.True(new[] { "F", "R", "B", "L" }.All(f => Enumerable.Range(3, 6).All(i => faces[f][i] == faces[f][4])), context + stage.Name);
            if (number >= 4) Assert.True(new[] { 1, 3, 5, 7 }.All(i => faces["U"][i] == 'Y'), context + stage.Name);
            if (number >= 5) Assert.All(faces["U"], color => Assert.Equal('Y', color));
            if (number >= 6)
                Assert.True(new[] { "F", "R", "B", "L" }.All(f => new[] { 0, 2 }.All(i => faces[f][i] == faces[f][4])), context + stage.Name);
            if (number == 7) Assert.True(CubeVerifier.IsSolved(replay), context);
        }
    }
    private static string SampleThree(string face, int size)
        => string.Concat(new[] { 0, size / 2, size - 1 }.SelectMany(row =>
            new[] { 0, size / 2, size - 1 }.Select(col => face[row * size + col])));
}
