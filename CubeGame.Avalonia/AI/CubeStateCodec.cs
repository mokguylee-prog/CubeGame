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
                var (x, y, z, direction) = StickerPosition(cube, face, row, col);
                stickers[row * cube.Size + col] = Encode(cube[x, y, z].FaceColors[(int)direction]);
            }
            result.Add(face.ToString(), new string(stickers));
        }
        return result;
    }

    /// <summary>
    /// Decodes all six literal face grids without guessing or changing any input.
    /// Checks dimensions, palette and counts; validate physical solvability separately.
    /// </summary>
    public static CubeNxN DecodeFaces(IReadOnlyDictionary<string, string> faces, int size = 3)
    {
        ArgumentNullException.ThrowIfNull(faces);
        if (size is not (3 or 4 or 5)) throw new ArgumentOutOfRangeException(nameof(size));
        if (faces.Count != 6 || FaceOrder.Any(face => !faces.ContainsKey(face.ToString())))
            throw new ArgumentException("U·D·L·R·B·F 여섯 면을 모두 입력해야 합니다.", nameof(faces));
        var palette = CubeColorScheme.Choices.ToDictionary(choice => choice.Code, choice => choice.Color);
        var input = FaceOrder.ToDictionary(face => face, face =>
            new string((faces[face.ToString()] ?? "").Where(c => !char.IsWhiteSpace(c) && c != '|').ToArray()).ToUpperInvariant());
        if (input.Values.Any(text => text.Length != size * size))
            throw new ArgumentException($"각 면에 정확히 {size * size}칸이 필요합니다.", nameof(faces));
        if (input.Values.Any(text => text.Any(code => !palette.ContainsKey(code))))
            throw new ArgumentException("색 기호는 W·Y·O·R·B·G만 사용할 수 있습니다.", nameof(faces));
        foreach (char code in palette.Keys)
            if (input.Values.Sum(text => text.Count(c => c == code)) != size * size)
                throw new ArgumentException($"각 색은 정확히 {size * size}칸이어야 합니다.", nameof(faces));
        if (size % 2 == 1 && input.Values.Select(text => text[size * size / 2]).Distinct().Count() != 6)
            throw new ArgumentException("여섯 고정 중심색이 서로 달라야 합니다.", nameof(faces));

        var cube = new CubeNxN(size);
        foreach (char face in FaceOrder)
        for (int row = 0; row < size; row++)
        for (int col = 0; col < size; col++)
        {
            var (x, y, z, direction) = StickerPosition(cube, face, row, col);
            cube[x, y, z].SetFace(direction, palette[input[face][row * size + col]]);
        }
        return cube;
    }

    private static (int X, int Y, int Z, FaceDir Direction) StickerPosition(CubeNxN cube, char face, int row, int col)
    {
        var direction = face switch
        {
            'U' => FaceDir.Up, 'D' => FaceDir.Down, 'L' => FaceDir.Left,
            'R' => FaceDir.Right, 'B' => FaceDir.Back, _ => FaceDir.Front,
        };
        var cubie = CubeFaceLayout.Sticker(cube, direction, row, col);
        return (cubie.GX, cubie.GY, cubie.GZ, direction);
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
