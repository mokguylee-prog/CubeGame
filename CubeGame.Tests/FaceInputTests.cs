using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class FaceInputTests
{
    private static Dictionary<string, string> PhysicalFaces() => new()
    {
        ["U"] = "RWRWYWBYG", ["F"] = "RGWBRYBRO", ["R"] = "OBWBGBGGR",
        ["B"] = "GOGROGBWO", ["L"] = "YGWRBOYYO", ["D"] = "WYYOWOBRY",
    };

    [Fact]
    public void Supplied_physical_faces_decode_exactly_without_recoloring_any_sticker()
    {
        var input = PhysicalFaces();
        var cube = CubeStateCodec.DecodeFaces(input);
        Assert.Equal(input.OrderBy(p => p.Key), CubeStateCodec.CaptureFaces(cube).OrderBy(p => p.Key));
        // U front row is the last row; D front row is the first row.
        Assert.Equal("BYG", CubeStateCodec.CaptureFaces(cube)["U"][6..]);
        Assert.Equal("WYY", CubeStateCodec.CaptureFaces(cube)["D"][..3]);
        Assert.Equal(CubeColorScheme.Choices[2].Color, cube[1, 1, -1].FaceColors[(int)FaceDir.Up]);
        Assert.Equal(CubeColorScheme.Choices[0].Color, cube[1, 1, -1].FaceColors[(int)FaceDir.Front]);
        Assert.Equal(CubeColorScheme.Choices[5].Color, cube[1, 1, -1].FaceColors[(int)FaceDir.Right]);
    }

    [Fact]
    public async Task Independent_lbl_solver_solves_the_literal_physical_input_without_changing_it()
    {
        var input = PhysicalFaces();
        var cube = CubeStateCodec.DecodeFaces(input);
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
        Assert.Equal(input.OrderBy(p => p.Key), CubeStateCodec.CaptureFaces(cube).OrderBy(p => p.Key));
    }

    [Fact, Trait("Category", "LocalModel")]
    public async Task Neural_solver_solves_the_same_literal_physical_input_without_move_history()
    {
        var input = PhysicalFaces();
        var cube = CubeStateCodec.DecodeFaces(input);
        var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
        Assert.Equal(input.OrderBy(p => p.Key), CubeStateCodec.CaptureFaces(cube).OrderBy(p => p.Key));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Capture_decode_roundtrip_preserves_every_facelet_including_inner_layer_moves(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        foreach (var move in ScrambleSettings.CreateMoves(20, new Random(985 + size), size))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var decoded = CubeStateCodec.DecodeFaces(CubeStateCodec.CaptureFaces(cube), size);
        Assert.Equal(CubeStateCodec.Fingerprint(cube), CubeStateCodec.Fingerprint(decoded));
    }

    [Fact]
    public void Missing_faces_unknown_colors_and_wrong_color_counts_are_rejected()
    {
        var input = PhysicalFaces();
        input.Remove("B");
        Assert.Throws<ArgumentException>(() => CubeStateCodec.DecodeFaces(input));
        input = PhysicalFaces(); input["F"] = "?" + input["F"][1..];
        Assert.Throws<ArgumentException>(() => CubeStateCodec.DecodeFaces(input));
        input = PhysicalFaces(); input["F"] = "W" + input["F"][1..];
        Assert.Throws<ArgumentException>(() => CubeStateCodec.DecodeFaces(input));
    }

    [Fact]
    public async Task Impossible_edge_flip_is_retained_literally_and_rejected_by_the_solver()
    {
        var solved = new CubeNxN();
        CubeColorScheme.ResetForPlay(solved);
        var faces = CubeStateCodec.CaptureFaces(solved);
        char[] up = faces["U"].ToCharArray(), front = faces["F"].ToCharArray();
        (up[7], front[1]) = (front[1], up[7]);
        faces["U"] = new string(up); faces["F"] = new string(front);
        var cube = CubeStateCodec.DecodeFaces(faces);
        Assert.Equal(faces.OrderBy(p => p.Key), CubeStateCodec.CaptureFaces(cube).OrderBy(p => p.Key));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None));
    }
}
