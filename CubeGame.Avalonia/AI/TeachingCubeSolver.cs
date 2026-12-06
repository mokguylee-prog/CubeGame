using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Shared reduction, lift, cancellation and independent verification for teaching solvers.</summary>
internal static class TeachingCubeSolver
{
    public static Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken, string progressStage, string description,
        Func<CubeNxN, CancellationToken, Action<string>, (List<RubikNotation.Move> Moves, List<SolveStage> Stages, long Nodes)> solveThree,
        bool preserveReducedCube = false)
        => Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            cancellationToken.ThrowIfCancellationRequested();
            var working = CubeVerifier.Clone(snapshot);
            var moves = new List<RubikNotation.Move>();
            var stages = new List<SolveStage>();
            void Report(string name) => progress(new(progressStage, name)).GetAwaiter().GetResult();
            if (working.Size > 3 && !(preserveReducedCube && ReductionSolver.TryGetLegalReducedCube(working, out _)))
            {
                var reduction = new ReductionSolver(working, cancellationToken).Reduce(Report);
                moves.AddRange(reduction.Moves); stages.AddRange(reduction.Stages);
            }
            var three = working.Size == 3 ? working : ReductionSolver.VirtualCube(working);
            var finish = solveThree(three, cancellationToken, Report);
            int read = 0;
            foreach (var stage in finish.Stages)
            {
                while (read < stage.EndTurn)
                {
                    var move = finish.Moves[read++];
                    if (working.Size == 3) moves.Add(move);
                    else
                    {
                        var lifted = move.Layer == 0
                            ? working.Layers.Where(layer => Math.Abs(layer) < working.Radius).Select(layer => move with { Layer = layer })
                            : new[] { move with { Layer = move.Layer * working.Radius } };
                        foreach (var next in lifted)
                        { working.RotateLayer(next.Axis, next.Layer, next.Clockwise); moves.Add(next); }
                    }
                }
                stages.Add(stage with { EndTurn = moves.Count });
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!CubeVerifier.IsSolved(working) || !CubeVerifier.VerifySolution(snapshot, moves))
                throw new InvalidOperationException($"{description} 전체 수순이 원래 크기의 큐브를 완성하지 못했습니다.");
            return new LocalSolveResult(RubikNotation.ToNotationString(moves, snapshot.Size),
                snapshot.Size == 3 ? description + " · 모델 없이 계산" : $"축소법 {snapshot.Size}×{snapshot.Size} + {description}",
                "규칙", finish.Nodes, watch.Elapsed.TotalSeconds, stages.ToArray());
        }, cancellationToken);
}
