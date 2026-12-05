using System;

namespace CubeGame.Avalonia.Scene;

/// <summary>Rows read directly at each fixed face; D starts at the row beside F.</summary>
public static class CubeFaceLayout
{
    public static Cubie Sticker(CubeNxN cube, FaceDir face, int row, int column)
    {
        if ((uint)row >= cube.Size || (uint)column >= cube.Size || !Enum.IsDefined(face))
            throw new ArgumentOutOfRangeException(nameof(row));
        int a = cube.Layers[column], b = cube.Layers[row], r = cube.Radius;
        return face switch
        {
            FaceDir.Up => cube[a, r, -b],
            FaceDir.Down => cube[a, -r, b],
            FaceDir.Left => cube[-r, -b, -a],
            FaceDir.Right => cube[r, -b, a],
            FaceDir.Back => cube[-a, -b, r],
            _ => cube[a, -b, -r],
        };
    }
}
