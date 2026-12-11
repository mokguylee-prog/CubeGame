using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public sealed class LayerControlTestSession : IDisposable
{
    public HeadlessUnitTestSession Session { get; } = HeadlessUnitTestSession.StartNew(typeof(LayerControlTestSession));

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>()
        .UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    public void Dispose() => Session.Dispose();
}

public partial class LayerControlTests(LayerControlTestSession session) : IClassFixture<LayerControlTestSession>
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Green_reference_buttons_send_actual_matching_slices_and_reverse_turns(int size) => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var frame = CubeNotationFrame.GreenFront(cube)!;
        var selected = new List<RubikNotation.Move>();
        var panel = new LayerControlPanel(selected.Add) { Margin = default };
        panel.Refresh(size, false); panel.SetNotationReference(frame);
        using var host = new TestHost(panel);
        var window = host.Window;
        try
        {
            var buttons = panel.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(3 * size, buttons.Length);
            foreach (var button in buttons)
            {
                var displayed = Assert.Single(RubikNotation.Parse((string)button.Content!, size));
                var point = ButtonCenter(button, window);
                window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
                Assert.Equal(frame.ToModel(displayed), selected.Last());
                window.MouseDown(point, MouseButton.Right); window.MouseUp(point, MouseButton.Right);
                Assert.Equal(frame.ToModel(displayed with { Clockwise = !displayed.Clockwise }), selected.Last());
            }
            Assert.Equal(6 * size, selected.Count);
            panel.SetNotationReference(CubeNotationFrame.Identity);
            var front = buttons.Single(b => Equals(b.Content, "F"));
            window.MouseDown(ButtonCenter(front, window), MouseButton.Left);
            window.MouseUp(ButtonCenter(front, window), MouseButton.Left);
            Assert.Equal(RubikNotation.Parse("F", size)[0], selected.Last());
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task View_buttons_translate_visible_and_copied_solution_and_keep_yellow_half_turn_highlights() => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var solver = new SolveController(); solver.QueueFromNotation("R2' M F'", cube); solver.StopSolving();
        var reference = new CubeNotationReference();
        string? copied = null;
        var panel = new CubeSolvePanel(solver, new LocalModelSetup(), () => { },
            _ => Task.FromResult(true), text => { copied = text; return Task.FromResult(true); });
        var renderer = new CubeRenderer();
        var views = new ViewPresetPanel(preset =>
        {
            Assert.True(reference.TryApplyViewPreset(preset, cube, renderer));
            panel.SetNotationReference(reference.ActiveFrame, reference.Enabled);
        });
        void Select(CubeViewPreset preset) => views.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Tag, preset))
            .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        panel.HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Left;
        panel.Margin = default;
        using var host = new TestHost(panel, 900);
        var window = host.Window;
        try
        {
            window.UpdateLayout();
            Assert.Empty(panel.GetVisualDescendants().OfType<CheckBox>());
            Select(CubeViewPreset.GreenFront);
            Assert.True(reference.Enabled);
            var solution = panel.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text == "F2' S' L'");
            var copyButtons = panel.GetVisualDescendants().OfType<Button>().Where(b => Equals(b.Content, "복사")).ToArray();
            var copySolution = copyButtons.Last();
            copySolution.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(solution.Text, copied);
            Assert.Equal("R2' M F'", solver.SolutionNotation);
            Assert.True(solver.RequestPlaybackStep(1, cube, reference.GreenFrame));
            Assert.True(solver.TryDequeueNext(out var axis, out int layer, out bool cw));
            panel.Refresh();
            Assert.Equal("F2'", solution.SelectedText);
            Assert.Equal(global::Avalonia.Media.Brushes.Yellow, solution.SelectionBrush);
            cube.RotateLayer(axis, layer, cw); solver.NotifyPlaybackTurnCommitted(cube);
            Assert.True(solver.RequestPlaybackStep(1, cube, reference.GreenFrame));
            Assert.True(solver.TryDequeueNext(out _, out _, out _));
            panel.Refresh(); Assert.Equal("F2'", solution.SelectedText);
            Select(CubeViewPreset.Reference);
            Assert.Equal("R2'", solution.SelectedText);
            Select(CubeViewPreset.GreenFront);
            Assert.Equal("F2'", solution.SelectedText);
            solver.StopSolving();
            // Finish the in-flight turn, then switch notation without losing the prepared sequence.
            var second = RubikNotation.Parse("R'")[0]; cube.RotateLayer(second.Axis, second.Layer, second.Clockwise);
            solver.NotifyPlaybackTurnCommitted(cube); panel.Refresh();
            Select(CubeViewPreset.Reference);
            Assert.False(reference.Enabled); Assert.Equal(solver.SolutionNotation, solution.Text);
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Two_view_presets_and_the_relocated_flip_apply_without_changing_colors() => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer(); renderer.ZoomByWheel(3);
        string colors = CubeStateCodec.Fingerprint(cube); float zoom = renderer.Zoom;
        var chosen = new List<CubeViewPreset>();
        var reference = new CubeNotationReference();
        int flips = 0;
        var panel = new ViewPresetPanel(p => { Assert.True(reference.TryApplyViewPreset(p, cube, renderer)); chosen.Add(p); }, () => flips++);
        var window = new Window { Width = 1160, Height = 900, Content = panel };
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        window.Show();
        try
        {
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var all = panel.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(3, all.Length);
            Assert.DoesNotContain(all, button => button.Tag is CubeViewPreset.GreenRed);
            var flip = all.Single(b => b.Tag is null);
            var flipPoint = ButtonCenter(flip, window);
            window.MouseDown(flipPoint, MouseButton.Left); window.MouseUp(flipPoint, MouseButton.Left);
            Assert.Equal(1, flips);
            Assert.Empty(chosen); // 위아래 바꿈은 보기 기준(표기)을 바꾸지 않습니다.
            var buttons = all.Where(b => b.Tag is CubeViewPreset).ToArray();
            Assert.Equal(2, buttons.Length);
            foreach (var button in buttons)
            {
                var point = ButtonCenter(button, window);
                window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
                Assert.Equal((CubeViewPreset)button.Tag!, chosen.Last());
                Assert.Equal(chosen.Last() != CubeViewPreset.Reference, reference.Enabled);
                Assert.Same(reference.ActiveFrame, renderer.NotationFrame);
                Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
                Assert.Equal(zoom, renderer.Zoom);
            }
            Assert.Equal(new[] { CubeViewPreset.Reference, CubeViewPreset.GreenFront }, chosen);
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Color_picker_shows_six_clickable_choices_inside_the_viewport() => session.Session.Dispatch(() =>
    {
        var selected = new List<global::Avalonia.Media.Color>();
        StickerColorPicker? picker = null;
        picker = new StickerColorPicker(color => { selected.Add(color); picker!.IsVisible = false; },
            () => picker!.IsVisible = false, () => { }, () => { });
        var grid = new Grid();
        grid.Children.Add(picker);
        var window = new Window { Content = grid, Width = 1160, Height = 900 };
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        window.Show();
        try
        {
            picker.Open(CubeColorScheme.Choices[2].Color, new Point(1500, 1100), window.ClientSize);
            window.UpdateLayout();
            Assert.True(picker.IsVisible);
            Assert.InRange(picker.Bounds.X, 300, window.ClientSize.Width - 300 - picker.Bounds.Width);
            Assert.True(picker.Bounds.Bottom <= window.ClientSize.Height);
            var choices = picker.GetVisualDescendants().OfType<Button>().Where(button => button.Tag is char).ToArray();
            Assert.Equal(6, choices.Length);
            var blue = choices.Single(button => Equals(button.Tag, 'B'));
            var point = ButtonCenter(blue, window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(CubeColorScheme.Choices[3].Color, Assert.Single(selected));
            Assert.False(picker.IsVisible);
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Color_picker_distinguishes_confirmed_inputs_and_releases_conditions() => session.Session.Dispatch(() =>
    {
        int released = 0, cleared = 0;
        var picker = new StickerColorPicker(_ => { }, () => { }, () => released++, () => cleared++);
        var grid = new Grid();
        grid.Children.Add(picker);
        var window = new Window { Content = grid, Width = 1160, Height = 900 };
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        window.Show();
        try
        {
            picker.Open(CubeColorScheme.Choices[2].Color, new Point(500, 400), window.ClientSize, true, true, 4);
            // Flush the headless show/visibility jobs before inspecting compositor hit regions.
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Assert.Contains(picker.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "직접 지정 4칸 · 이 칸 직접 지정됨");
            var buttons = picker.GetVisualDescendants().OfType<Button>().ToArray();
            var release = buttons.Single(b => Equals(b.Content, "이 칸 입력 해제"));
            var clear = buttons.Single(b => Equals(b.Content, "입력 조건 전체 해제"));
            Assert.True(release.IsEnabled);
            var releasePoint = ButtonCenter(release, window);
            var hit = window.InputHitTest(releasePoint) as Visual;
            Assert.True(hit == release || hit?.GetVisualAncestors().Contains(release) == true);
            window.MouseDown(releasePoint, MouseButton.Left);
            window.MouseUp(releasePoint, MouseButton.Left);
            Assert.Equal(1, released);
            window.MouseDown(ButtonCenter(clear, window), MouseButton.Left);
            window.MouseUp(ButtonCenter(clear, window), MouseButton.Left);
            Assert.Equal(1, cleared);
            picker.Open(CubeColorScheme.Choices[2].Color, new Point(500, 400), window.ClientSize, true, false, 0);
            Assert.False(release.IsEnabled);
            Assert.False(clear.IsEnabled);
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Expanded_faces_pick_every_original_sticker_with_correct_orientation_at_all_zooms(int size) => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(size);
        CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        foreach (var face in Enum.GetValues<FaceDir>())
        foreach (int wheel in new[] { -20, 0, 20 })
        foreach (var (width, height) in new[] { (1080, 880), (1600, 1100) })
        {
            renderer.ClosePeek(); renderer.ResetView(); renderer.ZoomByWheel(wheel);
            if (!renderer.HiddenFaceTargets().Values.Contains(face))
                renderer.Rotate(face is FaceDir.Up or FaceDir.Down ? MathF.PI : 0,
                    face is FaceDir.Up or FaceDir.Down ? 0 : MathF.PI);
            var before = renderer.CaptureView();
            string colors = CubeStateCodec.Fingerprint(cube);
            renderer.TogglePeek(face); renderer.AdvancePeek(1);
            Assert.Equal(MathF.PI / 4, renderer.PeekAngle);
            var cells = renderer.PeekStickerCenters(width, height, cube);
            Assert.Equal(size * size, cells.Count);
            var body = renderer.InspectionBodyBounds(width, height, cube);
            var flap = renderer.InspectionFaceBounds(width, height, cube);
            AssertAttachedHinge(renderer, width, height, cube);
            var buttons = renderer.FaceButtonBounds(width, height, cube);
            Assert.All(buttons.Values, b => Assert.False(b.Intersects(body) || b.Intersects(flap)));
            for (int row = 0; row < size; row++)
            for (int col = 0; col < size; col++)
            {
                var cell = cells[row * size + col];
                Assert.InRange(cell.Center.X, 306, width - 306);
                Assert.InRange(cell.Center.Y, 92, height - 74);
                var hit = Assert.IsType<CubeRenderer.StickerHit>(renderer.HitTestSticker(cell.Center, width, height, cube));
                Assert.Same(CubeFaceLayout.Sticker(cube, face, row, col), hit.Cubie);
                Assert.Equal(face, hit.Face);
            }
            renderer.TogglePeek(face);
            Assert.Null(renderer.PeekFace);
            Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
            Assert.Equal(before.Zoom, renderer.CaptureView().Zoom);
            Assert.Equal(before.Xz, renderer.CaptureView().Xz);
            Assert.Equal(before.Yz, renderer.CaptureView().Yz);
        }
        // Explicit geometry checks independent of the codec/preview mapping.
        int r = cube.Radius;
        Assert.Same(cube[r, r, r], CubeFaceLayout.Sticker(cube, FaceDir.Back, 0, 0));
        Assert.Same(cube[-r, r, r], CubeFaceLayout.Sticker(cube, FaceDir.Left, 0, 0));
        Assert.Same(cube[-r, -r, -r], CubeFaceLayout.Sticker(cube, FaceDir.Down, 0, 0));
        Assert.Same(cube[r, -r, r], CubeFaceLayout.Sticker(cube, FaceDir.Down, size - 1, size - 1));
    }, CancellationToken.None);

    [Fact]
    public Task Hidden_face_controls_follow_the_visible_side_and_unfold_in_the_button_direction() => session.Session.Dispatch(() =>
    {
        var renderer = new CubeRenderer(); var cube = new CubeNxN();
        var panel = new FacePeekPanel(renderer.TogglePeek);
        var grid = new Grid(); grid.Children.Add(panel);
        var window = new Window { Width = 1160, Height = 900, Content = grid };
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        window.Show();
        try
        {
            foreach (bool leftVisible in new[] { false, true })
            {
                renderer.ResetView();
                if (leftVisible) renderer.Rotate(0, -1.1f);
                var targets = renderer.HiddenFaceTargets();
                Assert.Equal(leftVisible ? FaceDir.Back : FaceDir.Left, targets[CubeRenderer.PeekSide.Left]);
                Assert.Equal(leftVisible ? FaceDir.Right : FaceDir.Back, targets[CubeRenderer.PeekSide.Right]);
                Assert.Equal(FaceDir.Down, targets[CubeRenderer.PeekSide.Below]);
                Assert.Equal(3, targets.Count);
                foreach (var (side, face) in targets)
                {
                    panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), renderer.PeekFace, false);
                    global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    Assert.Equal(3, panel.Children.OfType<Button>().Count(b => b.IsVisible));
                    var button = panel.Children.OfType<Button>().Single(b => Equals(b.Tag, face));
                    var point = ButtonCenter(button, window);
                    var body = renderer.InspectionBodyBounds(1160, 900, cube);
                    Assert.True(side switch
                    {
                        CubeRenderer.PeekSide.Left => point.X < body.Left, CubeRenderer.PeekSide.Right => point.X > body.Right,
                        CubeRenderer.PeekSide.Above => point.Y < body.Top, _ => point.Y > body.Bottom,
                    });
                    window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
                    Assert.Equal(face, renderer.PeekFace);
                    Assert.Equal(side, renderer.ExpandedSide);
                    renderer.AdvancePeek(1);
                    panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), renderer.PeekFace, false);
                    window.UpdateLayout(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                    point = ButtonCenter(button, window);
                    window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
                    Assert.Null(renderer.PeekFace);
                }
            }
            panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), renderer.PeekFace, true);
            Assert.All(panel.Children.OfType<Button>().Where(b => b.IsVisible), b => Assert.False(b.IsEnabled));
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Fact]
    public Task Rear_views_and_bottom_views_offer_hidden_faces_and_keep_the_preview_during_rotation() => session.Session.Dispatch(() =>
    {
        var renderer = new CubeRenderer(); var cube = new CubeNxN();
        foreach (var (pitch, yaw) in new[] { (0f, 0f), (0f, MathF.PI), (MathF.PI, 0f), (1.2f, -2.3f) })
        {
            renderer.ClosePeek(); renderer.ResetView(); renderer.Rotate(pitch, yaw);
            var visible = renderer.MainStickerCenters(1160, 900, cube).Select(p => p.Hit.Face).ToHashSet();
            var targets = renderer.HiddenFaceTargets();
            Assert.Equal(3, targets.Values.Distinct().Count());
            Assert.All(targets.Values, f => Assert.DoesNotContain(f, visible));
            var target = targets[CubeRenderer.PeekSide.Left];
            renderer.TogglePeek(target); renderer.AdvancePeek(1);
            Assert.Equal(CubeRenderer.PeekSide.Left, renderer.ExpandedSide);
            var body = renderer.InspectionBodyBounds(1160, 900, cube);
            var face = renderer.InspectionFaceBounds(1160, 900, cube);
            AssertAttachedHinge(renderer, 1160, 900, cube);
            renderer.Rotate(0, 0.01f);
            Assert.Equal(target, renderer.PeekFace);
            Assert.Equal(CubeRenderer.PeekSide.Left, renderer.ExpandedSide);
            Assert.True(renderer.FaceButtonBounds(1160, 900, cube).ContainsKey(target));
            renderer.TogglePeek(target);
            Assert.Null(renderer.PeekFace);
            foreach (var alreadyVisible in visible)
            {
                if (!renderer.HiddenFaceTargets().Values.Contains(alreadyVisible))
                { renderer.TogglePeek(alreadyVisible); Assert.Null(renderer.PeekFace); }
            }
        }
    }, CancellationToken.None);

    [Fact]
    public async Task Editing_a_peeked_back_sticker_updates_that_face_and_remains_independently_solvable()
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        renderer.TogglePeek(FaceDir.Back); renderer.AdvancePeek(1);
        var hit = await session.Session.Dispatch(() =>
        {
            var center = renderer.PeekStickerCenters(1160, 900, cube)[0].Center;
            return Assert.IsType<CubeRenderer.StickerHit>(renderer.HitTestSticker(center, 1160, 900, cube));
        }, CancellationToken.None);
        var input = new CubeColorInput();
        input.ChangeColor(cube, hit.Cubie, hit.Face, global::Avalonia.Media.Colors.White);
        Assert.Equal('W', CubeStateCodec.CaptureFaces(cube)["B"][0]);
        Assert.Equal(FaceDir.Back, renderer.PeekFace);
        var solution = await new LblCubeSolver().SolveAsync(cube, _ => Task.CompletedTask, CancellationToken.None);
        Assert.True(CubeVerifier.VerifySolution(cube, RubikNotation.Parse(solution.Moves)));
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Sticker_picking_follows_every_face_at_different_views_and_zooms(int size) => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(size);
        foreach (var (face, pitch, yaw) in new[]
        {
            (FaceDir.Front, 0f, 0f), (FaceDir.Back, 0f, MathF.PI),
            (FaceDir.Right, 0f, MathF.PI / 2), (FaceDir.Left, 0f, -MathF.PI / 2),
            (FaceDir.Up, -MathF.PI / 2, 0f), (FaceDir.Down, MathF.PI / 2, 0f),
        })
        foreach (int wheel in new[] { -5, 0, 4 })
        {
            var x = Vector3.UnitX.RotateX(pitch).RotateY(yaw);
            var y = Vector3.UnitY.RotateX(pitch).RotateY(yaw);
            var z = Vector3.UnitZ.RotateX(pitch).RotateY(yaw);
            var renderer = new CubeRenderer();
            renderer.RestoreView(new ViewState
            {
                ProjectionVersion = 1,
                Xx = x.X, Xy = x.Y, Xz = x.Z, Yx = y.X, Yy = y.Y, Yz = y.Z, Zx = z.X, Zy = z.Y, Zz = z.Z,
            });
            renderer.ZoomByWheel(wheel);
            var projections = renderer.MainStickerCenters(1600, 1100, cube);
            foreach (var cubie in cube.AllCubies.Where(c => c.FaceColors[(int)face].A != 0))
            {
                var screen = projections.Single(p => ReferenceEquals(p.Hit.Cubie, cubie) && p.Hit.Face == face).Center;
                var hit = renderer.HitTestSticker(screen, 1600, 1100, cube);
                Assert.NotNull(hit);
                Assert.Same(cubie, hit.Value.Cubie);
                Assert.Equal(face, hit.Value.Face);
            }
            Assert.Null(renderer.HitTestSticker(new Point(5, 5), 1600, 1100, cube));
        }
    }, CancellationToken.None);

    [Fact]
    public Task Sticker_picking_ignores_gaps_and_invisible_faces() => session.Session.Dispatch(() =>
    {
        var renderer = new CubeRenderer();
        renderer.RestoreView(new ViewState { ProjectionVersion = 1, Xx = 1, Yy = 1, Zz = 1 });
        var cube = new CubeNxN();
        var camera = new Camera { CenterX = CubeRenderer.GetCubeCenterX(1600), CenterY = CubeRenderer.GetCubeCenterY(1100) };
        var gap = camera.Project(new Vector3(0.5f, 0, -1.45f), 1600, 1100).screen;
        Assert.Null(renderer.HitTestSticker(new Point(gap.X, gap.Y), 1600, 1100, cube));
        var hit = renderer.HitTestSticker(new Point(camera.CenterX, camera.CenterY), 1600, 1100, cube);
        Assert.NotNull(hit);
        Assert.Equal(FaceDir.Front, hit.Value.Face);
    }, CancellationToken.None);

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Each_fixed_layer_supports_one_normal_and_one_inverse_mouse_turn(int size) => session.Session.Dispatch(() =>
    {
        var moves = new List<RubikNotation.Move>();
        var cube = new CubeNxN(size);
        string before = CubeStateCodec.Fingerprint(cube);
        var panel = new LayerControlPanel(move =>
        {
            moves.Add(move);
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        }) { Margin = default };
        panel.Refresh(size, false);
        using var host = new TestHost(panel);
        var buttons = panel.GetVisualDescendants().OfType<Button>().ToArray();
        Assert.Equal(3 * size, buttons.Length);
        foreach (var button in buttons)
        {
            var point = ButtonCenter(button, host.Window);
            host.Window.MouseDown(point, MouseButton.Left);
            host.Window.MouseUp(point, MouseButton.Left);
            host.Window.MouseDown(point, MouseButton.Right);
            host.Window.MouseUp(point, MouseButton.Right);
            Assert.Equal(2, moves.Count);
            var expected = Assert.Single(RubikNotation.Parse((string)button.Content!, size));
            Assert.Equal(expected, moves[0]);
            Assert.Equal(expected with { Clockwise = !expected.Clockwise }, moves[1]);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
            moves.Clear();
        }
    }, CancellationToken.None);

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task Shift_click_reverses_and_right_left_chord_never_turns_twice(bool releaseRightFirst) => session.Session.Dispatch(() =>
    {
        var moves = new List<RubikNotation.Move>();
        var panel = new LayerControlPanel(moves.Add) { Margin = default };
        using var host = new TestHost(panel);
        var button = panel.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "R"));
        var point = ButtonCenter(button, host.Window);
        var normal = Assert.Single(RubikNotation.Parse("R"));
        var inverse = normal with { Clockwise = !normal.Clockwise };

        host.Window.MouseDown(point, MouseButton.Left, RawInputModifiers.Shift);
        host.Window.MouseUp(point, MouseButton.Left, RawInputModifiers.Shift);
        Assert.Equal(inverse, Assert.Single(moves));
        moves.Clear();

        host.Window.MouseDown(point, MouseButton.Right);
        host.Window.MouseDown(point, MouseButton.Left, RawInputModifiers.RightMouseButton);
        if (releaseRightFirst)
        {
            host.Window.MouseUp(point, MouseButton.Right, RawInputModifiers.LeftMouseButton);
            host.Window.MouseUp(point, MouseButton.Left);
        }
        else
        {
            host.Window.MouseUp(point, MouseButton.Left, RawInputModifiers.RightMouseButton);
            host.Window.MouseUp(point, MouseButton.Right);
        }
        Assert.Equal(inverse, Assert.Single(moves));
    }, CancellationToken.None);

    [Fact]
    public Task Space_key_still_activates_a_layer_exactly_once() => session.Session.Dispatch(() =>
    {
        var moves = new List<RubikNotation.Move>();
        var panel = new LayerControlPanel(moves.Add) { Margin = default };
        using var host = new TestHost(panel);
        var button = panel.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "F"));
        button.Focus();
        host.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        host.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Assert.Equal(Assert.Single(RubikNotation.Parse("F")), Assert.Single(moves));
    }, CancellationToken.None);

    [Fact]
    public Task Busy_layers_ignore_both_mouse_buttons_and_resume_after_refresh() => session.Session.Dispatch(() =>
    {
        var moves = new List<RubikNotation.Move>();
        var panel = new LayerControlPanel(moves.Add) { Margin = default };
        using var host = new TestHost(panel);
        var button = panel.GetVisualDescendants().OfType<Button>().First();
        var point = ButtonCenter(button, host.Window);
        panel.Refresh(3, true);
        host.Window.MouseDown(point, MouseButton.Left);
        host.Window.MouseUp(point, MouseButton.Left);
        host.Window.MouseDown(point, MouseButton.Right);
        host.Window.MouseUp(point, MouseButton.Right);
        Assert.Empty(moves);
        panel.Refresh(3, false);
        host.Window.MouseDown(point, MouseButton.Right);
        host.Window.MouseUp(point, MouseButton.Right);
        Assert.Single(moves);
    }, CancellationToken.None);

    private static void AssertAttachedHinge(CubeRenderer renderer, int width, int height, CubeNxN cube)
    {
        var hinge = renderer.InspectionHinge(width, height, cube);
        Assert.NotNull(hinge.AttachedTo);
        Assert.Equal(4, hinge.Outline.Count);
        double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        Assert.Contains(hinge.Outline, p => Distance(p, hinge.Start) < 0.002);
        Assert.Contains(hinge.Outline, p => Distance(p, hinge.End) < 0.002);
        var body = renderer.InspectionBodyBounds(width, height, cube).Inflate(12);
        Assert.True(body.Contains(hinge.Start) && body.Contains(hinge.End),
            $"Shared edge {hinge.Start} / {hinge.End} must remain at the cube {body}.");
    }

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Doors_keep_their_shared_cube_edge_through_animation_at_every_view_and_zoom(int size) => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        string initial = CubeStateCodec.Fingerprint(cube);
        foreach (var preset in Enum.GetValues<CubeViewPreset>())
        foreach (int wheel in new[] { -20, 0, 20 })
        {
            renderer.ResetView(); renderer.ZoomByWheel(wheel);
            Assert.True(renderer.TrySetViewPreset(preset, cube));
            var view = renderer.CaptureView();
            foreach (var (side, face) in renderer.HiddenFaceTargets())
            {
                renderer.TogglePeek(face);
                foreach (float elapsed in new[] { 0f, 0.04f, 0.04f, 0.08f, 0.08f })
                {
                    renderer.AdvancePeek(elapsed);
                    AssertAttachedHinge(renderer, 1080, 880, cube);
                    var body = renderer.InspectionBodyBounds(1080, 880, cube);
                    var flap = renderer.InspectionFaceBounds(1080, 880, cube);
                    var buttons = renderer.FaceButtonBounds(1080, 880, cube).Values.ToArray();
                    Assert.All(buttons, b => Assert.False(b.Intersects(body) || b.Intersects(flap)));
                    for (int i = 0; i < buttons.Length; i++)
                    for (int j = i + 1; j < buttons.Length; j++) Assert.False(buttons[i].Intersects(buttons[j]));
                }
                if (preset == CubeViewPreset.Reference && face == FaceDir.Back)
                {
                    Assert.Equal(CubeRenderer.PeekSide.Right, side);
                    Assert.Equal(FaceDir.Right, renderer.InspectionHinge(1080, 880, cube).AttachedTo);
                }
                foreach (var cell in renderer.PeekStickerCenters(1080, 880, cube))
                {
                    var picked = renderer.HitTestSticker(cell.Center, 1080, 880, cube);
                    Assert.True(picked is { } hit && hit.Face == face && ReferenceEquals(hit.Cubie, cell.Hit.Cubie),
                        $"{size}×{size} {preset} {face} must keep every unfolded sticker editable.");
                }
                renderer.ClosePeek();
            }
            Assert.Equal(view.Zoom, renderer.Zoom);
            Assert.Equal(view.Xz, renderer.CaptureView().Xz);
        }
        Assert.Equal(initial, CubeStateCodec.Fingerprint(cube));
    }, CancellationToken.None);

    [Fact]
    public Task Green_reference_renames_buttons_and_preview_without_changing_the_actual_face() => session.Session.Dispatch(() =>
    {
        var cube = new CubeNxN(); CubeColorScheme.ResetForPlay(cube);
        var frame = CubeNotationFrame.GreenFront(cube)!;
        var renderer = new CubeRenderer { NotationFrame = frame };
        var chosen = new List<FaceDir>();
        var panel = new FacePeekPanel(f => { chosen.Add(f); renderer.TogglePeek(f); });
        using var host = new TestHost(panel);
        var expected = new Dictionary<FaceDir, string> { [FaceDir.Left] = "뒷면 B", [FaceDir.Back] = "오른쪽 R", [FaceDir.Down] = "아래 D" };
        panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), null, false, frame);
        foreach (var button in panel.Children.OfType<Button>().Where(b => b.IsVisible))
        {
            var actual = (FaceDir)button.Tag!;
            Assert.Equal(expected[actual], button.Content);
        }
        var rear = panel.Children.OfType<Button>().Single(b => Equals(b.Tag, FaceDir.Back));
        rear.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(FaceDir.Back, Assert.Single(chosen));
        Assert.Equal(FaceDir.Back, renderer.PeekFace);
        Assert.Equal("오른쪽 면 R", renderer.PeekFaceLabel(FaceDir.Back));
        Assert.Equal("Left", renderer.GetFrontFaceName()); // Orange model F is reference L.
        renderer.AdvancePeek(1);
        panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), renderer.PeekFace, false, frame);
        Assert.Equal("오른쪽 R 접기", rear.Content);
        renderer.NotationFrame = CubeNotationFrame.Identity;
        panel.Refresh(renderer.FaceButtonBounds(1160, 900, cube), renderer.PeekFace, false);
        Assert.Equal("뒷면 B 접기", rear.Content);
        Assert.Equal("뒷면 B", renderer.PeekFaceLabel(FaceDir.Back));
        Assert.Equal("Front", renderer.GetFrontFaceName());
    }, CancellationToken.None);

    private static Point ButtonCenter(Button button, Window window) =>
        button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

    private sealed class TestHost : IDisposable
    {
        public Window Window { get; }

        public TestHost(Control content, int height = 170)
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            Window = new Window { Content = content, Width = 300, Height = height };
            Window.Show();
            Window.UpdateLayout();
        }

        public void Dispose() => Window.Close();
    }
}
