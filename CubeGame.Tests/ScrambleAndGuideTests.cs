using System.Text.RegularExpressions;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public class ScrambleAndGuideTests
{
    private static Task Dispatch(Action action) { action(); return Task.CompletedTask; }

    [Fact]
    public void Two_twenty_turn_scrambles_preview_forty_inverse_turns_without_playing()
    {
        var cube = SolverTests.Scrambled("R U");
        string initial = CubeStateCodec.Fingerprint(cube);
        var solver = new SolveController(dispatch: Dispatch);
        var settings = new ScrambleSettings(ScrambleCountMode.Fixed, FixedCount: 20);
        var random = new Random(40);
        for (int batch = 0; batch < 2; batch++)
        {
            solver.Reset(clearHistory: false); // The same reset used by the UI when another mix starts.
            foreach (var move in ScrambleSettings.CreateMoves(settings.ChooseCount(random), random))
            {
                cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
                solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
            }
        }
        string mixed = CubeStateCodec.Fingerprint(cube);
        solver.UseHistoryMode = true;
        solver.PreviewHistory();
        Assert.Equal(40, solver.HistoryCount);
        Assert.Equal(40, solver.SolutionTurnCount);
        Assert.Equal(40, RubikNotation.Parse(solver.SolutionNotation).Count);
        Assert.False(solver.HasPending);
        Assert.False(solver.IsRunning);
        Assert.Equal(mixed, CubeStateCodec.Fingerprint(cube));
        solver.RequestSolve("", cube);
        Assert.Equal(40, solver.HistoryCount);
        UndoAll(cube, solver);
        Assert.Equal(0, solver.HistoryCount);
        Assert.Equal(initial, CubeStateCodec.Fingerprint(cube));
        Assert.Equal(40, solver.SolutionTurnCount);
    }

    [Fact]
    public void Stopped_inverse_playback_keeps_only_uncommitted_history_for_the_next_preview()
    {
        var cube = new Cube3x3();
        var solver = new SolveController(dispatch: Dispatch) { UseHistoryMode = true };
        foreach (var move in RubikNotation.Parse("R U F M E S"))
        {
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
        }
        solver.RequestSolve("", cube);
        string fullSolution = solver.SolutionNotation;
        Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        // Stop arrives during this animation. The in-flight turn still commits exactly once.
        solver.StopSolving();
        cube.RotateLayer(axis, layer, clockwise);
        solver.CommitHistoryUndo(axis, layer, clockwise);
        solver.NotifyPlaybackTurnCommitted(cube);
        Assert.Equal(5, solver.HistoryCount);
        Assert.Equal(fullSolution, solver.SolutionNotation);
        Assert.False(solver.HasPending);
        solver.PreviewHistory();
        Assert.Equal(5, solver.SolutionTurnCount);
        solver.RequestSolve("", cube);
        UndoAll(cube, solver);
        Assert.Equal(0, solver.HistoryCount);
        Assert.True(CubeVerifier.IsSolved(cube));
    }

    [Fact]
    public void Random_counts_include_both_bounds_and_change_on_each_click_when_possible()
    {
        var settings = new ScrambleSettings(ScrambleCountMode.Random, Minimum: 13, Maximum: 14);
        var random = new Random(20);
        int previous = settings.ChooseCount(random);
        var seen = new HashSet<int> { previous };
        for (int i = 0; i < 100; i++)
        {
            int count = settings.ChooseCount(random, previous);
            Assert.InRange(count, 13, 14);
            Assert.NotEqual(previous, count);
            seen.Add(count);
            Assert.Equal(count, ScrambleSettings.CreateMoves(count, random).Count);
            previous = count;
        }
        Assert.Equal(new[] { 13, 14 }, seen.Order().ToArray());
    }

    [Fact]
    public void Equal_random_bounds_and_fixed_counts_work_without_retry_loops()
    {
        var random = new Random(1);
        var equal = new ScrambleSettings(ScrambleCountMode.Random, Minimum: 20, Maximum: 20);
        Assert.Equal(20, equal.ChooseCount(random, 20));
        var fixedCount = new ScrambleSettings(ScrambleCountMode.Fixed, FixedCount: 40);
        Assert.Equal(40, fixedCount.ChooseCount(random, 40));
    }

    [Theory]
    [InlineData(0, 20)] [InlineData(20, 1001)] [InlineData(40, 10)]
    public void Invalid_random_ranges_are_rejected(int min, int max)
    {
        var settings = new ScrambleSettings(ScrambleCountMode.Random, Minimum: min, Maximum: max);
        Assert.ThrowsAny<ArgumentException>(() => settings.ChooseCount(new Random(1)));
    }

    [Fact]
    public void Bundled_guide_has_separate_lbl_and_cfop_steps()
    {
        var methods = SolvingGuide.Load();
        Assert.Equal(3, methods.Count);
        Assert.StartsWith("LBL", methods[0].Name);
        Assert.StartsWith("CFOP", methods[1].Name);
        Assert.Equal(7, methods[0].Sections.Count(section => Regex.IsMatch(section.Title, @"^\d단계")));
        Assert.Equal(4, methods[1].Sections.Count(section => Regex.IsMatch(section.Title, @"^\d단계")));
        Assert.All(methods.Take(2), method =>
        {
            Assert.Contains(method.Sections, section => section.Title == "그림과 회전 기호");
            Assert.Contains(method.Sections, section => section.Title == "프로그램 조작");
        });
        Assert.Contains("축소법", methods[2].Name);
        Assert.Equal(4, methods[2].Sections.Count(section => Regex.IsMatch(section.Title, @"^\d단계")));
    }

    [Fact]
    public void All_thirteen_document_diagrams_are_bundled_pngs()
    {
        var paths = Regex.Matches(SolvingGuide.ReadDocument(), @"!?\[[^\]]*\]\((img/[^)]+\.svg)\)")
            .Select(match => match.Groups[1].Value).Distinct().ToArray();
        Assert.Equal(13, paths.Length);
        foreach (string path in paths)
        {
            using var stream = SolvingGuide.OpenDiagram(path);
            Assert.True(stream.Length > 1000, path);
            byte[] signature = new byte[8];
            stream.ReadExactly(signature);
            Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, signature);
        }
    }

    private static void UndoAll(Cube3x3 cube, SolveController solver)
    {
        while (solver.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            solver.CommitHistoryUndo(axis, layer, clockwise);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        solver.NotifyComplete(cube);
    }
}
