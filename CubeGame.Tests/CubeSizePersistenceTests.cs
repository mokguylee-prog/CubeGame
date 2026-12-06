using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using CubeGame.Avalonia;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    [Fact]
    public Task Legacy_desktop_save_restores_its_size_before_the_first_preference_is_written()
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-desktop-legacy-size-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            var original = new CubeNxN(5); CubeColorScheme.ResetForPlay(original);
            foreach (var move in RubikNotation.Parse("R U", 5)) original.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            CubeStateStore.Save(original, new CubeRenderer(), directory);
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            Assert.Equal(5, WindowCube(window).Size);
            AssertSelectedSize(window, 5);
            Assert.Equal(CubeStateCodec.Fingerprint(original), CubeStateCodec.Fingerprint(WindowCube(window)));
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Startup_and_grouped_reset_use_the_last_size_and_restore_the_matching_saved_cube(int size)
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-ipad-size-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            var original = new CubeNxN(size); CubeColorScheme.ResetForPlay(original);
            foreach (var move in RubikNotation.Parse("R U", size)) original.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            CubeStateStore.Save(original, new CubeRenderer(), directory);
            CubeSizeStore.Save(size, directory);

            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            Assert.Equal(size, WindowCube(window).Size);
            Assert.Equal(CubeStateCodec.Fingerprint(original), CubeStateCodec.Fingerprint(WindowCube(window)));
            AssertSelectedSize(window, size);
            var group = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single();
            var buttons = group.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(5, buttons.Length);
            var auto = buttons.Single(button => Equals(button.Content, "자동 회전: 꺼짐"));
            var reset = buttons.Single(button => Equals(button.Content, "큐브 초기화"));
            foreach (var button in new[] { auto, reset })
            {
                var topLeft = button.TranslatePoint(default, group)!.Value;
                Assert.True(topLeft.Y >= 0 && topLeft.Y + button.Bounds.Height <= group.Bounds.Height);
            }
            var autoPoint = ButtonCenter(auto, window);
            window.MouseDown(autoPoint, MouseButton.Left); window.MouseUp(autoPoint, MouseButton.Left);
            Assert.Equal("자동 회전: 켜짐", auto.Content);

            var resetPoint = ButtonCenter(reset, window);
            window.MouseDown(resetPoint, MouseButton.Left); window.MouseUp(resetPoint, MouseButton.Left);
            Assert.Equal(size, WindowCube(window).Size);
            Assert.True(CubeVerifier.IsSolved(WindowCube(window)));
            Assert.Equal("자동 회전: 꺼짐", auto.Content);
            AssertSelectedSize(window, size);
            Assert.Equal(size, CubeSizeStore.Load(directory));
            window.Close(); window = null;

            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            Assert.Equal(size, WindowCube(window).Size);
            Assert.True(CubeVerifier.IsSolved(WindowCube(window)));
            AssertSelectedSize(window, size);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Theory]
    [InlineData(4)] [InlineData(5)]
    public Task Reset_reads_the_saved_size_and_keeps_it_when_the_preference_is_missing(int size)
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-ipad-reset-size-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            Assert.Equal(3, WindowCube(window).Size);
            CubeSizeStore.Save(size, directory);
            var reset = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single()
                .GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "큐브 초기화"));
            var point = ButtonCenter(reset, window);
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            Assert.Equal(size, WindowCube(window).Size);
            Assert.True(CubeVerifier.IsSolved(WindowCube(window)));
            AssertSelectedSize(window, size);
            File.Delete(Path.Combine(directory, "last-size"));
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            Assert.Equal(size, WindowCube(window).Size);
            Assert.Equal(size, CubeSizeStore.Load(directory));
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task Cube_reset_keeps_the_users_zoom() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-desktop-reset-zoom-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            var renderer = (CubeRenderer)typeof(MainWindow).GetField("_renderer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            renderer.ZoomByWheel(4);
            float zoom = renderer.Zoom;
            Assert.NotEqual(1f, zoom);
            var reset = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single()
                .GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "큐브 초기화"));
            var point = ButtonCenter(reset, window);
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            Assert.True(CubeVerifier.IsSolved(WindowCube(window)));
            Assert.Equal(zoom, renderer.Zoom);
            window.Close(); window = null;

            window = new MainWindow(directory);
            var reloaded = (CubeRenderer)typeof(MainWindow).GetField("_renderer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            Assert.Equal(zoom, reloaded.Zoom, precision: 5);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task Window_reopens_with_the_last_size_and_maximized_state() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-desktop-window-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            window = new MainWindow(directory);
            Assert.Equal(1160, window.Width);
            window.Show(); window.UpdateLayout();
            Assert.Equal(WindowState.Normal, window.WindowState);
            window.Close(); window = null;
            Assert.Equal("Normal", UiSettingsStore.Load(directory).WindowState);

            var settings = UiSettingsStore.Load(directory);
            (settings.WindowWidth, settings.WindowHeight, settings.WindowState) = (1300, 950, "Maximized");
            UiSettingsStore.Save(settings, directory);
            window = new MainWindow(directory);
            Assert.Equal(1300, window.Width);
            Assert.Equal(950, window.Height);
            window.Show(); window.UpdateLayout();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            window.Close(); window = null;
            var saved = UiSettingsStore.Load(directory);
            Assert.Equal("Maximized", saved.WindowState);
            Assert.Equal(1300, saved.WindowWidth);   // 최대화 크기가 아니라 되돌아갈 보통 크기를 기억합니다.

            (saved.WindowWidth, saved.WindowHeight, saved.WindowState) = (500, 400, "Minimized");
            UiSettingsStore.Save(saved, directory);
            window = new MainWindow(directory);
            Assert.Equal(window.MinWidth, window.Width);
            Assert.Equal(window.MinHeight, window.Height);
            window.Show();
            Assert.Equal(WindowState.Normal, window.WindowState);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task Unsatisfiable_color_input_warns_just_above_the_cube() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-desktop-warning-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var change = typeof(MainWindow).GetMethod("ChangeCubeColor", flags)!;
            var cube = WindowCube(window);
            var corner = cube[1, 1, -1];
            var white = corner.FaceColors[(int)FaceDir.Up];
            string before = CubeStateCodec.Fingerprint(cube);
            change.Invoke(window, [new CubeRenderer.StickerHit(corner, FaceDir.Up), white]);    // 같은 색 확인 = 입력 조건
            change.Invoke(window, [new CubeRenderer.StickerHit(corner, FaceDir.Front), white]); // 흰색 두 칸인 모서리는 불가능
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));

            var warning = (Border)typeof(MainWindow).GetField("_cubeWarning", flags)!.GetValue(window)!;
            Assert.True(warning.IsVisible);
            Assert.Contains("기존 입력과 함께 만족할 수 없는 색", ((TextBlock)warning.Child!).Text);
            var view = (Control)typeof(MainWindow).GetField("_cubeView", flags)!.GetValue(window)!;
            var tick = view.GetType().GetMethod("Tick", flags)!;
            for (int i = 0; i < 3; i++) { tick.Invoke(view, null); window.UpdateLayout(); }
            var renderer = (CubeRenderer)typeof(MainWindow).GetField("_renderer", flags)!.GetValue(window)!;
            var body = renderer.InspectionLayoutBounds((int)view.Bounds.Width, (int)view.Bounds.Height, cube);
            var placed = warning.Bounds;
            Assert.True(placed.Bottom <= body.Top, $"warning {placed} should sit above cube {body}");
            Assert.True(placed.Left >= 300 && placed.Right <= view.Bounds.Width - 300);
            Assert.InRange(placed.Center.X, body.Center.X - 2, body.Center.X + 2);

            var reset = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single()
                .GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "큐브 초기화"));
            var point = ButtonCenter(reset, window);
            window.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            Assert.False(warning.IsVisible);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task View_nudge_buttons_turn_the_view_one_step_in_the_arrow_direction() => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-desktop-nudge-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
            window = new MainWindow(directory);
            window.Show(); window.UpdateLayout();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var renderer = (CubeRenderer)typeof(MainWindow).GetField("_renderer", flags)!.GetValue(window)!;
            var panel = window.GetVisualDescendants().OfType<ViewNudgePanel>().Single();
            var panelTopLeft = panel.TranslatePoint(default, window)!.Value;
            Assert.True(panelTopLeft.X >= 300, "panel stays inside the cube board");
            Assert.True(panelTopLeft.Y >= 10 + Overlay.ViewDragHint.Length * 13, "panel sits below the drag hint");
            var buttons = panel.GetVisualDescendants().OfType<Button>().ToDictionary(b => (ViewNudgePanel.Nudge)b.Tag!);
            Assert.Equal(6, buttons.Count);
            float step = (float)(ViewNudgePanel.StepDegrees * Math.PI / 180);

            void Press(ViewNudgePanel.Nudge kind)
            {
                var point = ButtonCenter(buttons[kind], window!);
                window!.MouseDown(point, MouseButton.Left); window.MouseUp(point, MouseButton.Left);
            }
            static void Near(Vector3 expected, float x, float y, float z)
            {
                Assert.Equal(expected.X, x, 4); Assert.Equal(expected.Y, y, 4); Assert.Equal(expected.Z, z, 4);
            }
            void Check(ViewNudgePanel.Nudge kind, Func<Vector3, Vector3> expected)
            {
                renderer.CompleteViewTransition();
                var (x, y, z) = renderer.ViewBasis;
                Press(kind);
                var to = renderer.CaptureView(); // 애니메이션 중에도 목적지 각도
                Near(expected(x), to.Xx, to.Xy, to.Xz);
                Near(expected(y), to.Yx, to.Yy, to.Yz);
                Near(expected(z), to.Zx, to.Zy, to.Zz);
                Assert.Equal(1f, renderer.Zoom);
            }
            // 화면 y는 아래로 증가하므로 화면 시계 방향은 세계 Z축 기준 음의 회전입니다.
            Check(ViewNudgePanel.Nudge.Clockwise, v => v.RotateZ(-step));
            Check(ViewNudgePanel.Nudge.CounterClockwise, v => v.RotateZ(step));
            Check(ViewNudgePanel.Nudge.Up, v => v.RotateX(step));
            Check(ViewNudgePanel.Nudge.Down, v => v.RotateX(-step));
            Check(ViewNudgePanel.Nudge.Left, v => v.RotateY(step));
            Check(ViewNudgePanel.Nudge.Right, v => v.RotateY(-step));

            // 앞면 중심(z=−1)이 화살표 방향으로 움직입니다(카메라는 −z에서 +z를 봄, 화면 위 = +y).
            renderer.CompleteViewTransition();
            Vector3 Front() { var (_, _, vz) = renderer.ViewBasis; return vz * -1; }
            var before = Front(); Press(ViewNudgePanel.Nudge.Up); renderer.CompleteViewTransition();
            Assert.True(Front().Y > before.Y);
            before = Front(); Press(ViewNudgePanel.Nudge.Left); renderer.CompleteViewTransition();
            Assert.True(Front().X < before.X);

            var saved = renderer.CaptureView();
            window.Close(); window = null;
            window = new MainWindow(directory);
            var reloaded = ((CubeRenderer)typeof(MainWindow).GetField("_renderer", flags)!.GetValue(window)!).CaptureView();
            Assert.Equal(saved.Zx, reloaded.Zx, 4); Assert.Equal(saved.Zy, reloaded.Zy, 4); Assert.Equal(saved.Zz, reloaded.Zz, 4);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);

    private static CubeNxN WindowCube(MainWindow window)
        => (CubeNxN)typeof(MainWindow).GetField("_cube", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    private static void AssertSelectedSize(MainWindow window, int size)
    {
        var panel = window.GetVisualDescendants().OfType<CubeSizePanel>().Single();
        Assert.Equal($"{size}×{size}", panel.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Tag, true)).Content);
        var solver = (SolveController)typeof(MainWindow).GetField("_solver", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        Assert.Equal(size, solver.CubeSize);
    }
}
