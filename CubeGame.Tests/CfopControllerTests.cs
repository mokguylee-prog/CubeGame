using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    [Fact]
    public Task Cfop_radio_prepares_without_a_model_and_keeps_mode_selection_exclusive() => session.Session.Dispatch(() =>
    {
        var cube = SolverTests.Scrambled("R");
        var cfop = new CfopStub();
        var solver = new SolveController(new ForbiddenCfopFallback(), action => { action(); return Task.CompletedTask; },
            new ForbiddenCfopFallback(), cfop);
        solver.RecordMove(LayerAxis.X, 1, true);
        var setup = new LocalModelSetup(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        Assert.False(setup.Check() == LocalModelState.Ready);
        var panel = new CubeSolvePanel(solver, setup, () => solver.RequestSolve("", cube), () => solver.ProcessSolution(cube),
            solver.StopSolving, _ => Task.FromResult(true), _ => Task.FromResult(true)) { Margin = default };
        using var host = new TestHost(panel, 900);
        var radios = panel.GetVisualDescendants().OfType<RadioButton>().ToArray();
        Assert.Equal(4, radios.Length);
        var cfopOption = radios.Single(radio => Equals(radio.Content, "CFOP 방식으로 풀기"));
        host.Window.MouseDown(ButtonCenter(cfopOption, host.Window), MouseButton.Left);
        host.Window.MouseUp(ButtonCenter(cfopOption, host.Window), MouseButton.Left);
        Assert.True(solver.UseCfopMode);
        Assert.False(solver.UseLblMode); Assert.False(solver.UseHistoryMode);
        Assert.Single(radios, radio => radio.IsChecked == true);
        var solve = panel.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "풀기"));
        Assert.True(solve.IsEnabled);
        solve.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(cfop.Called);
        Assert.Equal(PipelineStep.Ready, solver.Step); Assert.True(solver.CanProcess);
        Assert.Equal("CFOP 풀이", solver.ExecutionLabel); Assert.False(CubeVerifier.IsSolved(cube));
        Assert.True(solver.ProcessSolution(cube)); panel.Refresh();
        Assert.All(radios, radio => Assert.False(radio.IsEnabled));
        solver.StopSolving(); panel.Refresh();
        radios.Single(radio => Equals(radio.Content, "LBL 방식으로 풀기")).IsChecked = true;
        Assert.True(solver.UseLblMode); Assert.False(solver.UseCfopMode); Assert.False(solver.CanProcess);
        Assert.Equal(1, solver.HistoryCount);
        radios.Single(radio => Equals(radio.Content, "로컬 모델로 풀기")).IsChecked = true;
        Assert.False(solver.UseCfopMode); Assert.False(solve.IsEnabled);
    }, CancellationToken.None);

    private sealed class CfopStub : ILocalCubeSolver
    {
        public bool Called { get; private set; }
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
        {
            Called = true;
            return Task.FromResult(new LocalSolveResult("R'", "CFOP test", "규칙", 1, 0,
                Enumerable.Range(1, 4).Select(i => new SolveStage($"CFOP {i}단계", i == 1 ? 0 : 1)).ToArray()));
        }
    }
    private sealed class ForbiddenCfopFallback : ILocalCubeSolver
    {
        public Task<LocalSolveResult> SolveAsync(CubeNxN snapshot, Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
            => throw new InvalidOperationException("CFOP must not invoke AlphaCube or the LBL finish.");
    }
}
