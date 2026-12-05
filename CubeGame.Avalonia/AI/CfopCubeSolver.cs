using System;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Model-free CFOP with paired F2L and two-look OLL/PLL, including NxN reduction.</summary>
public sealed class CfopCubeSolver : ILocalCubeSolver
{
    public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
        => TeachingCubeSolver.SolveAsync(snapshot, progress, cancellationToken, "cfop", "CFOP 4단계 · 2-look",
            (cube, token, report) =>
            {
                var solver = new CfopSolver(cube, token);
                var result = solver.Solve(report);
                return (result.Moves, result.Stages, solver.Nodes);
            });
}
