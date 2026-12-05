using System.Text.Json.Nodes;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class CubeNotationTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void View_selection_applies_the_matching_holding_frame_and_preserves_cube_and_zoom(int size)
    {
        foreach (var axis in Enum.GetValues<LayerAxis>())
        {
            var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
            foreach (int layer in cube.Layers) cube.RotateLayer(axis, layer, true);
            var renderer = new CubeRenderer(); renderer.ZoomByWheel(4);
            var reference = new CubeNotationReference();
            string original = CubeStateCodec.Fingerprint(cube); float zoom = renderer.Zoom;
            foreach (var preset in new[] { CubeViewPreset.GreenFront, CubeViewPreset.GreenRed, CubeViewPreset.Reference })
            {
                Assert.True(reference.TryApplyViewPreset(preset, cube, renderer));
                Assert.Equal(preset != CubeViewPreset.Reference, reference.Enabled);
                Assert.Same(reference.ActiveFrame, renderer.NotationFrame);
                if (reference.Enabled)
                {
                    var colors = CubeStateCodec.CaptureFaces(reference.ActiveFrame.Reorient(cube));
                    Assert.All(colors["F"], c => Assert.Equal('G', c));
                    Assert.All(colors["R"], c => Assert.Equal('R', c));
                    Assert.All(colors["U"], c => Assert.Equal('W', c));
                    Assert.Equal("Front", renderer.GetFrontFaceName());
                }
                else
                {
                    // 시점 초기화도 현재 센터색 기준으로 흰색 U·주황 F·녹색 R을 맞춥니다(전체 회전 후에도).
                    var colors = CubeStateCodec.CaptureFaces(reference.ActiveFrame.Reorient(cube));
                    Assert.All(colors["U"], c => Assert.Equal('W', c));
                    Assert.All(colors["F"], c => Assert.Equal('O', c));
                    Assert.All(colors["R"], c => Assert.Equal('G', c));
                    Assert.Equal("Front", renderer.GetFrontFaceName());
                }
                Assert.Equal(original, CubeStateCodec.Fingerprint(cube));
                Assert.Equal(zoom, renderer.Zoom);
            }
        }
    }

    [Fact]
    public void Unresolved_green_view_preserves_the_previous_view_and_reference_atomically()
    {
        var cube = new CubeNxN(4); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
        Assert.True(reference.TryApplyViewPreset(CubeViewPreset.GreenFront, cube, renderer));
        var frame = reference.ActiveFrame; var view = renderer.CaptureView();
        cube.RotateLayer(LayerAxis.X, cube.Layers[1], true);
        string colors = CubeStateCodec.Fingerprint(cube);
        Assert.False(reference.TryApplyViewPreset(CubeViewPreset.GreenRed, cube, renderer));
        Assert.Same(frame, reference.ActiveFrame); Assert.Same(frame, renderer.NotationFrame);
        Assert.Equal(view.Xz, renderer.CaptureView().Xz); Assert.Equal(view.Yz, renderer.CaptureView().Yz);
        Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
        Assert.True(reference.TryApplyViewPreset(CubeViewPreset.Reference, cube, renderer));
        Assert.Same(CubeNotationFrame.Identity, reference.ActiveFrame);
        Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void View_changes_during_playback_keep_raw_moves_and_cursor_and_follow_current_green_centers(int size)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
        var solver = new SolveController(); solver.SetCubeSize(size);
        string notation = size == 4 ? "R2' F' U2 L" : "M R2' F' E U2 S";
        solver.QueueFromNotation(notation, cube);
        int index = 0;
        while (solver.HasPending)
        {
            var preset = (CubeViewPreset)(index % 3);
            int position = solver.PlaybackPosition;
            Assert.True(reference.TryApplyViewPreset(preset, cube, renderer));
            Assert.Equal(position, solver.PlaybackPosition);
            Assert.True(solver.IsRunning);
            if (reference.Enabled)
            {
                var colors = CubeStateCodec.CaptureFaces(reference.ActiveFrame.Reorient(cube));
                int center = size / 2 * size + size / 2;
                Assert.Equal('G', colors["F"][center]); Assert.Equal('W', colors["U"][center]);
                Assert.Equal("Front", renderer.GetFrontFaceName());
            }
            var physical = reference.ActiveFrame.Reorient(cube);
            Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool clockwise));
            var move = reference.ActiveFrame.ToDisplay(new RubikNotation.Move(axis, layer, clockwise));
            physical.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            cube.RotateLayer(axis, layer, clockwise);
            solver.RecordMove(axis, layer, clockwise, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
            Assert.Equal(CubeStateCodec.Fingerprint(physical), CubeStateCodec.Fingerprint(reference.ActiveFrame.Reorient(cube)));
            Assert.Equal(notation, solver.SolutionNotation);
            Assert.True(reference.ActiveFrame.TryModelNotation(reference.ActiveFrame.DisplayNotation(notation, size), size, out var input, out _));
            Assert.Equal(RubikNotation.Parse(notation, size), RubikNotation.Parse(input, size));
            index++;
        }
        Assert.Equal(solver.SolutionTurnCount, index);
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void All_slices_and_directions_match_physical_rotations_in_all_24_holding_frames(int size)
    {
        var orientations = new Queue<CubeNxN>();
        orientations.Enqueue(new CubeNxN(size));
        var seen = new HashSet<string>();
        while (orientations.TryDequeue(out var orientation))
        {
            if (!seen.Add(CubeStateCodec.Fingerprint(orientation))) continue;
            var frame = Assert.IsType<CubeNotationFrame>(CubeNotationFrame.GreenFront(orientation));
            var cube = CubeVerifier.Clone(orientation);
            Scramble(cube, 119 + size);
            foreach (var axis in Enum.GetValues<LayerAxis>())
            foreach (int layer in cube.Layers)
            foreach (bool clockwise in new[] { true, false })
            {
                var raw = new RubikNotation.Move(axis, layer, clockwise);
                var displayed = frame.ToDisplay(raw);
                Assert.Equal(raw, frame.ToModel(displayed));
                var expected = CubeVerifier.Clone(cube);
                expected.RotateLayer(axis, layer, clockwise);
                var physical = frame.Reorient(cube);
                physical.RotateLayer(displayed.Axis, displayed.Layer, displayed.Clockwise);
                Assert.Equal(CubeStateCodec.Fingerprint(frame.Reorient(expected)), CubeStateCodec.Fingerprint(physical));
            }
            foreach (var axis in Enum.GetValues<LayerAxis>())
            {
                var next = CubeVerifier.Clone(orientation);
                foreach (int layer in next.Layers) next.RotateLayer(axis, layer, true);
                orientations.Enqueue(next);
            }
        }
        Assert.Equal(24, seen.Count);
    }

    [Theory]
    [InlineData(3, "R F B L U D M E S R2'", "F L R B U D S' E M F2'")]
    [InlineData(4, "2R 2F' 2B2 2L2' R2'", "2F 2L' 2R2 2B2' F2'")]
    [InlineData(5, "2R' 2F2' M2 E' S2'", "2F' 2L2' S2' E' M2'")]
    public void Notation_preserves_inner_depth_half_turn_direction_and_quarter_turn_spans(int size, string source, string expected)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var frame = CubeNotationFrame.GreenFront(cube)!;
        string displayed = frame.DisplayNotation(source, size);
        Assert.Equal(expected, displayed);
        Assert.True(frame.TryModelNotation(displayed, size, out string raw, out _));
        Assert.Equal(RubikNotation.Parse(source, size), RubikNotation.Parse(raw, size));
        Assert.Equal(RubikNotation.TokenSpans(source, size).Select(s => s.TurnCount),
            RubikNotation.TokenSpans(displayed, size).Select(s => s.TurnCount));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Translated_lbl_solution_solves_an_independent_green_front_cube_at_every_playback_prefix(int size)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var reference = new CubeNotationReference();
        Assert.True(reference.SetEnabled(true, cube));
        var frame = reference.ActiveFrame;
        Scramble(cube, 704 + size);
        var controller = new SolveController(dispatch: action => { action(); return Task.CompletedTask; }) { UseLblMode = true };
        controller.RequestSolve("", cube, frame);
        await controller.PreparationTask;
        Assert.Equal(PipelineStep.Ready, controller.Step);
        string displayed = frame.DisplayNotation(controller.SolutionNotation, size);
        var physical = frame.Reorient(cube);
        var turns = RubikNotation.Parse(displayed, size);
        Assert.Equal(controller.SolutionTurnCount, turns.Count);
        Assert.True(controller.ProcessSolution(cube));
        int index = 0;
        while (controller.TryDequeueNext(out var axis, out int layer, out bool clockwise))
        {
            cube.RotateLayer(axis, layer, clockwise);
            controller.RecordMove(axis, layer, clockwise, fromSolver: true);
            controller.NotifyPlaybackTurnCommitted(cube);
            var move = turns[index++];
            physical.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            Assert.Same(frame, controller.SolutionReferenceFrame);
            Assert.Equal(CubeStateCodec.Fingerprint(frame.Reorient(cube)), CubeStateCodec.Fingerprint(physical));
        }
        Assert.Equal(turns.Count, index);
        Assert.True(CubeVerifier.IsSolved(physical));
        Assert.True(CubeVerifier.IsSolved(cube));
        // Toggling after playback retains the starting frame, including center-moving reduction turns.
        Assert.True(reference.SetEnabled(false, cube));
        Assert.True(reference.SetEnabled(true, cube, controller.SolutionReferenceFrame));
        Assert.Equal(displayed, reference.ActiveFrame.DisplayNotation(controller.SolutionNotation, size));
    }

    [Fact]
    public void Reference_preference_round_trips_with_moved_centers_and_corrupt_frames_do_not_damage_cube()
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-notation-" + Guid.NewGuid());
        try
        {
            var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
            var reference = new CubeNotationReference(); Assert.True(reference.SetEnabled(true, cube));
            int[] axes = reference.Capture()!;
            cube.RotateLayer(LayerAxis.X, 0, true);
            string colors = CubeStateCodec.Fingerprint(cube);
            CubeStateStore.Save(cube, new CubeRenderer(), directory, notationReference: reference);
            var restored = new CubeNotationReference(); var loaded = new CubeNxN();
            Assert.True(CubeStateStore.Load(loaded, new CubeRenderer(), directory, notationReference: restored));
            Assert.True(restored.Enabled); Assert.Equal(axes, restored.Capture());
            Assert.Equal(colors, CubeStateCodec.Fingerprint(loaded));
            string path = Path.Combine(directory, "cube-state.json");
            var data = JsonNode.Parse(File.ReadAllText(path))!;
            data["GreenNotationFrame"] = new JsonArray(1, 0, 0, 0, 1, 0, 0, 0, -1); // reflection
            File.WriteAllText(path, data.ToJsonString());
            Assert.True(CubeStateStore.Load(loaded, new CubeRenderer(), directory, notationReference: restored));
            Assert.False(restored.Enabled);
            Assert.Equal(colors, CubeStateCodec.Fingerprint(loaded));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Unchecked_calculation_captures_source_frame_before_middle_turns_and_accepts_inverse_input()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var controller = new SolveController(); controller.QueueFromNotation("M R2' F'", cube);
        var source = controller.SolutionReferenceFrame!;
        Assert.True(controller.TryDequeueNext(out var axis, out int layer, out bool clockwise));
        cube.RotateLayer(axis, layer, clockwise); controller.NotifyPlaybackTurnCommitted(cube);
        controller.StopSolving();
        var reference = new CubeNotationReference();
        Assert.True(reference.SetEnabled(true, cube, controller.SolutionReferenceFrame));
        Assert.Equal(source.Capture(), reference.ActiveFrame.Capture());
        string display = source.DisplayNotation(controller.SolutionNotation);
        Assert.True(source.TryModelNotation(display, 3, out string input, out _));
        Assert.Equal(RubikNotation.Parse(controller.SolutionNotation), RubikNotation.Parse(input));
        Assert.NotEqual(source.Capture(), CubeNotationFrame.GreenFront(cube)!.Capture());
    }

    private static void Scramble(CubeNxN cube, int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < 30; i++)
            cube.RotateLayer((LayerAxis)random.Next(3), cube.Layers[random.Next(cube.Size)], random.Next(2) == 1);
    }
}
