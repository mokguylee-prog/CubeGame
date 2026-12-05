using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class SolutionStageLayoutTests
{
    [Fact]
    public void Stage_breaks_preserve_half_turn_tokens_and_executable_moves()
    {
        const string original = "R2' U F2 L' D2 B R2 F' U2";
        var stages = new[] { 2, 3, 5, 6, 8, 11, 14 }
            .Select((end, i) => new SolveStage($"LBL {i + 1}단계", end)).ToArray();
        string displayed = SolutionNotationLayout.SeparateStages(original, stages, 3);
        Assert.Equal("R2'\n\nU\n\nF2\n\nL'\n\nD2\n\nB R2\n\nF' U2", displayed);
        Assert.Equal(RubikNotation.Parse(original), RubikNotation.Parse(displayed));
        var spans = RubikNotation.TokenSpans(displayed);
        var half = spans.Single(span => span.FirstTurn == 6);
        Assert.Equal("D2", displayed.Substring(half.Start, half.Length));
        Assert.Equal(2, half.TurnCount);
    }

    [Fact]
    public void Skipped_phases_add_no_empty_blocks_and_non_lbl_notation_is_unchanged()
    {
        var stages = new[] { 0, 0, 1, 1, 1, 2, 3 }
            .Select((end, i) => new SolveStage($"LBL {i + 1}단계", end)).ToArray();
        Assert.Equal("R\n\nU\n\nF", SolutionNotationLayout.SeparateStages("R U F", stages, 3));
        const string original = " R2  U'\n F ";
        Assert.Equal(original, SolutionNotationLayout.SeparateStages(original,
            new[] { new SolveStage("센터 정렬", 2), new SolveStage("AlphaCube 3×3", 4) }, 3));
    }
}

public partial class LayerControlTests
{
    [Theory]
    [InlineData(3, SolveMethod.Lbl)] [InlineData(4, SolveMethod.Lbl)] [InlineData(5, SolveMethod.Lbl)]
    [InlineData(3, SolveMethod.Cfop)] [InlineData(4, SolveMethod.Cfop)] [InlineData(5, SolveMethod.Cfop)]
    public async Task Teaching_phase_blocks_copy_as_a_complete_solution_and_highlight_the_actual_turn(int size, SolveMethod method)
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        var green = CubeNotationFrame.GreenFront(cube)!;
        foreach (var move in ScrambleSettings.CreateMoves(24, new Random(680 + size), size))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var solver = new SolveController(dispatch: action => { action(); return Task.CompletedTask; });
        solver.SetMethod(method);
        solver.SetCubeSize(size);
        solver.RequestSolve("", cube, green);
        await solver.PreparationTask;
        Assert.Equal(PipelineStep.Ready, solver.Step);
        string original = solver.SolutionNotation;

        await session.Session.Dispatch(() =>
        {
            string? copied = null;
            var panel = new CubeSolvePanel(solver, new LocalModelSetup(), () => { }, () => { }, () => { },
                _ => Task.FromResult(true), text => { copied = text; return Task.FromResult(true); });
            panel.UpdateStateCode(CubeStateCodec.Describe(cube));
            panel.Margin = default;
            using var host = new TestHost(panel, 900);
            var solution = panel.GetVisualDescendants().OfType<TextBox>().Single(box => box.Text?.Contains("\n\n") == true);
            foreach (var frame in new[] { CubeNotationFrame.Identity, green })
            {
                panel.SetNotationReference(frame, frame != CubeNotationFrame.Identity);
                string displayed = solution.Text!;
                int completed = 0;
                var breaks = displayed.Split("\n\n").Select(block => completed += RubikNotation.Parse(block, size).Count).ToHashSet();
                foreach (int number in method == SolveMethod.Cfop ? Enumerable.Range(2, 3) : Enumerable.Range(4, 4))
                {
                    string prefix = method == SolveMethod.Cfop ? "CFOP" : "LBL";
                    int i = Array.FindIndex(solver.SolutionStages, stage => stage.Name.StartsWith($"{prefix} {number}단계"));
                    Assert.True(i > 0);
                    if (solver.SolutionStages[i].EndTurn > solver.SolutionStages[i - 1].EndTurn)
                        Assert.Contains(solver.SolutionStages[i - 1].EndTurn, breaks);
                }
                panel.GetVisualDescendants().OfType<Button>().Last(button => Equals(button.Content, "복사") || Equals(button.Content, "복사됨"))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(displayed, copied);
                Assert.True(frame.TryModelNotation(copied!, size, out string model, out string error), error);
                Assert.Equal(RubikNotation.Parse(original, size), RubikNotation.Parse(model, size));
                Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(model, size)));
            }
            string full = solution.Text!;
            Assert.True(solver.ProcessSolution(cube));
            while (solver.TryDequeueNext(out var axis, out int layer, out bool cw))
            {
                panel.Refresh();
                Assert.Equal(new RubikNotation.Move(axis, layer, cw), green.ToModel(Assert.Single(RubikNotation.Parse(solution.SelectedText, size))));
                cube.RotateLayer(axis, layer, cw);
                solver.RecordMove(axis, layer, cw, fromSolver: true);
                solver.NotifyPlaybackTurnCommitted(cube);
            }
            solver.NotifyComplete(cube);
            Assert.True(CubeVerifier.IsSolved(cube));
            int middle = solver.SolutionTurnCount / 2;
            Assert.True(solver.RequestPlaybackSeek(middle, cube, green));
            Assert.True(solver.TryApplyPlaybackSeek(cube));
            panel.Refresh();
            Assert.Equal(RubikNotation.Parse(original, size)[middle - 1],
                green.ToModel(Assert.Single(RubikNotation.Parse(solution.SelectedText, size))));
            Assert.True(solver.RequestPlaybackStep(-1, cube, green));
            Assert.True(solver.TryDequeueNext(out var backAxis, out int backLayer, out bool backCw));
            panel.Refresh();
            var highlighted = green.ToModel(Assert.Single(RubikNotation.Parse(solution.SelectedText, size)));
            Assert.Equal(new RubikNotation.Move(backAxis, backLayer, !backCw), highlighted);
            Assert.Equal(full, solution.Text);
            Assert.Equal(original, solver.SolutionNotation);
        }, CancellationToken.None);
    }
}
