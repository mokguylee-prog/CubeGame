using CubeGame.Avalonia;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class PhysicalReferenceTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Play_reset_matches_white_up_orange_front_green_right_through_legal_cube_rotations(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        var faces = CubeStateCodec.CaptureFaces(cube);
        foreach (var (face, color) in new[] { ("U", 'W'), ("D", 'Y'), ("F", 'O'), ("R", 'G'), ("L", 'B'), ("B", 'R') })
            Assert.Equal(new string(color, size * size), faces[face]);

        var rotated = new CubeNxN(size);
        foreach (int layer in rotated.Layers) rotated.RotateLayer(LayerAxis.Y, layer, false);
        Assert.Equal(CubeStateCodec.Fingerprint(rotated), CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Legacy_saved_arrangements_rotate_to_the_new_frame_once_preserving_inputs_and_zoom(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        foreach (var m in RubikNotation.Parse("R U F2 L D B'", size)) cube.RotateLayer(m.Axis, m.Layer, m.Clockwise);
        for (int turn = 0; turn < 2; turn++)
        foreach (int layer in cube.Layers) cube.RotateLayer(LayerAxis.X, layer, true);
        var expected = CubeVerifier.Clone(cube);
        var input = new CubeColorInput();
        if (size == 3)
        {
            var piece = cube[1, -1, -1];
            input.ChangeColor(cube, piece, FaceDir.Front, piece.FaceColors[(int)FaceDir.Front]);
        }
        for (int turn = 0; turn < 2; turn++)
        foreach (int layer in expected.Layers) expected.RotateLayer(LayerAxis.X, layer, true);
        var renderer = new CubeRenderer();
        renderer.Rotate(0.4f, 0.8f); renderer.ZoomByWheel(3);
        string directory = Path.Combine(Path.GetTempPath(), "cube-reference-" + Guid.NewGuid());
        try
        {
            CubeStateStore.Save(cube, renderer, directory, input);
            string path = Path.Combine(directory, size == 3 ? "cube-state.json" : $"cube-state-{size}.json");
            var legacy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            legacy.Remove("ReferenceVersion");
            File.WriteAllText(path, legacy.ToJsonString());
            var loaded = new CubeNxN(size); var restored = new CubeColorInput();
            var view = new CubeRenderer();
            Assert.True(CubeStateStore.Load(loaded, view, directory, restored));
            Assert.Equal(CubeStateCodec.Fingerprint(expected), CubeStateCodec.Fingerprint(loaded));
            Assert.Equal(renderer.Zoom, view.Zoom);
            Assert.Equal(new CubeRenderer().CaptureView().Xz, view.CaptureView().Xz);
            Assert.Equal(input.Count, restored.Count);
            Assert.All(restored.Confirmed, s => Assert.Equal(s.Color, loaded[s.X, s.Y, s.Z].FaceColors[(int)s.Face]));
            CubeStateStore.Save(loaded, view, directory, restored);
            Assert.True(CubeStateStore.Load(loaded, view, directory, restored));
            Assert.Equal(CubeStateCodec.Fingerprint(expected), CubeStateCodec.Fingerprint(loaded));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(4)] [InlineData(5)]
    public async Task Larger_saved_cubes_align_their_canonical_centers_without_changing_piece_inventory(int size)
    {
        var cube = new CubeNxN(size);
        foreach (var move in RubikNotation.Parse("R U F2 L D B'", size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string[] Inventory() => cube.AllCubies.Select(c => string.Join(',', c.FaceColors
            .Where(color => color.A != 0).Select(color => color.ToUInt32()).Order())).Order().ToArray();
        var inventory = Inventory();
        Assert.True(CubeColorScheme.AlignForPlay(cube));
        Assert.Equal(inventory, Inventory());
        var expected = new CubeNxN(size); CubeColorScheme.ResetForPlay(expected);
        foreach (var center in cube.AllCubies.Where(c => c.FaceColors.Count(color => color.A != 0) == 1))
            Assert.Equal(expected[center.GX, center.GY, center.GZ].FaceColors, center.FaceColors);
        Assert.False(CubeColorScheme.AlignForPlay(cube));
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves, size)));

        cube.RotateLayer(LayerAxis.X, cube.Layers[1], true);
        string mixed = CubeStateCodec.Fingerprint(cube);
        Assert.False(CubeColorScheme.AlignForPlay(cube));
        Assert.Equal(mixed, CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData("F", 0f, 0f, 1, 0, -1)]
    [InlineData("B", 0f, MathF.PI, -1, 0, 1)]
    [InlineData("R", 0f, MathF.PI / 2, 1, 0, 1)]
    [InlineData("L", 0f, -MathF.PI / 2, -1, 0, -1)]
    [InlineData("U", -MathF.PI / 2, 0f, 1, 1, 0)]
    [InlineData("D", MathF.PI / 2, 0f, 1, -1, 0)]
    public void Every_unprimed_face_turn_is_visibly_clockwise_when_looking_directly_at_that_face(
        string token, float pitch, float yaw, int x, int y, int z)
    {
        var cube = new CubeNxN();
        CubeColorScheme.ResetForPlay(cube);
        var cubie = cube[x, y, z];
        var before = cubie.WorldPos;
        var move = Assert.Single(RubikNotation.Parse(token));
        cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var camera = new Camera();
        var start = camera.Project(before.RotateX(pitch).RotateY(yaw), 1000, 1000).screen;
        var end = camera.Project(cubie.WorldPos.RotateX(pitch).RotateY(yaw), 1000, 1000).screen;
        Assert.True(start.X > 0 && Math.Abs(start.Y) < 0.001f);
        Assert.True(end.Y > 0 && Math.Abs(end.X) < 0.001f);

        var animation = new LayerTurnAnimation(move.Axis, move.Layer, move.Clockwise);
        animation.Advance(1);
        var animated = move.Axis switch
        {
            LayerAxis.X => before.RotateX(animation.Angle),
            LayerAxis.Y => before.RotateY(animation.Angle),
            _ => before.RotateZ(animation.Angle),
        };
        Assert.True((animated - cubie.WorldPos).Length < 0.001f);
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Lbl_solution_replays_correctly_from_the_physical_reference(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        foreach (var move in RubikNotation.Parse("R U F2 L D B' R2 U'", size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string before = CubeStateCodec.Fingerprint(cube);
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves, size)));
    }

    [Fact, Trait("Category", "LocalModel")]
    public async Task Neural_solution_replays_correctly_from_the_physical_reference()
    {
        var cube = new CubeNxN();
        CubeColorScheme.ResetForPlay(cube);
        foreach (var move in RubikNotation.Parse("R U F2 L D B' R2 U'")) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string before = CubeStateCodec.Fingerprint(cube);
        var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
    }
}
