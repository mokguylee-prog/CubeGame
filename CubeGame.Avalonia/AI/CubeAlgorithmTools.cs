using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

internal readonly record struct GridPoint(int X, int Y, int Z)
{
    public int At(LayerAxis axis) => axis == LayerAxis.X ? X : axis == LayerAxis.Y ? Y : Z;
    public GridPoint Rotate(LayerAxis axis, bool cw) => axis switch
    {
        LayerAxis.X => cw ? new(X, -Z, Y) : new(X, Z, -Y),
        LayerAxis.Y => cw ? new(Z, Y, -X) : new(-Z, Y, X),
        _ => cw ? new(-Y, X, Z) : new(Y, -X, Z),
    };
    public static GridPoint operator +(GridPoint a, GridPoint b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static GridPoint operator *(GridPoint a, int scale) => new(a.X * scale, a.Y * scale, a.Z * scale);
}

internal static class CubeAlgorithmTools
{
    public static readonly FaceDir[] Sides = { FaceDir.Front, FaceDir.Right, FaceDir.Back, FaceDir.Left };
    public static GridPoint Position(Cubie c) => new(c.GX, c.GY, c.GZ);
    public static Cubie Piece(CubeNxN cube, GridPoint p) => cube[p.X, p.Y, p.Z];
    public static GridPoint Normal(FaceDir face) => face switch
    {
        FaceDir.Right => new(1, 0, 0), FaceDir.Left => new(-1, 0, 0),
        FaceDir.Up => new(0, 1, 0), FaceDir.Down => new(0, -1, 0),
        FaceDir.Front => new(0, 0, -1), _ => new(0, 0, 1),
    };
    public static int StickerCount(Cubie c) => c.FaceColors.Count(color => color.A != 0);
    public static uint ColorId(Color c) => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
    public static string ColorSet(Cubie c) => string.Join(',', c.FaceColors.Where(c => c.A != 0).Select(ColorId).Order());
    public static string ColorSet(IEnumerable<Color> colors) => string.Join(',', colors.Select(ColorId).Order());
    public static Dictionary<FaceDir, Color> Centers(CubeNxN cube) => Enum.GetValues<FaceDir>()
        .ToDictionary(face => face, face => Piece(cube, Normal(face) * cube.Radius).FaceColors[(int)face]);
    public static bool Home(Cubie c, IReadOnlyDictionary<FaceDir, Color> scheme, int radius = 1)
        => Enum.GetValues<FaceDir>().All(face =>
        {
            var normal = Normal(face);
            bool surface = normal.X * c.GX + normal.Y * c.GY + normal.Z * c.GZ == radius;
            return !surface || c.FaceColors[(int)face] == scheme[face];
        });
    public static void Apply(CubeNxN cube, IEnumerable<RubikNotation.Move> moves)
    { foreach (var move in moves) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise); }
    public static List<RubikNotation.Move> Inverse(IEnumerable<RubikNotation.Move> moves)
        => moves.Reverse().Select(move => move with { Clockwise = !move.Clockwise }).ToList();

    // Only commute parallel slices; never simplify across a teaching-phase boundary.
    public static List<RubikNotation.Move> Simplify(IEnumerable<RubikNotation.Move> moves)
    {
        var blocks = new List<(LayerAxis Axis, SortedDictionary<int, int> Counts)>();
        foreach (var move in moves)
        {
            if (blocks.Count == 0 || blocks[^1].Axis != move.Axis) blocks.Add((move.Axis, new()));
            var counts = blocks[^1].Counts;
            int count = (counts.GetValueOrDefault(move.Layer) + (move.Clockwise ? 1 : 3)) % 4;
            if (count == 0) counts.Remove(move.Layer); else counts[move.Layer] = count;
            if (counts.Count == 0) blocks.RemoveAt(blocks.Count - 1);
        }
        var result = new List<RubikNotation.Move>();
        foreach (var (axis, counts) in blocks)
        foreach (var (layer, count) in counts)
        {
            result.Add(new(axis, layer, count != 3));
            if (count == 2) result.Add(new(axis, layer, true));
        }
        return result;
    }
}
