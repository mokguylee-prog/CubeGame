using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Pure C#: no Python environment, checkpoint, API, or move history is required.</summary>
public sealed class LblCubeSolver : ILocalCubeSolver
{
    public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
        => Task.Run(() =>
        {
            var watch = Stopwatch.StartNew();
            cancellationToken.ThrowIfCancellationRequested();
            var working = CubeVerifier.Clone(snapshot);
            var moves = new List<RubikNotation.Move>();
            var stages = new List<SolveStage>();
            void Report(string name) => progress(new("lbl", name)).GetAwaiter().GetResult();
            if (working.Size > 3)
            {
                var reduction = new ReductionSolver(working, cancellationToken).Reduce(Report);
                moves.AddRange(reduction.Moves); stages.AddRange(reduction.Stages);
            }
            var three = working.Size == 3 ? working : ReductionSolver.VirtualCube(working);
            var solver = new LayerByLayerSolver(three, cancellationToken);
            var lbl = solver.Solve(Report);
            int read = 0;
            foreach (var stage in lbl.Stages)
            {
                while (read < stage.EndTurn)
                {
                    var move = lbl.Moves[read++];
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
                throw new InvalidOperationException("LBL 전체 수순이 원래 크기의 큐브를 완성하지 못했습니다.");
            return new LocalSolveResult(RubikNotation.ToNotationString(moves, snapshot.Size),
                snapshot.Size == 3 ? "LBL 7단계 · 모델 없이 계산" : $"축소법 {snapshot.Size}×{snapshot.Size} + LBL 7단계",
                "규칙", solver.Nodes, watch.Elapsed.TotalSeconds, stages.ToArray());
        }, cancellationToken);
}
