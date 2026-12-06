using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Pure C#: no Python environment, checkpoint, API, or move history is required.</summary>
public sealed class LblCubeSolver(LblStartMode startMode = LblStartMode.FromBeginning) : ILocalCubeSolver
{
    public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
        => TeachingCubeSolver.SolveAsync(snapshot, progress, cancellationToken, "lbl",
            startMode == LblStartMode.NearestStage ? "LBL 근접 단계" : "LBL 7단계",
            (cube, token, report) =>
            {
                if (startMode == LblStartMode.NearestStage)
                {
                    var analysis = LblStageAnalyzer.Analyze(cube, token);
                    report(analysis.Description);
                    var oriented = analysis.Frame.Reorient(cube);
                    var nearest = new LayerByLayerSolver(oriented, token);
                    var finish = nearest.Solve(report, analysis.CompletedStages + 1, keepOrientation: true);
                    var mapped = finish.Moves.Select(analysis.Frame.ToModel).ToList();
                    CubeAlgorithmTools.Apply(cube, mapped);
                    return (mapped, finish.Stages, nearest.Nodes);
                }
                var solver = new LayerByLayerSolver(cube, token);
                var result = solver.Solve(report);
                return (result.Moves, result.Stages, solver.Nodes);
            }, preserveReducedCube: startMode == LblStartMode.NearestStage);
}
