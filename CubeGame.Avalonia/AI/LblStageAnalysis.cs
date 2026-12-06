using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

public enum LblStartMode { FromBeginning, NearestStage }

internal sealed record LblStageAnalysis(int CompletedStages, CubeNotationFrame Frame, bool RequiresReduction = false)
{
    public string Description => RequiresReduction
        ? "센터·모서리·패리티 축소를 먼저 진행한 뒤 완료된 LBL 단계를 판단합니다."
        : CompletedStages == 7 ? "이미 여섯 면이 완성되어 있습니다."
        : CompletedStages == 0 ? "완료된 LBL 단계가 없어 1단계부터 계산합니다."
        : $"LBL {CompletedStages}단계까지 완료 · {CompletedStages + 1}단계부터 계산할 수 있습니다." +
          (CompletedStages >= 5 ? "\n아래 두 층과 윗면 색상이 이미 맞춰져 있습니다." : "");
}

internal static class LblStageAnalyzer
{
    private static readonly CubeNotationFrame[] Frames = CreateFrames().ToArray();

    public static LblStageAnalysis Analyze(CubeNxN source, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (source.Size > 3)
        {
            if (!ReductionSolver.TryGetLegalReducedCube(source, out var reduced))
                return new(0, CubeNotationFrame.Identity, RequiresReduction: true);
            source = reduced;
        }
        if (!CubeColorInput.IsReachable(source))
            throw new InvalidOperationException("조각 방향이나 교환 조건이 맞지 않는 큐브입니다. 입력한 색상을 확인하세요.");
        LblStageAnalysis? best = null;
        // Prefer the traditional white-down/green-front basis when progress is tied.
        // Other colors and orientations remain eligible, so a completed layer is never forced back to white.
        foreach (var frame in Frames.OrderByDescending(f =>
                     Centers(f.Reorient(source)) is { } c && c[FaceDir.Down] == Colors.White && c[FaceDir.Front] == Color.FromRgb(50, 200, 50))
                 .ThenByDescending(f => f.IsIdentity))
        {
            token.ThrowIfCancellationRequested();
            int completed = CountCompleted(frame.Reorient(source));
            if (best is null || completed > best.CompletedStages) best = new(completed, frame);
        }
        return best!;
    }

    internal static int CountCompleted(CubeNxN cube)
    {
        var scheme = Centers(cube);
        if (!cube.AllCubies.Where(p => p.GY == -1 && StickerCount(p) == 2).All(p => Home(p, scheme))) return 0;
        if (!cube.AllCubies.Where(p => p.GY == -1).All(p => Home(p, scheme))) return 1;
        if (!cube.AllCubies.Where(p => p.GY <= 0).All(p => Home(p, scheme))) return 2;
        if (!cube.AllCubies.Where(p => p.GY == 1 && StickerCount(p) == 2)
                .All(p => p.FaceColors[(int)FaceDir.Up] == scheme[FaceDir.Up])) return 3;
        if (!cube.AllCubies.Where(p => p.GY == 1).All(p => p.FaceColors[(int)FaceDir.Up] == scheme[FaceDir.Up])) return 4;
        if (!cube.AllCubies.Where(p => p.GY == 1 && StickerCount(p) == 3).All(p => Home(p, scheme))) return 5;
        return CubeVerifier.IsSolved(cube) ? 7 : 6;
    }

    private static IEnumerable<CubeNotationFrame> CreateFrames()
    {
        var axes = Enum.GetValues<FaceDir>().Select(Normal).ToArray();
        foreach (var right in axes)
        foreach (var up in axes)
        {
            if (right.X * up.X + right.Y * up.Y + right.Z * up.Z != 0) continue;
            var back = new GridPoint(right.Y * up.Z - right.Z * up.Y,
                right.Z * up.X - right.X * up.Z, right.X * up.Y - right.Y * up.X);
            yield return CubeNotationFrame.Restore([right.X, right.Y, right.Z, up.X, up.Y, up.Z, back.X, back.Y, back.Z]);
        }
    }
}
