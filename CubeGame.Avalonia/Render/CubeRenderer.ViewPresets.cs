using System;
using System.Linq;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    public bool TrySetViewPreset(CubeViewPreset preset, CubeNxN cube)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (preset == CubeViewPreset.Reference)
        {
            ClosePeek(); ResetViewAngle();
            return true;
        }

        // Use current center colors, so a previously reoriented cube still shows green in front.
        var green = CenterNormal(cube, 'G');
        var white = CenterNormal(cube, 'W');
        var red = CenterNormal(cube, 'R');
        if (green is not { } front || white is not { } up || red is not { } right ||
            (Vector3.Cross(right, up) + front).Length > 0.001f ||
            Math.Abs(Vector3.Dot(front, up)) > 0.001f)
            return false;

        Vector3 View(Vector3 axis)
        {
            var local = new Vector3(Vector3.Dot(axis, right), Vector3.Dot(axis, up), -Vector3.Dot(axis, front));
            return preset == CubeViewPreset.GreenFront ? local : DefaultView(local);
        }
        ClosePeek();
        _viewX = View(Vector3.UnitX);
        _viewY = View(Vector3.UnitY);
        _viewZ = View(Vector3.UnitZ);
        return true;
    }

    private static Vector3? CenterNormal(CubeNxN cube, char code)
    {
        var color = CubeColorScheme.Choices.Single(c => c.Code == code).Color;
        foreach (var face in Enum.GetValues<FaceDir>())
        {
            var normal = GetFaceNormal(face);
            if (cube.Size % 2 == 1)
            {
                var center = cube[(int)normal.X * cube.Radius, (int)normal.Y * cube.Radius, (int)normal.Z * cube.Radius];
                if (center.FaceColors[(int)face] == color) return normal;
            }
            else
            {
                var centers = cube.AllCubies.Where(c => c.FaceColors.Count(value => value.A != 0) == 1)
                    .Select(c => c.FaceColors[(int)face]).Where(value => value.A != 0).ToArray();
                if (centers.Length > 0 && centers.All(value => value == color)) return normal;
            }
        }
        return null;
    }
}
