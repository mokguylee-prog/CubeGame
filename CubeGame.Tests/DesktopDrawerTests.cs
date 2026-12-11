using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Tests;

public partial class LayerControlTests
{
    [Fact]
    public Task Desktop_drawer_keeps_one_button_per_layer_and_mouse_reverse_controls() => session.Session.Dispatch(() =>
    {
        if (Application.Current!.Styles.Count == 0) Application.Current.Styles.Add(new FluentTheme());
        var moves = new List<RubikNotation.Move>();
        var panel = new LayerControlPanel(moves.Add, expandedLayout: true);
        var drawer = new LayerControlDrawer(panel);
        var grid = new Grid(); grid.Children.Add(drawer);
        var window = new Window { Content = grid, Width = 1080, Height = 900 };
        window.Show();
        void Layout()
        {
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs(); window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
        void Press(Button button, MouseButton mouse = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            var point = ButtonCenter(button, window);
            var hit = window.InputHitTest(point) as Visual;
            Assert.True(hit == button || hit?.GetVisualAncestors().Contains(button) == true);
            window.MouseDown(point, mouse, modifiers); window.MouseUp(point, mouse, modifiers);
        }
        try
        {
            Layout(); Assert.False(drawer.IsOpen);
            var toggle = drawer.Children.OfType<Button>().Single();
            Press(toggle); Layout(); Assert.True(drawer.IsOpen);
            foreach (int size in new[] { 3, 4, 5 })
            {
                panel.Refresh(size, false); Layout();
                var buttons = panel.GetVisualDescendants().OfType<Button>().ToArray();
                Assert.Equal(3 * size, buttons.Length);
                Assert.DoesNotContain(buttons, b => ((string)b.Content!).Contains('\''));
                foreach (var button in buttons)
                {
                    Assert.True(button.Bounds.Width >= 64); Assert.True(button.Bounds.Height >= 64);
                    var move = RubikNotation.Parse((string)button.Content!, size).Single();
                    int before = moves.Count;
                    Press(button); Assert.Equal(before + 1, moves.Count); Assert.Equal(move, moves.Last());
                    Press(button, MouseButton.Right); Assert.Equal(before + 2, moves.Count);
                    Assert.Equal(move with { Clockwise = !move.Clockwise }, moves.Last());
                    Press(button, MouseButton.Left, RawInputModifiers.Shift); Assert.Equal(before + 3, moves.Count);
                    Assert.Equal(move with { Clockwise = !move.Clockwise }, moves.Last());
                }
            }
            Press(toggle); Layout(); Assert.False(drawer.IsOpen);
            Press(toggle); Layout(); Assert.True(drawer.IsOpen);
            panel.Refresh(5, true);
            Assert.All(panel.GetVisualDescendants().OfType<Button>(), b => Assert.False(b.IsEnabled));
            Press(toggle); Layout(); Assert.False(drawer.IsOpen);
        }
        finally { window.Close(); }
    }, CancellationToken.None);

    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Expanded_face_keeps_a_fold_button_after_rotating_into_view(int size)
    {
        var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
        var renderer = new CubeRenderer();
        string colors = CubeStateCodec.Fingerprint(cube);
        var face = renderer.HiddenFaceTargets()[CubeRenderer.PeekSide.Right];
        renderer.TogglePeek(face); renderer.AdvancePeek(1);
        foreach (Action turn in new Action[] {
            () => renderer.Rotate(0, MathF.PI),
            () => renderer.RotateScreen(MathF.PI / 2),
            () => renderer.RotateAboutModelAxis(0, MathF.PI),
            () => renderer.TrySetViewPreset(CubeViewPreset.GreenFront, cube),
            renderer.ResetViewAngle,
        })
        {
            turn(); Assert.Equal(face, renderer.PeekFace); Assert.Equal(1, renderer.PeekProgress);
            var buttons = renderer.FaceButtonBounds(1600, 900, cube);
            Assert.True(buttons.ContainsKey(face));
            Assert.False(buttons[face].Intersects(renderer.InspectionBodyBounds(1600, 900, cube)));
            Assert.False(buttons[face].Intersects(renderer.InspectionFaceBounds(1600, 900, cube)));
            Assert.All(buttons.Where(pair => pair.Key != face), pair => Assert.False(buttons[face].Intersects(pair.Value)));
            Assert.Equal(size * size, renderer.PeekStickerCenters(1600, 900, cube).Count);
        }
        renderer.TogglePeek(face); Assert.Null(renderer.PeekFace);
        Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
    }
}
