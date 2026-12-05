using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;

namespace CubeGame.Avalonia.Scene;

/// <summary>Standard colors and the legal orientation used only when resetting the cube.</summary>
public static class CubeColorScheme
{
    public readonly record struct Choice(string Name, char Code, Color Color);

    public static IReadOnlyList<Choice> Choices { get; } = Array.AsReadOnly(new[]
    {
        new Choice("흰색", 'W', Colors.White),
        new Choice("노랑", 'Y', Color.FromRgb(255, 230, 0)),
        new Choice("초록", 'G', Color.FromRgb(50, 200, 50)),
        new Choice("파랑", 'B', Color.FromRgb(50, 100, 255)),
        new Choice("빨강", 'R', Color.FromRgb(200, 50, 50)),
        new Choice("주황", 'O', Color.FromRgb(255, 150, 0)),
    });

    /// <summary>The user's holding reference: white U, orange F, green R.</summary>
    public static void ResetForPlay(CubeNxN cube)
    {
        cube.Reset();
        foreach (int layer in cube.Layers) cube.RotateLayer(LayerAxis.Y, layer, false);
    }

    /// <summary>Align uniform center groups by proper whole-cube turns; retain all piece arrangements.</summary>
    public static bool AlignForPlay(CubeNxN cube)
    {
        var centers = cube.AllCubies.Where(c => c.FaceColors.Count(color => color.A != 0) == 1).ToArray();
        var colors = new Color[6];
        foreach (var face in Enum.GetValues<FaceDir>())
        {
            var group = centers.Select(c => c.FaceColors[(int)face]).Where(c => c.A != 0).Distinct().ToArray();
            if (group.Length != 1) return false; // Mixed centers must never be recolored or guessed.
            colors[(int)face] = group[0];
        }
        Color[] target = [Choices[2].Color, Choices[3].Color, Choices[0].Color,
            Choices[1].Color, Choices[5].Color, Choices[4].Color];
        if (colors.SequenceEqual(target)) return false;
        var queue = new Queue<(Color[] Colors, LayerAxis[] Turns)>();
        var seen = new HashSet<string>();
        queue.Enqueue((colors, []));
        while (queue.TryDequeue(out var item))
        {
            if (!seen.Add(string.Join(',', item.Colors.Select(c => c.ToUInt32())))) continue;
            if (item.Colors.SequenceEqual(target))
            {
                foreach (var axis in item.Turns)
                foreach (int layer in cube.Layers) cube.RotateLayer(axis, layer, true);
                return true;
            }
            foreach (var axis in Enum.GetValues<LayerAxis>())
            {
                var palette = new Cubie(0, 0, 0) { FaceColors = (Color[])item.Colors.Clone() };
                palette.RotateStickers(axis, true);
                queue.Enqueue((palette.FaceColors, item.Turns.Append(axis).ToArray()));
            }
        }
        return false;
    }

    /// <summary>Rotate saves made in the previous holding frame, preserving every cubie and input.</summary>
    public static bool AlignLegacyReference(CubeNxN cube, Action<LayerAxis, int, bool>? onTurn = null)
    {
        Color[] oldCenters = [Choices[2].Color, Choices[3].Color, Choices[1].Color,
            Choices[0].Color, Choices[4].Color, Choices[5].Color];
        if (cube.AllCubies.Where(c => c.FaceColors.Count(color => color.A != 0) == 1)
            .Any(c => c.FaceColors.Where((color, face) => color.A != 0 && color != oldCenters[face]).Any()))
            return false;
        for (int turn = 0; turn < 2; turn++)
        foreach (int layer in cube.Layers)
        {
            cube.RotateLayer(LayerAxis.X, layer, true);
            onTurn?.Invoke(LayerAxis.X, layer, true);
        }
        return true;
    }
}
