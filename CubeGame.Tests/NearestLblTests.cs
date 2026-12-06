using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class NearestLblTests
{
    private const string Corners = "R' F R' B2 R F' R' B2 R2";
    private const string Edges = "R U' R U R U R U' R' U' R2";

    [Theory]
    [InlineData(1, "R U R' U'")]
    [InlineData(2, "U R U' R' U' F' U F")]
    [InlineData(3, "F R U R' U' F'")]
    [InlineData(4, "R U R' U R U2 R'")]
    [InlineData(5, Corners)]
    [InlineData(6, Edges)]
    public async Task Detects_the_completed_prefix_and_only_returns_remaining_stages(int completed, string scramble)
    {
        var cube = Fixture(3, scramble);
        string before = CubeStateCodec.Fingerprint(cube);
        var analysis = LblStageAnalyzer.Analyze(cube);
        Assert.Equal(completed, analysis.CompletedStages);
        var result = await new LblCubeSolver(LblStartMode.NearestStage).SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.Equal($"LBL {completed + 1}단계", result.Stages![0].Name.Split(" · ")[0]);
        Assert.All(result.Stages, stage => Assert.True(stage.Name[4] - '0' > completed));
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
        AssertCompletedLayersAtBoundaries(cube, result, analysis);
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Two_layers_and_a_uniform_top_resume_at_six_without_reduction_or_whole_cube_turns(int size)
    {
        var cube = Fixture(size, Corners);
        var analysis = LblStageAnalyzer.Analyze(cube);
        Assert.False(analysis.RequiresReduction);
        Assert.Equal(5, analysis.CompletedStages);
        var result = await new LblCubeSolver(LblStartMode.NearestStage).SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        var moves = RubikNotation.Parse(result.Moves, size);
        Assert.All(moves, move => Assert.Equal(cube.Radius, Math.Abs(move.Layer)));
        Assert.All(result.Stages!, stage => Assert.StartsWith("LBL ", stage.Name));
        Assert.StartsWith("LBL 6단계", result.Stages![0].Name);
        Assert.True(CubeVerifier.VerifySolution(cube, moves));
        AssertCompletedLayersAtBoundaries(cube, result, analysis);
    }

    [Fact]
    public async Task Any_color_and_all_24_physical_orientations_keep_the_completed_two_layers()
    {
        for (int side = 0; side < 6; side++)
        for (int yaw = 0; yaw < 4; yaw++)
        {
            var cube = Fixture(3, Edges);
            switch (side)
            {
                case 1: RotateWhole(cube, LayerAxis.X, 1); break;
                case 2: RotateWhole(cube, LayerAxis.X, 2); break;
                case 3: RotateWhole(cube, LayerAxis.X, 3); break;
                case 4: RotateWhole(cube, LayerAxis.Z, 1); break;
                case 5: RotateWhole(cube, LayerAxis.Z, 3); break;
            }
            RotateWhole(cube, LayerAxis.Y, yaw);
            var analysis = LblStageAnalyzer.Analyze(cube);
            Assert.Equal(6, analysis.CompletedStages);
            string before = CubeStateCodec.Fingerprint(cube);
            var result = await new LblCubeSolver(LblStartMode.NearestStage).SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
            Assert.Single(result.Stages!);
            Assert.StartsWith("LBL 7단계", result.Stages![0].Name);
            Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
            AssertCompletedLayersAtBoundaries(cube, result, analysis);
        }
    }

    [Fact]
    public async Task Traditional_mode_remains_available_and_a_late_stage_can_avoid_rebuilding_white_layers()
    {
        var cube = Fixture(3, Corners);
        var normal = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        var nearest = await new LblCubeSolver(LblStartMode.NearestStage).SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(7, normal.Stages!.Length);
        Assert.StartsWith("LBL 1단계", normal.Stages[0].Name);
        Assert.StartsWith("LBL 6단계", nearest.Stages![0].Name);
        Assert.True(RubikNotation.Parse(nearest.Moves).Count < RubikNotation.Parse(normal.Moves).Count);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(normal.Moves)));
    }

    [Fact]
    public void A_uniform_top_alone_does_not_count_as_completed_first_two_layers()
    {
        var cube = Fixture(3, "U D");
        Assert.True(LblStageAnalyzer.Analyze(cube).CompletedStages < 3);
    }

    [Theory]
    [InlineData(4, "2R U 2R' F")]
    [InlineData(5, "2R U 2R' F")]
    [InlineData(4, "2R2 U2 2R2 U2 2U2 2R2 U2 2U2")]
    [InlineData(4, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2")]
    public async Task Mixed_centers_or_parity_use_reduction_before_the_nearest_lbl_finish(int size, string scramble)
    {
        var cube = Fixture(size, scramble);
        Assert.True(LblStageAnalyzer.Analyze(cube).RequiresReduction);
        string before = CubeStateCodec.Fingerprint(cube);
        var result = await new LblCubeSolver(LblStartMode.NearestStage).SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Contains(result.Stages!, stage => stage.Name.StartsWith("축소법"));
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves, size)));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public async Task Impossible_input_and_cancellation_do_not_change_the_source()
    {
        var cube = Fixture(3, Edges);
        var edge = cube[0, 1, -1];
        (edge.FaceColors[(int)FaceDir.Up], edge.FaceColors[(int)FaceDir.Front]) =
            (edge.FaceColors[(int)FaceDir.Front], edge.FaceColors[(int)FaceDir.Up]);
        string before = CubeStateCodec.Fingerprint(cube);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LblCubeSolver(LblStartMode.NearestStage)
            .SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LblCubeSolver(LblStartMode.NearestStage)
            .SolveAsync(Fixture(3, Corners), _ => Task.CompletedTask, cancelled.Token));
    }

    [Fact]
    public async Task The_selected_strategy_is_forwarded_without_calling_the_other_solver()
    {
        var normal = new StrategyStub(); var nearest = new StrategyStub();
        var controller = new SolveController(dispatch: action => { action(); return Task.CompletedTask; },
            lblSolver: normal, nearestLblSolver: nearest) { UseLblMode = true };
        var cube = Fixture(3, "R");
        controller.RequestSolve("", cube, lblStartMode: LblStartMode.NearestStage);
        await controller.PreparationTask;
        Assert.Equal(0, normal.Calls); Assert.Equal(1, nearest.Calls);
        Assert.Equal(PipelineStep.Ready, controller.Step);
        Assert.Contains("근접 단계", controller.ExecutionLabel);
        controller.RequestSolve("", cube, lblStartMode: LblStartMode.FromBeginning);
        await controller.PreparationTask;
        Assert.Equal(1, normal.Calls); Assert.Equal(1, nearest.Calls);
        Assert.Equal("LBL 풀이", controller.ExecutionLabel);
    }

    private sealed class StrategyStub : ILocalCubeSolver
    {
        public int Calls;
        public Task<LocalSolveResult> SolveAsync(CubeNxN cube, Func<LocalSolveProgress, Task> progress, CancellationToken token)
        { Calls++; return Task.FromResult(new LocalSolveResult("R'", "test", "규칙", 0, 0)); }
    }

    private static CubeNxN Fixture(int size, string notation)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        foreach (var move in RubikNotation.Parse(notation, size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        return cube;
    }
    private static void RotateWhole(CubeNxN cube, LayerAxis axis, int count)
    {
        for (int i = 0; i < count; i++)
        foreach (int layer in cube.Layers) cube.RotateLayer(axis, layer, true);
    }

    private static void AssertCompletedLayersAtBoundaries(CubeNxN source, LocalSolveResult result, LblStageAnalysis analysis)
    {
        var replay = CubeVerifier.Clone(source);
        var moves = RubikNotation.Parse(result.Moves, source.Size);
        int read = 0;
        foreach (var stage in result.Stages!)
        {
            while (read < stage.EndTurn)
            {
                var move = moves[read++]; replay.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            }
            var display = analysis.Frame.Reorient(replay);
            var faces = CubeStateCodec.CaptureFaces(display);
            int n = display.Size;
            if (analysis.CompletedStages >= 1 && n == 3)
            {
                Assert.All(new[] { 1, 3, 5, 7 }, index => Assert.Equal(faces["D"][4], faces["D"][index]));
                foreach (string side in new[] { "F", "R", "B", "L" }) Assert.Equal(faces[side][4], faces[side][7]);
            }
            if (analysis.CompletedStages >= 2)
            {
                Assert.Single(faces["D"].Distinct());
                foreach (string side in new[] { "F", "R", "B", "L" })
                    Assert.All(faces[side].TakeLast(n), color => Assert.Equal(faces[side][n * (n / 2) + n / 2], color));
            }
            if (analysis.CompletedStages >= 3)
            {
                Assert.Single(faces["D"].Distinct());
                foreach (string side in new[] { "F", "R", "B", "L" })
                    Assert.All(faces[side].Skip(n), color => Assert.Equal(faces[side][n * (n / 2) + n / 2], color));
            }
            if (analysis.CompletedStages >= 5) Assert.Single(faces["U"].Distinct());
        }
    }
}
