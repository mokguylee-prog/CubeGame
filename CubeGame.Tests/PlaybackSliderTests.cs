using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    [Fact]
    public Task Slider_thumb_first_last_and_step_buttons_move_the_cube_without_refresh_feedback() => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN();
        var initial = CubeVerifier.Clone(cube);
        var solver = new SolveController();
        solver.QueueFromNotation(string.Join(' ', Enumerable.Repeat("R U F' L", 25)), cube);
        solver.StopSolving();
        var moves = RubikNotation.Parse(solver.SolutionNotation);
        var requested = new List<int>();
        PlaybackBanner? banner = null;
        void Seek(int position)
        {
            requested.Add(position);
            Assert.True(solver.RequestPlaybackSeek(position, cube));
            Assert.True(solver.TryApplyPlaybackSeek(cube));
            banner!.Refresh(solver);
        }
        void Step(int direction)
        {
            Assert.True(solver.RequestPlaybackStep(direction, cube));
            Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
            bool undo = solver.ConsumeHistoryOnCommit;
            cube.RotateLayer(axis, layer, cw);
            if (undo) solver.CommitHistoryUndo(axis, layer, cw);
            else solver.RecordMove(axis, layer, cw, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
            banner!.Refresh(solver);
        }
        banner = new PlaybackBanner(300, () => Step(-1), () => Step(1), Seek);
        using var host = new TestHost(banner, 900);
        var window = host.Window; window.Width = 1160;
        banner.Refresh(solver);
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var slider = banner.GetVisualDescendants().OfType<Slider>().Single(s => global::Avalonia.Automation.AutomationProperties.GetName(s) == "수순 위치");
        Assert.Equal(100, slider.Maximum); Assert.Equal(0, slider.Value);
        Assert.True(slider.IsSnapToTickEnabled); Assert.Empty(requested);
        var thumb = slider.GetVisualDescendants().OfType<Thumb>().Single();
        var from = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        var track = slider.GetVisualDescendants().OfType<Track>().Single();
        var to = new Point(from.X + (track.Bounds.Width - thumb.Bounds.Width) / 2, from.Y);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Assert.InRange(solver.PlaybackPosition, 49, 51);
        Assert.Equal(solver.PlaybackPosition, (int)slider.Value);
        Assert.NotEmpty(requested);
        AssertCube();

        void Click(string text)
        {
            window.UpdateLayout();
            var button = banner.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, text));
            Assert.True(button.IsEnabled);
            var point = ButtonCenter(button, window);
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            AssertCube();
        }
        Click("마지막으로"); Assert.Equal(100, solver.PlaybackPosition);
        Click("처음으로"); Assert.Equal(0, solver.PlaybackPosition);
        Click("다음 ▶"); Assert.Equal(1, solver.PlaybackPosition);
        Click("◀ 이전"); Assert.Equal(0, solver.PlaybackPosition);
        Assert.True(solver.ProcessSolution(cube)); banner.Refresh(solver); window.UpdateLayout();
        var grab = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        window.MouseDown(grab, MouseButton.Left); window.MouseUp(grab, MouseButton.Left);
        Assert.False(solver.IsRunning); Assert.False(solver.HasPending);
        Assert.Equal(0, solver.PlaybackPosition); AssertCube();
        int calls = requested.Count;
        banner.Refresh(solver); banner.Refresh(solver);
        Assert.Equal(calls, requested.Count);
        banner.Refresh(solver, externalBusy: true);
        Assert.False(slider.IsEnabled);
        // 재생 속도는 재생 중에도 바꿀 수 있으므로 속도 슬라이더의 내부 버튼은 제외합니다.
        var speed = banner.GetVisualDescendants().OfType<Slider>().Single(s => global::Avalonia.Automation.AutomationProperties.GetName(s) == "재생 속도");
        Assert.All(banner.GetVisualDescendants().OfType<Button>().Where(b => !b.GetVisualAncestors().Contains(speed)),
            button => Assert.False(button.IsEffectivelyEnabled));
        slider.Value = 10;
        Assert.Equal(calls, requested.Count);
        banner.Refresh(solver);
        Assert.Equal(0, slider.Value); Assert.Equal(calls, requested.Count);
        AssertCube();

        void AssertCube()
        {
            var expected = CubeVerifier.Clone(initial);
            foreach (var move in moves.Take(solver.PlaybackPosition)) expected.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            Assert.Equal(CubeStateCodec.Fingerprint(expected), CubeStateCodec.Fingerprint(cube));
        }
    }, CancellationToken.None);
}
