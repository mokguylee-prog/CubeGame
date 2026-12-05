using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class CfopSolverTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Cfop_solves_current_facelets_without_history_and_checks_all_four_phases(int size)
    {
        for (int seed = 0; seed < (size == 3 ? 120 : 20); seed++)
        {
            var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
            foreach (var move in ScrambleSettings.CreateMoves(20 + seed % 41, new Random(2300 + seed), size))
                cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            string before = CubeStateCodec.Fingerprint(cube);
            var result = await new CfopCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
            Assert.Contains("CFOP", result.Model);
            Assert.Equal(4, result.Stages!.Count(stage => stage.Name.StartsWith("CFOP")));
            AssertStages(cube, result);
        }
    }

    [Theory]
    [InlineData(4, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2")]
    [InlineData(4, "R")]
    [InlineData(5, "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2")]
    public async Task Cfop_handles_reduction_parity(int size, string notation)
    {
        var cube = new CubeNxN(size);
        foreach (var move in RubikNotation.Parse(notation, size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var result = await new CfopCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Contains(result.Stages!, stage => stage.Name.Contains("패리티"));
        AssertStages(cube, result);
    }

    [Fact]
    public async Task Cancellation_keeps_the_original_cube()
    {
        var cube = SolverTests.Scrambled("R U F2 M D' L");
        string before = CubeStateCodec.Fingerprint(cube);
        using var source = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CfopCubeSolver().SolveAsync(cube, _ =>
        { source.Cancel(); return Task.CompletedTask; }, source.Token));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public async Task An_impossible_edge_flip_is_rejected_without_changing_the_input()
    {
        var faces = CubeStateCodec.CaptureFaces(new CubeNxN());
        char up = faces["U"][7], front = faces["F"][1];
        faces["U"] = faces["U"][..7] + front + faces["U"][8..];
        faces["F"] = faces["F"][..1] + up + faces["F"][2..];
        var cube = CubeStateCodec.DecodeFaces(faces);
        string before = CubeStateCodec.Fingerprint(cube);
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => new CfopCubeSolver().SolveAsync(cube,
            _ => Task.CompletedTask, CancellationToken.None));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    private static void AssertStages(CubeNxN cube, LocalSolveResult result)
    {
        var replay = CubeVerifier.Clone(cube);
        var moves = RubikNotation.Parse(result.Moves, cube.Size);
        Assert.True(CubeVerifier.VerifySolution(cube, moves));
        Assert.Equal(moves.Count, result.Stages![^1].EndTurn);
        int read = 0, phase = 0;
        foreach (var stage in result.Stages)
        {
            while (read < stage.EndTurn)
            {
                var move = moves[read++]; replay.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            }
            if (!stage.Name.StartsWith("CFOP")) continue;
            phase++;
            var faces = CubeStateCodec.CaptureFaces(replay).ToDictionary(pair => pair.Key, pair => string.Concat(
                new[] { 0, cube.Size / 2, cube.Size - 1 }.SelectMany(r => new[] { 0, cube.Size / 2, cube.Size - 1 }
                    .Select(c => pair.Value[r * cube.Size + c]))));
            Assert.Equal('W', faces["D"][4]); Assert.Equal('G', faces["F"][4]);
            Assert.All(new[] { 1, 3, 5, 7 }, i => Assert.Equal('W', faces["D"][i]));
            if (phase >= 2)
            {
                Assert.All(faces["D"], color => Assert.Equal('W', color));
                Assert.All(new[] { "F", "R", "B", "L" }, face =>
                    Assert.All(Enumerable.Range(3, 6), i => Assert.Equal(faces[face][4], faces[face][i])));
            }
            if (phase >= 3) Assert.All(faces["U"], color => Assert.Equal('Y', color));
            if (phase == 4) Assert.True(CubeVerifier.IsSolved(replay));
        }
        Assert.Equal(4, phase);
    }
}
