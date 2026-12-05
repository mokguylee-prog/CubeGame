using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class CubieColorEditorTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Every_corner_and_edge_color_choice_preserves_piece_orbits_and_all_centers(int size)
    {
        var original = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(original);
        foreach (var move in ScrambleSettings.CreateMoves(30, new Random(340 + size), size))
            original.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var before = original.AllCubies.ToDictionary(c => (c.GX, c.GY, c.GZ), c => (Color[])c.FaceColors.Clone());
        var inventory = Inventory(original);
        foreach (var position in before.Keys)
        {
            int stickers = before[position].Count(color => color.A != 0);
            if (stickers < 2) continue;
            foreach (var face in Enum.GetValues<FaceDir>().Where(face => before[position][(int)face].A != 0))
            foreach (var choice in CubeColorScheme.Choices.Where(choice => choice.Color != before[position][(int)face]))
            {
                var cube = CubeVerifier.Clone(original);
                var piece = cube[position.GX, position.GY, position.GZ];
                var result = CubieColorEditor.ChangeColor(cube, piece, face, choice.Color);
                Assert.True(result.Changed);
                Assert.Equal(choice.Color, cube[position.GX, position.GY, position.GZ].FaceColors[(int)face]);
                var changed = cube.AllCubies.Where(c => !c.FaceColors.SequenceEqual(before[(c.GX, c.GY, c.GZ)])).ToArray();
                Assert.InRange(changed.Length, 2, stickers == 3 ? 6 : 3);
                Assert.Equal(changed.Length, result.ChangedPieces);
                Assert.All(changed, c => Assert.Equal(stickers, c.FaceColors.Count(color => color.A != 0)));
                Assert.All(changed, c => Assert.Equal(Orbit(position, cube.Radius), Orbit((c.GX, c.GY, c.GZ), cube.Radius)));
                Assert.Equal(inventory, Inventory(cube));
                Assert.All(cube.AllCubies.Where(c => c.FaceColors.Count(color => color.A != 0) == 1),
                    c => Assert.Equal(before[(c.GX, c.GY, c.GZ)], c.FaceColors));
            }
        }
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Center_colors_are_locked_and_rejected_edits_do_not_change_any_stickers(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        string before = CubeStateCodec.Fingerprint(cube);
        foreach (var center in cube.AllCubies.Where(CubieColorEditor.IsCenter))
        {
            var face = Enum.GetValues<FaceDir>().Single(face => center.FaceColors[(int)face].A != 0);
            Assert.Throws<InvalidOperationException>(() => CubieColorEditor.ChangeColor(cube, center, face, Colors.White));
        }
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public void Same_color_is_a_no_op_and_unknown_colors_are_rejected()
    {
        var cube = new CubeNxN();
        CubeColorScheme.ResetForPlay(cube);
        var edge = cube[0, 1, -1];
        string before = CubeStateCodec.Fingerprint(cube);
        Assert.False(CubieColorEditor.ChangeColor(cube, edge, FaceDir.Front, edge.FaceColors[(int)FaceDir.Front]).Changed);
        Assert.Throws<ArgumentException>(() => CubieColorEditor.ChangeColor(cube, edge, FaceDir.Front, Colors.Purple));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Edited_cube_is_solved_by_the_independent_lbl_solver_without_edit_history(int size)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        int r = cube.Radius;
        CubieColorEditor.ChangeColor(cube, cube[r, r, -r], FaceDir.Front, CubeColorScheme.Choices[3].Color);
        int middle = size == 4 ? 1 : 0;
        CubieColorEditor.ChangeColor(cube, cube[middle, r, -r], FaceDir.Front, CubeColorScheme.Choices[0].Color);
        var solution = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(solution.Moves, size)));
    }

    [Fact]
    public void Edited_state_roundtrips_through_saved_state()
    {
        string directory = Path.Combine(Path.GetTempPath(), "cubegame-local-color-" + Guid.NewGuid());
        try
        {
            var cube = new CubeNxN();
            CubeColorScheme.ResetForPlay(cube);
            CubieColorEditor.ChangeColor(cube, cube[0, 1, -1], FaceDir.Front, Colors.White);
            CubeStateStore.Save(cube, new CubeRenderer(), directory);
            var loaded = new CubeNxN();
            Assert.True(CubeStateStore.Load(loaded, new CubeRenderer(), directory));
            Assert.Equal(CubeStateCodec.Fingerprint(cube), CubeStateCodec.Fingerprint(loaded));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact, Trait("Category", "LocalModel")]
    public async Task Neural_solver_solves_piece_edits_with_centers_fixed_and_without_edit_history()
    {
        var cube = new CubeNxN();
        CubeColorScheme.ResetForPlay(cube);
        var input = new CubeColorInput();
        input.ChangeColor(cube, cube[1, 1, -1], FaceDir.Front, CubeColorScheme.Choices[3].Color);
        input.ChangeColor(cube, cube[0, 1, -1], FaceDir.Front, Colors.White);
        string before = CubeStateCodec.Fingerprint(cube);
        var result = await new LocalCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(result.Moves)));
    }

    private static string Orbit((int GX, int GY, int GZ) p, int radius) => string.Join(',',
        new[] { p.GX, p.GY, p.GZ }.Where(value => Math.Abs(value) != radius).Select(Math.Abs).Order());

    private static string[] Inventory(CubeNxN cube) => cube.AllCubies.Select(c =>
        Orbit((c.GX, c.GY, c.GZ), cube.Radius) + ":" + string.Join(',', c.FaceColors.Where(color => color.A != 0)
            .Select(color => color.ToUInt32()).Order())).Order().ToArray();
}
