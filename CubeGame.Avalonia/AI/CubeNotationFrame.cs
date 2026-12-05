using System;
using System.Linq;
using System.Text.RegularExpressions;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>An immutable proper rotation between model axes and the user's holding reference.</summary>
public sealed class CubeNotationFrame
{
    private readonly GridPoint _right, _up, _back;
    private CubeNotationFrame(GridPoint right, GridPoint up, GridPoint back)
        => (_right, _up, _back) = (right, up, back);
    public static CubeNotationFrame Identity { get; } = new(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    public static CubeNotationFrame? GreenFront(CubeNxN cube) => CubeColorScheme.TryGetGreenFrame(cube, out var frame)
        ? new(Point(frame.Right), Point(frame.Up), Point(-frame.Front)) : null;
    /// <summary>
    /// 현재 센터색 기준의 흰색 U·주황 F·녹색 R 프레임. 센터가 표준 위치면 <see cref="Identity"/> 자체를 돌려주고,
    /// 센터가 섞여 판별할 수 없으면 null입니다.
    /// </summary>
    public static CubeNotationFrame? ReferenceFront(CubeNxN cube)
    {
        if (!CubeColorScheme.TryGetReferenceFrame(cube, out var frame)) return null;
        var result = new CubeNotationFrame(Point(frame.Right), Point(frame.Up), Point(-frame.Front));
        return result.Capture().SequenceEqual(Identity.Capture()) ? Identity : result;
    }
    public bool IsIdentity => ReferenceEquals(this, Identity) || Capture().SequenceEqual(Identity.Capture());
    private static GridPoint Point(Vector3 v) => new((int)v.X, (int)v.Y, (int)v.Z);
    private static int Dot(GridPoint a, GridPoint b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private GridPoint ToFrame(GridPoint p) => new(Dot(p, _right), Dot(p, _up), Dot(p, _back));
    private GridPoint ToWorld(GridPoint p) => _right * p.X + _up * p.Y + _back * p.Z;

    public Vector3 ToDisplay(Vector3 p) => new(
        p.X * _right.X + p.Y * _right.Y + p.Z * _right.Z,
        p.X * _up.X + p.Y * _up.Y + p.Z * _up.Z,
        p.X * _back.X + p.Y * _back.Y + p.Z * _back.Z);

    public RubikNotation.Move ToDisplay(RubikNotation.Move world) => Map(world, ToFrame);
    public RubikNotation.Move ToModel(RubikNotation.Move display) => Map(display, ToWorld);
    public FaceDir ToDisplay(FaceDir face) => MapFace(face, ToFrame);
    public FaceDir ToModel(FaceDir face) => MapFace(face, ToWorld);
    private static FaceDir MapFace(FaceDir face, Func<GridPoint, GridPoint> transform)
    {
        var normal = transform(CubeAlgorithmTools.Normal(face));
        return Enum.GetValues<FaceDir>().Single(f => CubeAlgorithmTools.Normal(f) == normal);
    }
    private static RubikNotation.Move Map(RubikNotation.Move move, Func<GridPoint, GridPoint> transform)
    {
        var axis = transform(move.Axis switch { LayerAxis.X => new(1, 0, 0), LayerAxis.Y => new(0, 1, 0), _ => new(0, 0, 1) });
        var next = axis.X != 0 ? LayerAxis.X : axis.Y != 0 ? LayerAxis.Y : LayerAxis.Z;
        int sign = axis.At(next);
        return new(next, move.Layer * sign, sign > 0 ? move.Clockwise : !move.Clockwise);
    }

    public string DisplayNotation(string modelNotation, int size = 3)
        => Translate(modelNotation, size, ToDisplay);
    public bool TryModelNotation(string displayNotation, int size, out string modelNotation, out string error)
    {
        modelNotation = "";
        if (!RubikNotation.TryParse(displayNotation, out _, out error, size)) return false;
        modelNotation = Translate(displayNotation, size, ToModel);
        return true;
    }

    private string Translate(string text, int size, Func<RubikNotation.Move, RubikNotation.Move> map)
    {
        if (string.IsNullOrWhiteSpace(text) || IsIdentity) return text;
        if (!RubikNotation.TryParse(text, out _, out string error, size)) throw new ArgumentException(error);
        return Regex.Replace(text, @"\S+", token =>
        {
            var turns = RubikNotation.Parse(token.Value, size);
            string next = RubikNotation.ToNotation(map(turns[0]), size);
            // Keep the same number and direction of quarter turns, including R2' and inner half turns.
            return turns.Count == 1 ? next : next.EndsWith('\'') ? next[..^1] + "2'" : next + "2";
        });
    }

    public CubeNxN Reorient(CubeNxN source)
    {
        var result = new CubeNxN(source.Size);
        foreach (var original in source.AllCubies)
        {
            var p = ToFrame(new(original.GX, original.GY, original.GZ));
            var target = result[p.X, p.Y, p.Z];
            Array.Fill(target.FaceColors, global::Avalonia.Media.Colors.Transparent);
            foreach (var face in Enum.GetValues<FaceDir>())
            {
                var mapped = ToDisplay(face);
                target.FaceColors[(int)mapped] = original.FaceColors[(int)face];
            }
        }
        return result;
    }

    public int[] Capture() => [_right.X, _right.Y, _right.Z, _up.X, _up.Y, _up.Z, _back.X, _back.Y, _back.Z];
    public static CubeNotationFrame Restore(int[] axes)
    {
        if (axes.Length != 9 || axes.Any(x => x is < -1 or > 1)) throw new ArgumentException("회전 표기 기준이 올바르지 않습니다.");
        var right = new GridPoint(axes[0], axes[1], axes[2]); var up = new GridPoint(axes[3], axes[4], axes[5]);
        var back = new GridPoint(axes[6], axes[7], axes[8]);
        if (right == Identity._right && up == Identity._up && back == Identity._back) return Identity;
        var cross = new GridPoint(right.Y * up.Z - right.Z * up.Y, right.Z * up.X - right.X * up.Z, right.X * up.Y - right.Y * up.X);
        if (Dot(right, right) != 1 || Dot(up, up) != 1 || Dot(back, back) != 1 || Dot(right, up) != 0 || cross != back)
            throw new ArgumentException("회전 표기 기준이 올바르지 않습니다.");
        return new(right, up, back);
    }
}
