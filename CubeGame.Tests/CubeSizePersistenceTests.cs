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
