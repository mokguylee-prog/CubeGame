using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class NxNTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Every_layer_has_four_turn_and_inverse_identity_and_roundtrip_notation(int size)
    {
        var cube = new CubeNxN(size);
        string solved = CubeStateCodec.Fingerprint(cube);
        Assert.Equal(size * size * size, cube.AllCubies.Count());
        Assert.All(CubeStateCodec.CaptureFaces(cube).Values, face => Assert.Equal(size * size, face.Length));
        foreach (var axis in Enum.GetValues<LayerAxis>())
        foreach (int layer in cube.Layers)
        {
            var move = new RubikNotation.Move(axis, layer, true);
            string notation = RubikNotation.ToNotation(move, size);
            Assert.Equal(move, Assert.Single(RubikNotation.Parse(notation, size)));
            for (int i = 0; i < 4; i++) cube.RotateLayer(axis, layer, true);
            Assert.Equal(solved, CubeStateCodec.Fingerprint(cube));
            cube.RotateLayer(axis, layer, true);
            cube.RotateLayer(axis, layer, false);
            Assert.Equal(solved, CubeStateCodec.Fingerprint(cube));
        }
        Assert.True(CubeVerifier.IsSolved(cube));
    }

    [Theory]
    [InlineData(4, 1)] [InlineData(5, 1)]
    public void Inner_slice_prefix_is_independent_of_the_half_turn_suffix(int size, int expectedLayer)
    {
        var inner = Assert.Single(RubikNotation.Parse("2R", size));
        Assert.Equal(expectedLayer, inner.Layer);
        Assert.Equal(2, RubikNotation.Parse("2R2", size).Count);
        Assert.Equal(new CubeNxN(size).Radius, Assert.Single(RubikNotation.Parse("R", size)).Layer);
        Assert.False(RubikNotation.TryParse("6R", out _, out _, size));
        if (size == 4)
        {
            Assert.False(RubikNotation.TryParse("M", out _, out _, size));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CubeNxN(4).RotateLayer(LayerAxis.X, 0, true));
        }
    }

    [Fact]
    public void Sizes_are_saved_separately_and_old_three_by_three_saves_still_load()
    {
        string directory = Path.Combine(Path.GetTempPath(), "cubegame-nxn-save-" + Guid.NewGuid());
        try
        {
            var fingerprints = new Dictionary<int, string>();
            foreach (int size in new[] { 3, 4, 5 })
            {
                var cube = new CubeNxN(size);
                foreach (var move in ScrambleSettings.CreateMoves(12, new Random(size), size))
                    cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                fingerprints[size] = CubeStateCodec.Fingerprint(cube);
                var renderer = new CubeRenderer();
                renderer.ZoomByWheel(size);
                CubeStateStore.Save(cube, renderer, directory);
            }
            var legacyPath = Path.Combine(directory, "cube-state.json");
            var legacy = JsonNode.Parse(File.ReadAllText(legacyPath))!.AsObject();
            legacy.Remove("Size");
            legacy["View"]!.AsObject().Remove("Zoom");
            legacy["Version"] = 1;
            File.WriteAllText(legacyPath, legacy.ToJsonString());
            foreach (int size in new[] { 3, 4, 5 })
            {
                var restored = new CubeNxN(size);
                var renderer = new CubeRenderer();
                Assert.True(CubeStateStore.Load(restored, renderer, directory));
                Assert.Equal(fingerprints[size], CubeStateCodec.Fingerprint(restored));
                Assert.Equal(size == 3 ? 1f : (float)Math.Pow(1.12, size), renderer.Zoom, precision: 5);
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(4)] [InlineData(5)]
    public void Two_scrambles_accumulate_forty_inner_and_outer_turns_and_history_restores_them(int size)
    {
        var cube = new CubeNxN(size);
        var solver = new SolveController { UseHistoryMode = true };
        solver.SetCubeSize(size);
        string before = CubeStateCodec.Fingerprint(cube);
        var random = new Random(40 + size);
        for (int batch = 0; batch < 2; batch++)
        {
            solver.Reset(clearHistory: false);
            foreach (var move in ScrambleSettings.CreateMoves(20, random, size))
            {
                cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
            }
        }
        string scrambled = CubeStateCodec.Fingerprint(cube);
        solver.PreviewHistory();
        Assert.Equal(40, solver.HistoryCount);
        Assert.Equal(40, RubikNotation.Parse(solver.SolutionNotation, size).Count);
        Assert.Equal(scrambled, CubeStateCodec.Fingerprint(cube));
        solver.RequestSolve("", cube);
        while (solver.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.CommitHistoryUndo(axis, layer, clockwise);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        solver.NotifyComplete(cube);
        Assert.Equal(0, solver.HistoryCount);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }
}

[Trait("Category", "LocalModel")]
public class NxNLocalModelTests
{
    [Theory]
    [InlineData(4, 1)] [InlineData(4, 2)] [InlineData(4, 43)] [InlineData(4, 68)]
    [InlineData(5, 1)] [InlineData(5, 2)] [InlineData(5, 58)] [InlineData(5, 70)]
    public async Task Real_reduction_and_neural_finish_solve_Csharp_states_without_history(int size, int seed)
    {
        var cube = new CubeNxN(size);
        foreach (var move in ScrambleSettings.CreateMoves(40, new Random(seed), size))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string before = CubeStateCodec.Fingerprint(cube);
        var stages = new List<string>();
        var result = await new LocalCubeSolver().SolveAsync(cube, progress =>
        {
            stages.Add(progress.Stage);
            return Task.CompletedTask;
        }, CancellationToken.None);
        Assert.Contains("축소법", result.Model);
        Assert.True(RubikNotation.TryParse(result.Moves, out var solution, out string error, size), error);
        Assert.True(CubeVerifier.VerifySolution(cube, solution), $"{size}x{size}, seed {seed}");
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.Contains("centers", stages);
        Assert.Contains("edges", stages);
        Assert.NotNull(result.Stages);
        Assert.Equal(solution.Count, result.Stages![^1].EndTurn);
    }

    [Theory]
    [InlineData(4, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2", "패리티")]
    [InlineData(4, "2R2 U2 2R2 U2 2U2 2R2 U2 2U2", null)]
    [InlineData(4, "R", "PLL")]
    [InlineData(5, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2", "패리티")]
    public async Task Parity_positions_are_reduced_and_verified_in_the_original_size(int size, string scramble, string? expectedPhase)
    {
        var cube = new CubeNxN(size);
        foreach (var move in RubikNotation.Parse(scramble, size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves, size)));
        if (expectedPhase is not null) Assert.Contains(result.Stages!, stage => stage.Name.Contains(expectedPhase));
    }

    [Fact]
    public async Task Csharp_and_python_agree_on_every_outer_and_inner_layer()
    {
        var cases = new List<object>();
        foreach (int size in new[] { 3, 4, 5 })
        {
            var cube = new CubeNxN(size);
            foreach (var axis in Enum.GetValues<LayerAxis>())
            foreach (int layer in cube.Layers)
            foreach (bool cw in new[] { true, false })
            {
                var one = new CubeNxN(size);
                one.RotateLayer(axis, layer, cw);
                cases.Add(new { size, moves = RubikNotation.ToNotation(new(axis, layer, cw), size), faces = CubeStateCodec.CaptureFaces(one) });
            }
            for (int seed = 0; seed < 15; seed++)
            {
                var mixed = new CubeNxN(size);
                var moves = ScrambleSettings.CreateMoves(60, new Random(seed), size);
                foreach (var move in moves) mixed.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                cases.Add(new { size, moves = RubikNotation.ToNotationString(moves, size), faces = CubeStateCodec.CaptureFaces(mixed) });
            }
        }
        string root = FindRoot();
        var start = new ProcessStartInfo(Path.Combine(root, ".ai-venv/bin/python"))
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("import json,sys;sys.path.insert(0,sys.argv[1]);from nxn_cube import Cube\nfor item in json.load(sys.stdin):\n c=Cube(item['size']);c.apply(item['moves']);assert c.faces()==item['faces'],item\nprint('all coordinate mappings verified')");
        start.ArgumentList.Add(Path.Combine(root, "ai"));
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var stdout = process.StandardOutput.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(cases));
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await stderr);
        Assert.Contains("verified", await stdout);
    }

    [Fact]
    public async Task Five_by_five_preparation_and_stopped_processing_preserve_remaining_phases()
    {
        var cube = new CubeNxN(5);
        foreach (var move in ScrambleSettings.CreateMoves(30, new Random(55), 5))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string initial = CubeStateCodec.Fingerprint(cube);
        var solver = new SolveController(new LocalCubeSolver(), action => { action(); return Task.CompletedTask; });
        solver.RequestSolve("", cube);
        await solver.PreparationTask;
        Assert.Equal(5, solver.CubeSize);
        Assert.Equal(PipelineStep.Ready, solver.Step);
        Assert.False(solver.HasPending);
        Assert.Equal(initial, CubeStateCodec.Fingerprint(cube));
        Assert.True(solver.ProcessSolution(cube));
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
        solver.StopSolving();
        cube.RotateLayer(axis, layer, cw);
        solver.RecordMove(axis, layer, cw, fromSolver: true);
        solver.NotifyPlaybackTurnCommitted(cube);
        Assert.True(solver.ProcessSolution(cube));
        while (solver.TryDequeueNext(out axis, out layer, out cw))
        {
            cube.RotateLayer(axis, layer, cw);
            solver.RecordMove(axis, layer, cw, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        solver.NotifyComplete(cube);
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.Equal(PipelineStep.Done, solver.Step);
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ai", "nxn_cube.py"))) return directory.FullName;
        throw new InvalidOperationException("CubeGame root not found");
    }
}
