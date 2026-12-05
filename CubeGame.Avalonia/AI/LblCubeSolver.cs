using System;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Pure C#: no Python environment, checkpoint, API, or move history is required.</summary>
public sealed class LblCubeSolver : ILocalCubeSolver
{
    public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
        => TeachingCubeSolver.SolveAsync(snapshot, progress, cancellationToken, "lbl", "LBL 7단계",
            (cube, token, report) =>
            {
                var solver = new LayerByLayerSolver(cube, token);
                var result = solver.Solve(report);
                return (result.Moves, result.Stages, solver.Nodes);
            });
}
