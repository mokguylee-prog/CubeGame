using Avalonia;
using Avalonia.Automation;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using CubeGame.Avalonia;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;
using Vector3 = CubeGame.Avalonia.Vector3;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    private static void DrivePlayback(SolveController solver, CubeNxN cube, int limit = 1000)
    {
        for (int i = 0; i < limit && solver.IsRunning; i++)
        {
            if (!solver.TryDequeueNext(out var axis, out int layer, out bool cw))
            {
                if (!solver.HasPending) solver.NotifyComplete(cube);
                continue;
            }
            bool undo = solver.ConsumeHistoryOnCommit;
            cube.RotateLayer(axis, layer, cw);
            if (undo) solver.CommitHistoryUndo(axis, layer, cw);
            else solver.RecordMove(axis, layer, cw, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
    }

    [Fact]
    public void Reverse_playback_returns_to_the_source_state_and_forward_resumes_from_there()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        string initial = CubeStateCodec.Fingerprint(cube);
        var solver = new SolveController();
        solver.QueueFromNotation("R U F' L D2 B", cube);
        DrivePlayback(solver, cube);
        Assert.Equal(PipelineStep.Done, solver.Step);
        Assert.Equal(7, solver.PlaybackPosition);
        Assert.False(solver.CanPlayForward);
        Assert.True(solver.CanPlayBackward);
        string end = CubeStateCodec.Fingerprint(cube);

        Assert.True(solver.ProcessSolution(cube, -1));
        Assert.True(solver.IsReversePlayback);
        DrivePlayback(solver, cube);
        Assert.False(solver.IsRunning);
        Assert.Equal(PipelineStep.Ready, solver.Step);
        Assert.Equal(0, solver.PlaybackPosition);
        Assert.Equal(initial, CubeStateCodec.Fingerprint(cube));
        Assert.False(solver.CanPlayBackward);
        Assert.False(solver.ProcessSolution(cube, -1));

        Assert.True(solver.ProcessSolution(cube, 1));
        Assert.False(solver.IsReversePlayback);
        DrivePlayback(solver, cube);
        Assert.Equal(7, solver.PlaybackPosition);
        Assert.Equal(end, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public void Stopping_reverse_playback_keeps_the_position_and_history_matches_the_cube()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var solver = new SolveController();
        solver.QueueFromNotation("R U R' U'", cube);
        DrivePlayback(solver, cube);
        Assert.True(solver.ProcessSolution(cube, -1));
        for (int i = 0; i < 2; i++)
        {
            Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
            bool undo = solver.ConsumeHistoryOnCommit;
            cube.RotateLayer(axis, layer, cw);
            if (undo) solver.CommitHistoryUndo(axis, layer, cw);
            else solver.RecordMove(axis, layer, cw, fromSolver: true);
            solver.NotifyPlaybackTurnCommitted(cube);
        }
        solver.StopSolving();
        Assert.Equal(2, solver.PlaybackPosition);
        Assert.Equal(2, solver.HistoryCount);
        Assert.True(solver.CanPlayForward);
        Assert.True(solver.CanPlayBackward);
    }

    [Fact]
    public void History_solution_can_start_from_the_forward_button_before_any_playback()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        string solved = CubeStateCodec.Fingerprint(cube);
        var solver = new SolveController();
        foreach (var move in RubikNotation.Parse("R U F"))
        {
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            solver.RecordMove(move.Axis, move.Layer, move.Clockwise);
        }
        solver.SetMethod(SolveMethod.History);
        Assert.True(solver.CanPlayForward);
        Assert.True(solver.ProcessSolution(cube, 1));
        DrivePlayback(solver, cube);
        Assert.Equal(solved, CubeStateCodec.Fingerprint(cube));
        Assert.Equal(0, solver.HistoryCount);
    }

    [Theory]
    [InlineData(CubeViewPreset.GreenFront)]
    [InlineData(CubeViewPreset.GreenRed)]
    [InlineData(CubeViewPreset.Reference)]
    public void Upside_down_flip_swaps_white_and_yellow_keeps_the_front_and_returns_on_repeat(CubeViewPreset preset)
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        FaceDir Face(char code) => Enum.GetValues<FaceDir>().Single(f =>
            CubeFaceLayout.Sticker(cube, f, 1, 1).FaceColors[(int)f] == CubeColorScheme.Choices.Single(c => c.Code == code).Color);
        var renderer = new CubeRenderer();
        Assert.True(renderer.TrySetViewPreset(preset, cube));
        var before = renderer.CaptureView();
        var shown = renderer.MainStickerCenters(1600, 1100, cube);
        Assert.Contains(shown, p => p.Hit.Face == Face('W'));
        Assert.DoesNotContain(shown, p => p.Hit.Face == Face('Y'));
        var front = shown.GroupBy(p => p.Hit.Face).Where(g => g.Key != Face('W')).Select(g => g.Key).ToHashSet();

        void Flip()
        {
            int axis = renderer.UpsideDownFlipAxis();
            for (float left = MathF.PI; left > 0; left -= 0.13f) renderer.RotateAboutModelAxis(axis, MathF.Min(left, 0.13f));
        }
        Flip();
        var flipped = renderer.MainStickerCenters(1600, 1100, cube);
        var yellow = flipped.Where(p => p.Hit.Face == Face('Y')).ToArray();
        Assert.NotEmpty(yellow);
        Assert.DoesNotContain(flipped, p => p.Hit.Face == Face('W'));
        // Exactly one front face stays; the other side face is replaced by its opposite; yellow is above.
        FaceDir Opposite(FaceDir f) => f switch
        {
            FaceDir.Left => FaceDir.Right, FaceDir.Right => FaceDir.Left, FaceDir.Up => FaceDir.Down,
            FaceDir.Down => FaceDir.Up, FaceDir.Front => FaceDir.Back, _ => FaceDir.Front,
        };
        var faces = flipped.Select(p => p.Hit.Face).ToHashSet();
        var kept = Assert.Single(front, faces.Contains);
        Assert.Contains(Opposite(Assert.Single(front, f => f != kept)), faces);
        Assert.True(yellow.Average(p => p.Center.Y) < flipped.Where(p => p.Hit.Face == kept).Average(p => p.Center.Y));

        Flip();
        var after = renderer.CaptureView();
        Assert.Equal(before.Xx, after.Xx, 3); Assert.Equal(before.Yy, after.Yy, 3); Assert.Equal(before.Zz, after.Zz, 3);
        Assert.Equal(before.Xy, after.Xy, 3); Assert.Equal(before.Yz, after.Yz, 3); Assert.Equal(before.Zx, after.Zx, 3);
    }

    [Theory]
    [InlineData(CubeViewPreset.Reference, CubeViewPreset.GreenFront)]
    [InlineData(CubeViewPreset.Reference, CubeViewPreset.GreenRed)]
    [InlineData(CubeViewPreset.GreenFront, CubeViewPreset.Reference)]
    [InlineData(CubeViewPreset.GreenRed, CubeViewPreset.GreenFront)]
    public void View_preset_changes_rotate_smoothly_from_the_old_angle_and_save_the_destination(CubeViewPreset from, CubeViewPreset to)
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        Assert.True(renderer.TrySetViewPreset(from, cube));
        var start = renderer.ViewBasis;
        Assert.True(renderer.TrySetViewPreset(to, cube));
        var target = renderer.CaptureView();
        renderer.AnimateViewFrom(start);
        Assert.True(renderer.IsViewTransitioning);
        Assert.Equal(start, renderer.ViewBasis);              // 처음 프레임은 이전 각도 그대로
        Assert.Equal(target.Xz, renderer.CaptureView().Xz);   // 저장은 목적지
        Assert.Equal(target.Yx, renderer.CaptureView().Yx);

        float previousDistance = float.MaxValue;
        int ticks = 0;
        while (!renderer.AdvanceViewTransition(0.016f))
        {
            ticks++;
            var (x, y, z) = renderer.ViewBasis;
            // 중간 각도도 회전(직교·단위)이어야 큐브가 찌그러지지 않습니다.
            Assert.Equal(1, x.Length, 3); Assert.Equal(1, y.Length, 3); Assert.Equal(1, z.Length, 3);
            Assert.Equal(0, Vector3.Dot(x, y), 3); Assert.Equal(0, Vector3.Dot(y, z), 3);
            float distance = (x - new Vector3(target.Xx, target.Xy, target.Xz)).Length + (y - new Vector3(target.Yx, target.Yy, target.Yz)).Length;
            Assert.True(distance <= previousDistance + 1e-4f);
            previousDistance = distance;
        }
        Assert.InRange(ticks, 20, 40); // 약 0.45초
        Assert.False(renderer.IsViewTransitioning);
        var end = renderer.CaptureView();
        Assert.Equal(target.Xx, end.Xx, 4); Assert.Equal(target.Yy, end.Yy, 4); Assert.Equal(target.Zz, end.Zz, 4);
    }

    [Fact]
    public void Dragging_or_choosing_again_during_a_view_animation_finishes_it_cleanly()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        var start = renderer.ViewBasis;
        Assert.True(renderer.TrySetViewPreset(CubeViewPreset.GreenFront, cube));
        var target = renderer.ViewBasis;
        renderer.AnimateViewFrom(start);
        renderer.AdvanceViewTransition(0.1f);
        renderer.Rotate(0.01f, 0);
        Assert.False(renderer.IsViewTransitioning);
        Assert.Equal(target.X.RotateX(0.01f).X, renderer.ViewBasis.X.X, 4);
        renderer.AnimateViewFrom(renderer.ViewBasis); // same angle → no animation
        Assert.False(renderer.IsViewTransitioning);
    }

    [Fact]
    public void Cube_moves_beside_the_step_panel_only_when_they_would_overlap()
    {
        var area = CubeRenderer.LayoutArea(1160, 900);
        var cube = new Rect(436, 300, 300, 310);
        Assert.Equal((default(Vector), 1.0), CubeRenderer.AvoidObstacle(cube, area, null));
        Assert.Equal((default(Vector), 1.0), CubeRenderer.AvoidObstacle(cube, area, new Rect(860, 0, 10, 10)));

        // Default top-left panel: the cube keeps its size and moves down with room for the face buttons.
        var top = new Rect(310, 10, 380, 264);
        var (shift, scale) = CubeRenderer.AvoidObstacle(cube, area, top);
        Assert.Equal(1, scale);
        Assert.Equal(0, shift.X);
        Assert.True(shift.Y > 0);
        var moved = new Rect(cube.Position + shift, cube.Size);
        Assert.True(moved.Top - CubeRenderer.ButtonReserveY >= top.Bottom + CubeRenderer.ObstacleGap - 0.01);
        Assert.True(area.Contains(moved));

        // Panel dropped onto the middle: the cube goes to the largest free side, shrinking only as needed.
        var middle = new Rect(390, 330, 380, 264);
        (shift, scale) = CubeRenderer.AvoidObstacle(cube, area, middle);
        Assert.InRange(scale, 0.3, 0.999);
        var center = cube.Center + shift;
        var fitted = new Rect(center.X - cube.Width * scale / 2, center.Y - cube.Height * scale / 2, cube.Width * scale, cube.Height * scale);
        Assert.False(fitted.Inflate(new Thickness(CubeRenderer.ButtonReserveX, CubeRenderer.ButtonReserveY))
            .Intersects(middle.Inflate(CubeRenderer.ObstacleGap - 0.5)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Cube_position_and_face_buttons_stay_still_while_layers_turn_during_playback(int size)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer { Obstacle = new Rect(490, 10, 360, 264) }; // step panel at the board's top-right
        renderer.FaceButtonBounds(1160, 900, cube);
        renderer.SnapLayout(); // settle beside the panel first
        Assert.NotEqual(default, renderer.LayoutShift);
        var still = renderer.InspectionLayoutBounds(1160, 900, cube);
        var buttons = renderer.FaceButtonBounds(1160, 900, cube);
        var shift = renderer.LayoutShift;
        foreach (var axis in Enum.GetValues<LayerAxis>())
        foreach (int layer in new[] { cube.Layers[0], cube.Layers[^1] })
        foreach (float progress in new[] { 0.2f, 0.5f, 0.8f })
        {
            var turn = new LayerTurnAnimation(axis, layer, true);
            turn.Advance(progress);
            // The turning layer sticks out of the cube, but the layout uses the unturned cube.
            var during = renderer.InspectionLayoutBounds(1160, 900, cube, turn);
            Assert.Equal(still.Center.X, during.Center.X, 3); Assert.Equal(still.Center.Y, during.Center.Y, 3);
            renderer.AdvanceLayout(0.016f);
            Assert.Equal(shift, renderer.LayoutShift);
            var duringButtons = renderer.FaceButtonBounds(1160, 900, cube, turn);
            foreach (var (face, rect) in buttons) Assert.Equal(rect, duringButtons[face]);
        }
    }

    [Fact]
    public void Opening_a_hidden_face_keeps_its_close_button_where_it_was_pressed()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        var before = renderer.FaceButtonBounds(1160, 900, cube);
        var body = renderer.InspectionBodyBounds(1160, 900, cube);
        foreach (var (face, pressed) in before)
        {
            if (pressed.Bottom < body.Top || pressed.Top > body.Bottom) continue; // side buttons only
            // Side buttons sit a little below the cube's middle.
            Assert.True(pressed.Center.Y > body.Center.Y);
            renderer.TogglePeek(face);
            for (int i = 0; i < 80; i++) renderer.AdvancePeek(0.016f);
            renderer.FaceButtonBounds(1160, 900, cube);
            var close = renderer.FaceButtonBounds(1160, 900, cube)[face];
            Assert.Equal(pressed.X, close.X, 1);
            Assert.InRange(Math.Abs(close.Y - pressed.Y), 0, 110);
            Assert.False(close.Intersects(renderer.InspectionFaceBounds(1160, 900, cube)));
            renderer.ClosePeek();
            renderer.FaceButtonBounds(1160, 900, cube);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Reference_view_frame_follows_moved_centers_and_survives_save_and_load(int size)
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-reference-" + Guid.NewGuid());
        try
        {
            var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
            // Move the centers: the whole cube turned so white ends up at the back (as in a real saved state).
            foreach (int layer in cube.Layers) cube.RotateLayer(LayerAxis.X, layer, true);
            var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
            Assert.True(reference.TryApplyViewPreset(CubeViewPreset.Reference, cube, renderer));
            Assert.False(reference.ActiveFrame.IsIdentity);
            Assert.All(CubeStateCodec.CaptureFaces(reference.ActiveFrame.Reorient(cube))["U"], c => Assert.Equal('W', c));
            CubeStateStore.Save(cube, renderer, directory, notationReference: reference);

            var loaded = new CubeNxN(size); var loadedReference = new CubeNotationReference();
            Assert.True(CubeStateStore.Load(loaded, new CubeRenderer(), directory, notationReference: loadedReference));
            Assert.Equal(CubeViewPreset.Reference, loadedReference.ViewPreset);
            Assert.Equal(reference.ActiveFrame.Capture(), loadedReference.ActiveFrame.Capture());

            // Standard centers keep the exact fixed-axis frame (the identity instance).
            var standard = new CubeNxN(size); CubeColorScheme.ResetForPlay(standard);
            Assert.True(reference.TryApplyViewPreset(CubeViewPreset.Reference, standard, renderer));
            Assert.Same(CubeNotationFrame.Identity, reference.ActiveFrame);
            Assert.Equal(new CubeRenderer().CaptureView().Xz, renderer.CaptureView().Xz);
        }
        finally { try { Directory.Delete(directory, true); } catch { } }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Json_export_round_trips_cubies_state_code_view_and_reference(int size)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        foreach (var move in ScrambleSettings.CreateMoves(25, new Random(size), size))
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var renderer = new CubeRenderer(); renderer.Rotate(0.4f, -0.9f); renderer.ZoomByWheel(2);
        var reference = new CubeNotationReference();
        string json = CubeStateStore.Serialize(cube, renderer, notationReference: reference);
        Assert.Contains("\"StateCode\"", json);
        Assert.Equal(size, CubeStateStore.ReadSize(json));

        var loaded = new CubeNxN(size); var loadedRenderer = new CubeRenderer(); var loadedReference = new CubeNotationReference();
        Assert.True(CubeStateStore.Import(json, loaded, loadedRenderer, notationReference: loadedReference));
        Assert.Equal(CubeStateCodec.Fingerprint(cube), CubeStateCodec.Fingerprint(loaded));
        Assert.Equal(renderer.CaptureView().Xz, loadedRenderer.CaptureView().Xz);
        Assert.Equal(renderer.Zoom, loadedRenderer.Zoom);
        Assert.Equal(reference.ViewPreset, loadedReference.ViewPreset);
    }

    [Fact]
    public void Json_state_code_alone_is_accepted_and_bad_files_never_change_the_cube()
    {
        var source = new CubeNxN(); CubeColorScheme.ResetForPlay(source);
        foreach (var move in RubikNotation.Parse("R U2 F' L")) source.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        var faces = CubeStateCodec.CaptureFaces(source);
        string codeOnly = System.Text.Json.JsonSerializer.Serialize(new { Size = 3, StateCode = faces });

        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        Assert.False(CubeStateStore.Import(codeOnly, cube, new CubeRenderer()));
        Assert.Equal(CubeStateCodec.Fingerprint(source), CubeStateCodec.Fingerprint(cube));

        string before = CubeStateCodec.Fingerprint(cube);
        var broken = new Dictionary<string, string>(faces) { ["U"] = "WWWWWWWWY" };
        foreach (string bad in new[]
        {
            "{ not json", "{\"Size\": 7}", "{\"Size\": 3}",
            System.Text.Json.JsonSerializer.Serialize(new { Size = 3, StateCode = broken }),
            System.Text.Json.JsonSerializer.Serialize(new { Size = 4, StateCode = faces }),
        })
        {
            Assert.ThrowsAny<Exception>(() => CubeStateStore.Import(bad, cube, new CubeRenderer()));
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        }

        // Cubies and StateCode that describe different cubes are rejected rather than silently picking one.
        var other = new CubeNxN(); CubeColorScheme.ResetForPlay(other);
        string exported = CubeStateStore.Serialize(other, new CubeRenderer());
        var node = System.Text.Json.Nodes.JsonNode.Parse(exported)!;
        node["StateCode"] = System.Text.Json.Nodes.JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(faces));
        Assert.Throws<ArgumentException>(() => CubeStateStore.Import(node.ToJsonString(), cube, new CubeRenderer()));
        Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
    }

    [Fact]
    public Task Clicking_a_move_in_the_solution_text_jumps_to_just_after_that_move() => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var initial = CubeVerifier.Clone(cube);
        var solver = new SolveController();
        solver.QueueFromNotation("R U2 F' L", cube); // turns: R=0, U2=1..2, F'=3, L=4
        solver.StopSolving();
        var moves = RubikNotation.Parse(solver.SolutionNotation);
        var requested = new List<int>();
        CubeSolvePanel? panel = null;
        panel = new CubeSolvePanel(solver, new LocalModelSetup(), () => { }, _ => Task.FromResult(true), _ => Task.FromResult(true),
            seek: position =>
            {
                requested.Add(position);
                Assert.True(solver.RequestPlaybackSeek(position, cube));
                Assert.True(solver.TryApplyPlaybackSeek(cube));
            });
        using var host = new TestHost(panel, 900);
        panel.Refresh();
        var text = panel.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text == "R U2 F' L");

        void AssertAt(int position)
        {
            var expected = CubeVerifier.Clone(initial);
            foreach (var move in moves.Take(position)) expected.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            Assert.Equal(CubeStateCodec.Fingerprint(expected), CubeStateCodec.Fingerprint(cube));
            Assert.Equal(position, solver.PlaybackPosition);
        }
        Assert.True(panel.SeekToCaret("R U2 F".Length)); AssertAt(4);   // inside F' → after F'
        Assert.Equal("F'", text.SelectedText);                           // the clicked move is highlighted
        Assert.True(panel.SeekToCaret(3)); AssertAt(3);                  // U2 → after both quarter turns
        Assert.True(panel.SeekToCaret(0)); AssertAt(1);                  // first move
        Assert.True(panel.SeekToCaret(0)); AssertAt(1);                  // same move again keeps its highlight
        Assert.Equal("R", text.SelectedText);
        Assert.Equal(new[] { 4, 3, 1, 1 }, requested);

        // Real mouse click on the last move.
        var presenter = text.GetVisualDescendants().OfType<global::Avalonia.Controls.Presenters.TextPresenter>().Single();
        var glyph = presenter.TextLayout.HitTestTextPosition(text.Text!.Length - 1);
        var point = presenter.TranslatePoint(glyph.Center, host.Window)!.Value;
        host.Window.MouseDown(point, global::Avalonia.Input.MouseButton.Left);
        host.Window.MouseUp(point, global::Avalonia.Input.MouseButton.Left);
        AssertAt(5);
        Assert.Equal("L", text.SelectedText);
    }, CancellationToken.None);

    [Fact]
    public Task Json_buttons_save_and_load_one_fixed_file_without_a_dialog() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-fixed-json-" + Guid.NewGuid());
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var window = new MainWindow(directory);
        try
        {
            window.Show(); window.UpdateLayout();
            string fixedPath = Path.Combine(directory, CubeStateStore.SavedJsonFileName);
            Assert.Equal(fixedPath, window.SavedJsonPath);
            string StateCode() => window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text?.StartsWith("U:") == true).Text!;
            string solved = StateCode();

            // Nothing saved yet: loading reports it and leaves the cube alone.
            Assert.False(window.LoadStateJson());
            Assert.Equal(solved, StateCode());

            // Save a scrambled 3x3 to the fixed file via the actual button.
            var scrambled = new CubeNxN(); CubeColorScheme.ResetForPlay(scrambled);
            foreach (var move in RubikNotation.Parse("R U F' L2 D")) scrambled.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            Assert.True(window.ImportStateJson(CubeStateStore.Serialize(scrambled, new CubeRenderer())));
            string saved = StateCode();
            window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "JSON 저장"))
                .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(File.Exists(fixedPath));
            Assert.Equal(CubeStateCodec.Fingerprint(scrambled), CubeStateCodec.Fingerprint(LoadFixed(fixedPath)));

            // Change the cube (even its size), then the load button brings back the saved state.
            var other = new CubeNxN(4); CubeColorScheme.ResetForPlay(other);
            Assert.True(window.ImportStateJson(CubeStateStore.Serialize(other, new CubeRenderer())));
            Assert.NotEqual(saved, StateCode());
            window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "JSON 불러오기"))
                .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(saved, StateCode());
            Assert.Contains("3×3", window.Title);
        }
        finally
        {
            window.Close();
            try { Directory.Delete(directory, true); } catch { }
        }

        static CubeNxN LoadFixed(string path)
        {
            var cube = new CubeNxN();
            CubeStateStore.Import(File.ReadAllText(path), cube, new CubeRenderer());
            return cube;
        }
    }, CancellationToken.None);

    [Fact]
    public Task Window_imports_a_different_size_json_and_saves_it_as_the_current_cube() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-json-import-" + Guid.NewGuid());
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var source = new CubeNxN(4); CubeColorScheme.ResetForPlay(source);
        foreach (var move in ScrambleSettings.CreateMoves(15, new Random(4), 4)) source.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        string json = CubeStateStore.Serialize(source, new CubeRenderer());
        var window = new MainWindow(directory);
        try
        {
            window.Show(); window.UpdateLayout();
            Assert.False(window.ImportStateJson("{\"Size\": 3}"));
            Assert.True(window.ImportStateJson(json, "test.json"));
            var saved = new CubeNxN(4);
            Assert.True(CubeStateStore.Load(saved, new CubeRenderer(), directory));
            Assert.Equal(CubeStateCodec.Fingerprint(source), CubeStateCodec.Fingerprint(saved));
            Assert.Contains("4×4", window.Title);

            var views = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single();
            Assert.Single(views.GetVisualDescendants().OfType<Button>(), b => AutomationProperties.GetName(b) == "180° 반전 보기");
            var step = window.GetVisualDescendants().OfType<PlaybackBanner>().Single();
            Assert.Contains(step.GetVisualDescendants().OfType<Slider>(), s => AutomationProperties.GetName(s) == "재생 속도");
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<CubeSolvePanel>().Single()
                .GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "처리") || Equals(b.Content, "중지"));
        }
        finally
        {
            window.Close();
            try { Directory.Delete(directory, true); } catch { }
        }
    }, CancellationToken.None);

    [Fact]
    public Task Step_panel_starts_at_the_board_top_right_and_reopens_where_it_was_saved() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-step-position-" + Guid.NewGuid());
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        PlaybackBanner Open(out MainWindow window)
        {
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            return window.GetVisualDescendants().OfType<PlaybackBanner>().Single();
        }
        try
        {
            var first = Open(out var window);
            double boardRight = window.Bounds.Width - 300;
            Assert.Equal(boardRight - first.Width - PlaybackBanner.BoardInset, first.Location.X, 1);
            Assert.Equal(PlaybackBanner.BoardInset, first.Location.Y, 1);
            window.Close();

            // A drag saves the spot; the next launch shows the panel there again.
            UiSettingsStore.Save(new UiSettingsStore.UiSettings { StepPanelX = 420, StepPanelY = 180, PlaybackSpeed = 2 }, directory);
            var reopened = Open(out window);
            Assert.Equal(new Point(420, 180), reopened.Location);
            Assert.Equal(2, reopened.Speed);
            window.Close();
        }
        finally { try { Directory.Delete(directory, true); } catch { } }
    }, CancellationToken.None);

    [Fact]
    public Task Playback_speed_is_saved_and_restored_on_the_next_launch_even_after_the_panel_appears() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-speed-" + Guid.NewGuid());
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        try
        {
            // First launch: change the speed on the panel; it is written immediately.
            var window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            var slider = window.GetVisualDescendants().OfType<PlaybackBanner>().Single()
                .GetVisualDescendants().OfType<Slider>().Single(s => AutomationProperties.GetName(s) == "재생 속도");
            slider.Value = Array.IndexOf(PlaybackBanner.SpeedSteps, 0.75);
            Assert.Equal(0.75, UiSettingsStore.Load(directory).PlaybackSpeed);
            window.Close();

            // Next launch: the panel starts at 0.75 and showing/templating it does not reset or overwrite the value.
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            var banner = window.GetVisualDescendants().OfType<PlaybackBanner>().Single();
            Assert.Equal(0.75, banner.Speed);
            var solver = (SolveController)typeof(MainWindow).GetField("_solver",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
            var cube = (CubeNxN)typeof(MainWindow).GetField("_cube",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
            solver.QueueFromNotation("R U", cube); solver.StopSolving();
            banner.Refresh(solver);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            Assert.True(banner.IsVisible);
            Assert.Equal(0.75, banner.Speed);
            window.Close();
            Assert.Equal(0.75, UiSettingsStore.Load(directory).PlaybackSpeed);
        }
        finally { try { Directory.Delete(directory, true); } catch { } }
    }, CancellationToken.None);

    [Fact]
    public Task Saved_step_panel_position_survives_a_temporarily_smaller_window() => session.Session.Dispatch(() =>
    {
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var banner = new PlaybackBanner(300, () => { }, () => { }, _ => { }, location: new Point(420, 300));
        var grid = new Grid(); grid.Children.Add(banner);
        var window = new Window { Width = 1160, Height = 900, Content = grid };
        window.Show(); window.UpdateLayout();
        try
        {
            Assert.Equal(new Point(420, 300), banner.Location);
            grid.Width = 1000; grid.Height = 500; window.UpdateLayout();
            Assert.NotEqual(new Point(420, 300), banner.Location); // clamped while small
            grid.Width = double.NaN; grid.Height = double.NaN; window.UpdateLayout();
            Assert.Equal(new Point(420, 300), banner.Location);   // saved spot comes back
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Step_panel_speed_slider_reports_discrete_speeds_and_stays_inside_the_cube_area() => session.Session.Dispatch(() =>
    {
        double reported = 0;
        var banner = new PlaybackBanner(300, () => { }, () => { }, _ => { }, speedChanged: speed => reported = speed,
            location: new global::Avalonia.Point(5000, 5000), speed: 2);
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var window = new Window { Width = 1160, Height = 900, Content = banner };
        window.Show(); window.UpdateLayout();
        try
        {
        Assert.Equal(2, banner.Speed);
        var speedSlider = banner.GetVisualDescendants().OfType<Slider>().Single(s => AutomationProperties.GetName(s) == "재생 속도");
        speedSlider.Value = 0;
        Assert.Equal(0.25, reported);
        speedSlider.Value = PlaybackBanner.SpeedSteps.Length - 1;
        Assert.Equal(4, reported);
        banner.MoveTo(new global::Avalonia.Point(5000, 5000));
        Assert.InRange(banner.Location.X, 300, 1160 - 300 - banner.Width);
        banner.MoveTo(new global::Avalonia.Point(-50, -50));
        Assert.Equal(300, banner.Location.X);
        Assert.Equal(0, banner.Location.Y);
        // A saved position below the window is pulled back inside once the panel has a real size.
        var solver = new SolveController();
        solver.QueueFromNotation("R U", new CubeNxN());
        banner.MoveTo(new global::Avalonia.Point(400, 5000));
        banner.Refresh(solver);
        Assert.True(banner.IsVisible);
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
        Assert.True(banner.Bounds.Height > 0, $"{banner.Bounds} {banner.Location}");
        Assert.InRange(banner.Location.Y, 0, 900 - banner.Bounds.Height + 0.5);
        }
        finally { window.Close(); }
    }, CancellationToken.None);
}
