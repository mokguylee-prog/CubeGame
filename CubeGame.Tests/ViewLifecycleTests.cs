using System.Text.Json.Nodes;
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
    [Theory]
    [InlineData(CubeViewPreset.Reference)]
    [InlineData(CubeViewPreset.GreenFront)]
    public Task Actual_window_keeps_view_notation_and_colors_aligned_through_size_changes_reset_and_reload(CubeViewPreset preset)
        => session.Session.Dispatch(() =>
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-window-review-" + Guid.NewGuid());
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var scrambled = new CubeNxN(); CubeColorScheme.ResetForPlay(scrambled);
        foreach (var move in RubikNotation.Parse("R U F2")) scrambled.RotateLayer(move.Axis, move.Layer, move.Clockwise);
        CubeStateStore.Save(scrambled, new CubeRenderer(), directory);
        var window = new MainWindow(directory);
        try
        {
            window.Show(); window.UpdateLayout();
            var views = window.GetVisualDescendants().OfType<ViewPresetPanel>().Single();
            views.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Tag, preset))
                .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var caption = window.GetVisualDescendants().OfType<FrontReferenceCaption>().Single();
            var captionPoint = caption.TranslatePoint(default, window)!.Value;
            Assert.Equal(312, captionPoint.X);
            Assert.Equal(10, captionPoint.Y);
            Assert.Equal(preset == CubeViewPreset.GreenFront ? "녹색 정면 기준" : "주황 정면 기준",
                global::Avalonia.Automation.AutomationProperties.GetName(caption));
            var layerTitle = window.GetVisualDescendants().OfType<LayerControlPanel>().Single();
            Assert.DoesNotContain(layerTitle.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains("정면 기준") == true);
            foreach (int size in new[] { 3, 4, 5, 3 })
            {
                window.GetVisualDescendants().OfType<CubeSizePanel>().Single().GetVisualDescendants().OfType<Button>()
                    .Single(b => Equals(b.Content, $"{size}×{size}"))
                    .RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                window.UpdateLayout();
                AssertSavedReference(directory, size, preset, solved: size != 3);
            }
            // Use the actual reset hit region to clear the loaded scramble and cancel an in-flight layer turn.
            var layer = window.GetVisualDescendants().OfType<LayerControlPanel>().Single().GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, "R"));
            layer.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var reset = window.GetVisualDescendants().OfType<ScramblePanel>().Single().GetVisualDescendants().OfType<Button>()
                .Single(b => Equals(b.Content, "큐브 초기화"));
            var resetPoint = ButtonCenter(reset, window);
            window.MouseDown(resetPoint, MouseButton.Left);
            window.MouseUp(resetPoint, MouseButton.Left);
            ConfirmCubeReset(window);
            AssertSavedReference(directory, 3, preset);
            var state = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Text?.StartsWith("U:") == true).Text!;
            Assert.Contains(preset == CubeViewPreset.Reference ? "F: OOO|OOO|OOO" : "F: GGG|GGG|GGG", state);
        }
        finally { window.Close(); }
        try
        {
            var loaded = new CubeNxN(); var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
            Assert.True(CubeStateStore.Load(loaded, renderer, directory, notationReference: reference));
            Assert.Equal(preset, reference.ViewPreset);
            Assert.True(CubeVerifier.IsSolved(loaded));
            Assert.False(new GameState().AutoRotate);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }, CancellationToken.None);

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Saved_view_preset_preserves_a_dragged_camera_and_can_restore_its_selected_angle(int size)
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-view-review-" + Guid.NewGuid());
        try
        {
            foreach (var preset in Enum.GetValues<CubeViewPreset>())
            {
                var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
                var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
                Assert.True(reference.TryApplyViewPreset(preset, cube, renderer));
                renderer.Rotate(0.4f, -0.7f); renderer.ZoomByWheel(3);
                var dragged = renderer.CaptureView();
                CubeStateStore.Save(cube, renderer, directory, notationReference: reference);
                var loaded = new CubeNxN(size); var loadedView = new CubeRenderer(); var restored = new CubeNotationReference();
                Assert.True(CubeStateStore.Load(loaded, loadedView, directory, notationReference: restored));
                Assert.Equal(preset, restored.ViewPreset);
                Assert.Equal(dragged.Xz, loadedView.CaptureView().Xz);
                Assert.Equal(dragged.Yz, loadedView.CaptureView().Yz);
                Assert.Equal(dragged.Zoom, loadedView.Zoom);
                string original = CubeStateCodec.Fingerprint(loaded);
                restored.RestoreSelectedView(loaded, loadedView);
                var expected = new CubeRenderer(); Assert.True(expected.TrySetViewPreset(preset, loaded));
                Assert.Equal(expected.CaptureView().Xz, loadedView.CaptureView().Xz);
                Assert.Equal(expected.CaptureView().Yz, loadedView.CaptureView().Yz);
                Assert.Equal(original, CubeStateCodec.Fingerprint(loaded));
                Assert.Equal(dragged.Zoom, loadedView.Zoom);
            }
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public void Legacy_and_mixed_center_saves_keep_the_known_reference_without_recoloring()
    {
        string directory = Path.Combine(Path.GetTempPath(), "cube-legacy-view-" + Guid.NewGuid());
        try
        {
            var cube = new CubeNxN(4); CubeColorScheme.ResetForPlay(cube);
            var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
            Assert.True(reference.TryApplyViewPreset(CubeViewPreset.GreenFront, cube, renderer));
            int[] frame = reference.Capture()!;
            cube.RotateLayer(LayerAxis.X, cube.Layers[1], true);
            string colors = CubeStateCodec.Fingerprint(cube);
            CubeStateStore.Save(cube, renderer, directory, notationReference: reference);
            var loaded = new CubeNxN(4); var restored = new CubeNotationReference();
            Assert.True(CubeStateStore.Load(loaded, renderer, directory, notationReference: restored));
            restored.RestoreSelectedView(loaded, renderer);
            Assert.Equal(CubeViewPreset.GreenFront, restored.ViewPreset);
            Assert.Equal(frame, restored.Capture());
            Assert.Equal(colors, CubeStateCodec.Fingerprint(loaded));
            var file = Path.Combine(directory, "cube-state-4.json");
            var legacy = JsonNode.Parse(File.ReadAllText(file))!.AsObject(); legacy.Remove("ViewPreset");
            File.WriteAllText(file, legacy.ToJsonString());
            Assert.True(CubeStateStore.Load(loaded, renderer, directory, notationReference: restored));
            Assert.True(restored.Enabled);
            Assert.Equal(frame, restored.Capture());
            Assert.Equal(colors, CubeStateCodec.Fingerprint(loaded));
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private static void AssertSavedReference(string directory, int size, CubeViewPreset preset, bool solved = true)
    {
        var cube = new CubeNxN(size); var renderer = new CubeRenderer(); var reference = new CubeNotationReference();
        Assert.True(CubeStateStore.Load(cube, renderer, directory, notationReference: reference));
        Assert.Equal(preset, reference.ViewPreset);
        var expected = new CubeRenderer(); Assert.True(expected.TrySetViewPreset(preset, cube));
        Assert.Equal(expected.CaptureView().Xz, renderer.CaptureView().Xz);
        Assert.Equal(expected.CaptureView().Yz, renderer.CaptureView().Yz);
        Assert.Equal(preset != CubeViewPreset.Reference, reference.Enabled);
        Assert.Equal(solved, CubeVerifier.IsSolved(cube));
    }
}
