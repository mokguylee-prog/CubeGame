using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class CubeColorInputTests
{
    private static CubeNxN Fresh()
    {
        var cube = new CubeNxN();
        CubeColorScheme.ResetForPlay(cube);
        return cube;
    }

    private static IEnumerable<CubeColorInput.Sticker> Stickers(CubeNxN cube) => cube.AllCubies
        .Where(c => c.FaceColors.Count(color => color.A != 0) > 1)
        .SelectMany(c => Enum.GetValues<FaceDir>().Where(f => c.FaceColors[(int)f].A != 0)
            .Select(f => new CubeColorInput.Sticker(c.GX, c.GY, c.GZ, f, c.FaceColors[(int)f])));

    private static void CheckConfirmed(CubeNxN cube, CubeColorInput input) => Assert.All(input.Confirmed,
        s => Assert.Equal(s.Color, cube[s.X, s.Y, s.Z].FaceColors[(int)s.Face]));

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public async Task User_five_faces_are_reconstructed_by_clicks_in_any_order_and_infer_the_unique_bottom(int order)
    {
        // Regression input only: no physical-face profile is present in production code.
        var physical = CubeStateCodec.DecodeFaces(new Dictionary<string, string>
        {
            ["U"] = "RWRWYWBYG", ["F"] = "RGWBRYBRO", ["R"] = "OBWBGBGGR",
            ["B"] = "GOGROGBWO", ["L"] = "YGWRBOYYO", ["D"] = "WYYOWOBRY",
        });
        var cube = Fresh();
        // These earlier measurements were supplied in the yellow-up/red-front frame.
        for (int turn = 0; turn < 2; turn++)
        foreach (int layer in cube.Layers) cube.RotateLayer(LayerAxis.X, layer, true);
        var input = new CubeColorInput();
        var stickers = Stickers(physical).Where(s => s.Face != FaceDir.Down).ToArray();
        if (order == 1) Array.Reverse(stickers);
        if (order == 2) new Random(1275).Shuffle(stickers);
        foreach (var s in stickers)
        {
            input.ChangeColor(cube, cube[s.X, s.Y, s.Z], s.Face, s.Color);
            CheckConfirmed(cube, input);
        }
        Assert.Equal(40, input.Count);
        Assert.Equal(CubeStateCodec.Fingerprint(physical), CubeStateCodec.Fingerprint(cube));
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
    }

    [Theory]
    [InlineData(81)] [InlineData(102)] [InlineData(999)]
    public async Task Arbitrary_scrambled_targets_with_middle_turns_reconstruct_without_special_color_rules(int seed)
    {
        var target = Fresh();
        foreach (var m in ScrambleSettings.CreateMoves(30, new Random(seed), 3)) target.RotateLayer(m.Axis, m.Layer, m.Clockwise);
        // Start in the target's center frame, but with another arrangement.
        var cube = CubeVerifier.Clone(target);
        foreach (var m in RubikNotation.Parse("R U F2 L' D B")) cube.RotateLayer(m.Axis, m.Layer, m.Clockwise);
        var input = new CubeColorInput();
        var stickers = Stickers(target).ToArray();
        new Random(seed + 1).Shuffle(stickers);
        foreach (var s in stickers)
        {
            input.ChangeColor(cube, cube[s.X, s.Y, s.Z], s.Face, s.Color);
            CheckConfirmed(cube, input);
        }
        Assert.Equal(CubeStateCodec.Fingerprint(target), CubeStateCodec.Fingerprint(cube));
        var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
    }

    [Fact]
    public async Task Every_single_color_choice_is_reachable_and_has_no_implicit_companion_target()
    {
        foreach (var p in new[] { (1, -1, -1, FaceDir.Front), (0, 1, -1, FaceDir.Up) })
        foreach (var color in CubeColorScheme.Choices)
        {
            var cube = Fresh();
            var centers = cube.AllCubies.Where(CubieColorEditor.IsCenter).Select(c => c.FaceColors.ToArray()).ToArray();
            var input = new CubeColorInput();
            var before = CubeStateCodec.Fingerprint(cube);
            var edit = input.ChangeColor(cube, cube[p.Item1, p.Item2, p.Item3], p.Item4, color.Color);
            Assert.Equal(color.Color, cube[p.Item1, p.Item2, p.Item3].FaceColors[(int)p.Item4]);
            Assert.Equal(before != CubeStateCodec.Fingerprint(cube), edit.Changed);
            Assert.Equal(centers.SelectMany(c => c), cube.AllCubies.Where(CubieColorEditor.IsCenter).SelectMany(c => c.FaceColors));
            Assert.Equal(1, input.Count);
            var result = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
            Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
        }
    }

    [Fact]
    public void Confirming_the_existing_color_preserves_arbitrary_legal_states_including_middle_slice_frames()
    {
        for (int seed = 0; seed < 30; seed++)
        {
            var cube = Fresh();
            foreach (var m in ScrambleSettings.CreateMoves(30, new Random(seed + 147), 3))
                cube.RotateLayer(m.Axis, m.Layer, m.Clockwise);
            var s = Stickers(cube).ElementAt(seed % 48);
            string before = CubeStateCodec.Fingerprint(cube);
            var input = new CubeColorInput();
            Assert.False(input.ChangeColor(cube, cube[s.X, s.Y, s.Z], s.Face, s.Color).Changed);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
            Assert.Equal(1, input.Count);
        }
    }

    [Fact]
    public void Confirming_an_automatic_color_keeps_it_on_later_edits_and_release_keeps_the_cube_unchanged()
    {
        var cube = Fresh(); var input = new CubeColorInput();
        var piece = cube[1, -1, -1];
        var old = piece.FaceColors[(int)FaceDir.Front];
        Assert.False(input.ChangeColor(cube, piece, FaceDir.Front, old).Changed);
        input.ChangeColor(cube, cube[-1, 1, 1], FaceDir.Back, Colors.White);
        Assert.Equal(old, piece.FaceColors[(int)FaceDir.Front]);
        var before = CubeStateCodec.Fingerprint(cube);
        input.Release(piece, FaceDir.Front);
        Assert.False(input.IsConfirmed(piece, FaceDir.Front));
        input.Clear();
        Assert.Equal(0, input.Count);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData("flip")] [InlineData("twist")] [InlineData("mirror")]
    [InlineData("odd_edges")] [InlineData("duplicate")]
    public void Impossible_inventory_orientation_handedness_and_parity_are_rejected_atomically(string kind)
    {
        var impossible = Fresh();
        var edge = impossible[0, 1, -1]; var corner = impossible[1, 1, -1];
        if (kind == "flip")
            (edge.FaceColors[2], edge.FaceColors[4]) = (edge.FaceColors[4], edge.FaceColors[2]);
        if (kind == "twist")
            (corner.FaceColors[2], corner.FaceColors[4], corner.FaceColors[0]) =
                (corner.FaceColors[4], corner.FaceColors[0], corner.FaceColors[2]);
        if (kind == "mirror")
            (corner.FaceColors[4], corner.FaceColors[0]) = (corner.FaceColors[0], corner.FaceColors[4]);
        if (kind == "odd_edges")
            (edge.FaceColors[4], impossible[0, 1, 1].FaceColors[5]) =
                (impossible[0, 1, 1].FaceColors[5], edge.FaceColors[4]);
        if (kind == "duplicate") edge.FaceColors[4] = edge.FaceColors[2];
        var cube = Fresh(); var input = new CubeColorInput(); bool rejected = false;
        foreach (var s in Stickers(impossible))
        {
            string before = CubeStateCodec.Fingerprint(cube);
            var known = input.Confirmed.ToArray();
            try { input.ChangeColor(cube, cube[s.X, s.Y, s.Z], s.Face, s.Color); }
            catch (InvalidOperationException)
            {
                Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
                Assert.Equal(known, input.Confirmed);
                rejected = true; break;
            }
        }
        Assert.True(rejected);
    }

    [Fact]
    public void Correcting_a_previously_entered_sticker_replaces_its_constraint()
    {
        var cube = Fresh(); var input = new CubeColorInput();
        input.ChangeColor(cube, cube[1, -1, -1], FaceDir.Front, Colors.White);
        var red = CubeColorScheme.Choices.Single(c => c.Code == 'R').Color;
        input.ChangeColor(cube, cube[1, -1, -1], FaceDir.Front, red);
        Assert.Equal(1, input.Count);
        Assert.Equal(red, cube[1, -1, -1].FaceColors[(int)FaceDir.Front]);
    }

    [Fact]
    public void Invalid_center_hidden_face_stale_piece_and_unknown_color_inputs_are_atomic()
    {
        var cube = Fresh(); var input = new CubeColorInput();
        string before = CubeStateCodec.Fingerprint(cube);
        Assert.Throws<InvalidOperationException>(() => input.ChangeColor(cube, cube[0, 1, 0], FaceDir.Up, Colors.White));
        Assert.Throws<ArgumentException>(() => input.ChangeColor(cube, cube[1, 1, -1], FaceDir.Down, Colors.White));
        Assert.Throws<ArgumentException>(() => input.ChangeColor(cube, new Cubie(1, 1, -1), FaceDir.Up, Colors.White));
        Assert.Throws<ArgumentException>(() => input.ChangeColor(cube, cube[1, 1, -1], FaceDir.Up, Colors.Purple));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.Equal(0, input.Count);
    }

    [Fact]
    public void Confirmed_inputs_follow_outer_middle_and_inverse_turns_and_survive_restart()
    {
        var cube = Fresh(); var input = new CubeColorInput();
        input.ChangeColor(cube, cube[1, -1, -1], FaceDir.Front, Colors.White);
        input.ChangeColor(cube, cube[0, 1, -1], FaceDir.Up, cube[0, 1, -1].FaceColors[(int)FaceDir.Up]);
        var original = input.Confirmed.ToArray();
        foreach (var m in RubikNotation.Parse("R U M F F' M' U' R'"))
        {
            cube.RotateLayer(m.Axis, m.Layer, m.Clockwise);
            input.RotateLayer(m.Axis, m.Layer, m.Clockwise);
            CheckConfirmed(cube, input);
        }
        Assert.Equal(original, input.Confirmed);
        string directory = Path.Combine(Path.GetTempPath(), "cube-input-" + Guid.NewGuid());
        try
        {
            CubeStateStore.Save(cube, new CubeRenderer(), directory, input);
            var loaded = Fresh(); var restored = new CubeColorInput();
            Assert.True(CubeStateStore.Load(loaded, new CubeRenderer(), directory, restored));
            Assert.Equal(CubeStateCodec.Fingerprint(cube), CubeStateCodec.Fingerprint(loaded));
            Assert.Equal(input.Confirmed, restored.Confirmed);
            CheckConfirmed(loaded, restored);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
