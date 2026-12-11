using System.Reflection;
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
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public Task Reset_waits_for_yes_and_no_or_escape_preserve_cube_view_and_saved_state(int size)
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-reset-confirm-" + Guid.NewGuid());
        MainWindow? window = null;
        try
        {
            if (global::Avalonia.Application.Current!.Styles.Count == 0)
                global::Avalonia.Application.Current.Styles.Add(new FluentTheme());
            var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
            foreach (var move in RubikNotation.Parse("R U F", size)) cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            var initialView = new CubeRenderer(); initialView.ZoomByWheel(3);
            CubeStateStore.Save(cube, initialView, directory); CubeSizeStore.Save(size, directory);
            window = new MainWindow(directory); window.Show(); window.UpdateLayout();
            var renderer = (CubeRenderer)typeof(MainWindow).GetField("_renderer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            var expanded = renderer.HiddenFaceTargets().First().Value;
            renderer.TogglePeek(expanded); renderer.AdvancePeek(1);
            string original = CubeStateCodec.Fingerprint(WindowCube(window));
            float zoom = renderer.Zoom;
            var view = renderer.CaptureView();
            string stateFile = Path.Combine(directory, size == 3 ? "cube-state.json" : $"cube-state-{size}.json");
            string saved = File.ReadAllText(stateFile);
            var reset = window.GetVisualDescendants().OfType<ScramblePanel>().Single()
                .GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "큐브 초기화"));
            void Request()
            {
                reset.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Assert.Single(window.GetVisualDescendants().OfType<CubeResetConfirmation>());
                Assert.Equal(original, CubeStateCodec.Fingerprint(WindowCube(window)));
            }
            void Unchanged()
            {
                Assert.Equal(original, CubeStateCodec.Fingerprint(WindowCube(window)));
                Assert.Equal(zoom, renderer.Zoom);
                Assert.Equal(view.Zz, renderer.CaptureView().Zz);
                Assert.Equal(expanded, renderer.PeekFace);
                Assert.Equal(saved, File.ReadAllText(stateFile));
            }
            Request();
            window.KeyPress(Key.U, RawInputModifiers.None, PhysicalKey.U, "u");
            window.KeyRelease(Key.U, RawInputModifiers.None, PhysicalKey.U, "u");
            ConfirmCubeReset(window, confirmed: false);
            Unchanged();
            Request();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Empty(window.GetVisualDescendants().OfType<CubeResetConfirmation>());
            Unchanged();
            Request(); ConfirmCubeReset(window);
            Assert.True(CubeVerifier.IsSolved(WindowCube(window)));
            Assert.Equal(size, WindowCube(window).Size);
            Assert.Equal(zoom, renderer.Zoom);
            Assert.Null(renderer.PeekFace);
        }
        finally
        {
            window?.Close();
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }, CancellationToken.None);
}
