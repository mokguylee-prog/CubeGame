using System;
using System.Collections.Generic;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Game;

public enum ScrambleCountMode { Fixed, Random }

/// <param name="Quick">true면 회전 애니메이션 없이 수순 전체를 즉시 적용합니다.</param>
public sealed record ScrambleSettings(ScrambleCountMode Mode, int FixedCount = 25,
    int Minimum = 10, int Maximum = 100, bool Quick = false)
{
    public const int CountLimit = 1000;

    public int ChooseCount(Random random, int? previousRandomCount = null)
    {
        if (Mode == ScrambleCountMode.Fixed)
        {
            ValidateCount(FixedCount);
            return FixedCount;
        }
        ValidateCount(Minimum);
        ValidateCount(Maximum);
        if (Minimum > Maximum) throw new ArgumentException("최소 회전 수는 최대 회전 수보다 클 수 없습니다.");
        if (Minimum == Maximum) return Minimum;
        // When the range allows it, each click chooses a different count from the previous click.
        if (previousRandomCount is int previous && previous >= Minimum && previous <= Maximum)
        {
            int count = random.Next(Minimum, Maximum);
            return count >= previous ? count + 1 : count;
        }
        return random.Next(Minimum, Maximum + 1);
    }

    public static IReadOnlyList<RubikNotation.Move> CreateMoves(int count, Random random, int size = 3)
    {
        ValidateCount(count);
        var cube = new CubeNxN(size);
        var moves = new List<RubikNotation.Move>(count);
        for (int i = 0; i < count; i++)
        {
            LayerAxis axis;
            int layer;
            do
            {
                axis = (LayerAxis)random.Next(3);
                layer = cube.Layers[random.Next(size)];
            } while (moves.Count > 0 && moves[^1].Axis == axis && moves[^1].Layer == layer);
            moves.Add(new RubikNotation.Move(axis, layer, random.Next(2) == 0));
        }
        return moves;
    }

    /// <summary>Quick 섞기: 애니메이션 없이 순서대로 적용하고, 회전마다 onMove로 기록을 남깁니다.</summary>
    public static void ApplyInstantly(CubeNxN cube, IEnumerable<RubikNotation.Move> moves,
        Action<RubikNotation.Move>? onMove = null)
    {
        foreach (var move in moves)
        {
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            onMove?.Invoke(move);
        }
    }

    private static void ValidateCount(int count)
    {
        if (count < 1 || count > CountLimit)
            throw new ArgumentOutOfRangeException(nameof(count), $"회전 수는 1~{CountLimit}회로 입력하세요.");
    }
}
