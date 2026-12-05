using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Facelets are row-major, looking directly at each named world face.</summary>
public static class CubeStateCodec
{
    public const string FaceOrder = "UDLRBF";

    public static Dictionary<string, string> CaptureFaces(CubeNxN cube)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (char face in FaceOrder)
        {
            var stickers = new char[cube.Size * cube.Size];
            for (int row = 0; row < cube.Size; row++)
            for (int col = 0; col < cube.Size; col++)
            {
                int a = cube.Layers[col], b = cube.Layers[row], r = cube.Radius;
                var (x, y, z, direction) = face switch
                {
                    'U' => (a, r, -b, FaceDir.Up),
                    'D' => (a, -r, b, FaceDir.Down),
                    'L' => (-r, -b, -a, FaceDir.Left),
                    'R' => (r, -b, a, FaceDir.Right),
                    'B' => (-a, -b, r, FaceDir.Back),
                    _   => (a, -b, -r, FaceDir.Front),
                };
                stickers[row * cube.Size + col] = Encode(cube[x, y, z].FaceColors[(int)direction]);
            }
            result.Add(face.ToString(), new string(stickers));
        }
        return result;
    }

    public static string Fingerprint(CubeNxN cube)
    {
        var faces = CaptureFaces(cube);
        return string.Concat(FaceOrder.Select(face => faces[face.ToString()]));
    }

    public static string Describe(CubeNxN cube)
        => string.Join('\n', CaptureFaces(cube).Select(pair =>
            $"{pair.Key}: " + string.Join('|', Enumerable.Range(0, cube.Size).Select(row => pair.Value.Substring(row * cube.Size, cube.Size)))));

    private static char Encode(Color color) => (color.A, color.R, color.G, color.B) switch
    {
        (255, 255, 255, 255) => 'W',
        (255, 255, 230, 0)   => 'Y',
        (255, 255, 150, 0)   => 'O',
        (255, 200, 50, 50)   => 'R',
        (255, 50, 100, 255)  => 'B',
        (255, 50, 200, 50)   => 'G',
        _ => throw new InvalidOperationException("큐브 표면에 올바르지 않은 색 또는 빈 스티커가 있습니다."),
    };
}
