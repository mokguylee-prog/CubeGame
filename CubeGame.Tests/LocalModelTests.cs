using System.Diagnostics;
using System.Text.Json;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

[Trait("Category", "LocalModel")]
public class LocalModelTests
{
    [Fact]
    public async Task Facelet_coordinates_agree_with_AlphaCube_for_every_face_and_random_scrambles()
    {
        var cases = new List<object>();
        foreach (char face in "UDLRFB")
        foreach (string suffix in new[] { "", "'", "2" }) Add(face + suffix);
        var random = new Random(4816);
        for (int sample = 0; sample < 20; sample++)
            Add(string.Join(' ', Enumerable.Range(0, 25).Select(_ => "UDLRFB"[random.Next(6)] + new[] { "", "'", "2" }[random.Next(3)])));

        string root = FindRoot();
        var start = new ProcessStartInfo(Path.Combine(root, ".ai-venv/bin/python"))
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("import json,sys,numpy as np;sys.path.insert(0,sys.argv[1]);from solve_cube import to_stickers;from alphacube.env import Cube3\nfor item in json.load(sys.stdin):\n e=Cube3(allow_wide=False);e.apply_scramble(item['moves']);assert np.array_equal(e.state,to_stickers(item['faces'])),item['moves']\nprint('coordinate mapping verified')");
        start.ArgumentList.Add(Path.Combine(root, "ai"));
        using var process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(cases));
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await error);
        Assert.Contains("verified", await output);
        void Add(string notation) => cases.Add(new { moves = notation, faces = CubeStateCodec.CaptureFaces(SolverTests.Scrambled(notation)) });
    }

    [Theory]
    [InlineData("R U F2")]
    [InlineData("R U R' U' F2 D L2 B U2 F' R2 D' L B2 U F R' D2 B L'")]
    [InlineData("M E S R U F2 M' E'")]
    public async Task Downloaded_neural_model_solves_live_state_without_any_history(string scramble)
    {
        var cube = SolverTests.Scrambled(scramble);
        string before = CubeStateCodec.Fingerprint(cube);
        var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)), result.Moves);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.Equal("AlphaCube small", result.Model);
    }

    [Fact]
    public async Task Random_button_style_twenty_turn_scrambles_solve_with_middle_layers()
    {
        foreach (int seed in new[] { 43, 58, 68 })
        {
            var random = new Random(seed);
            var cube = new Cube3x3();
            for (int move = 0; move < 20; move++)
                cube.RotateLayer(random.Next(2) == 0 ? LayerAxis.X : LayerAxis.Y, random.Next(3) - 1, random.Next(2) == 0);
            var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)), $"seed {seed}: {result.Moves}");
        }
    }

    [Fact]
    public async Task Real_local_model_waits_for_explicit_processing_and_then_solves()
    {
        var cube = SolverTests.Scrambled("R U F2");
        string before = CubeStateCodec.Fingerprint(cube);
        var controller = new SolveController(new LocalCubeSolver(), action => { action(); return Task.CompletedTask; });
        controller.RequestSolve("", cube);
        await controller.PreparationTask;
        Assert.Equal(PipelineStep.Ready, controller.Step);
        Assert.True(controller.CanProcess);
        Assert.False(controller.HasPending);
        Assert.False(controller.TryDequeueNext(out _, out _, out _));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.True(controller.ProcessSolution(cube));
        while (controller.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            controller.RecordMove(axis, layer, clockwise, fromSolver: true);
            controller.NotifyPlaybackTurnCommitted(cube);
        }
        controller.NotifyComplete(cube);
        Assert.True(CubeVerifier.IsSolved(cube));
        Assert.False(controller.CanProcess);
    }

    [Fact]
    public async Task Cancellation_stops_the_actual_worker()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LocalCubeSolver().SolveAsync(
            SolverTests.Scrambled("R U F2"), _ => Task.CompletedTask, cancel.Token));
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ai", "solve_cube.py"))) return directory.FullName;
        throw new InvalidOperationException("CubeGame root not found");
    }
}
