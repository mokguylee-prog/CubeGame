using CubeGame.Avalonia;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Tests;

public class ViewResetTests
{
    [Theory]
    [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public void Green_presets_follow_current_centers_and_preserve_the_cube_and_zoom(int size)
    {
        foreach (var axis in Enum.GetValues<LayerAxis>())
        {
            var cube = new CubeNxN(size); CubeColorScheme.ResetForPlay(cube);
            foreach (int layer in cube.Layers) cube.RotateLayer(axis, layer, true);
            var green = CubeColorScheme.Choices.Single(c => c.Code == 'G').Color;
            var red = CubeColorScheme.Choices.Single(c => c.Code == 'R').Color;
            var white = CubeColorScheme.Choices.Single(c => c.Code == 'W').Color;
            FaceDir ColorFace(global::Avalonia.Media.Color color) => Enum.GetValues<FaceDir>()
                .Single(f => CubeFaceLayout.Sticker(cube, f, 0, 0).FaceColors[(int)f] == color);
            string before = CubeStateCodec.Fingerprint(cube);
            var renderer = new CubeRenderer(); renderer.ZoomByWheel(4);
            float zoom = renderer.Zoom;
            var expanded = renderer.HiddenFaceTargets().First().Value;
            renderer.TogglePeek(expanded);
            Assert.True(renderer.TrySetViewPreset(CubeViewPreset.GreenFront, cube));
            Assert.Equal(expanded, renderer.PeekFace);
            // Green stays directly ahead, tilted about 15° so the top (white) and right (red) faces show slightly.
            var direct = renderer.MainStickerCenters(1600, 1100, cube);
            var frontStickers = direct.Where(p => p.Hit.Face == ColorFace(green)).ToArray();
            Assert.Equal(size * size, frontStickers.Length);
            Assert.Equal(new[] { ColorFace(green), ColorFace(red), ColorFace(white) }.Order(),
                direct.Select(p => p.Hit.Face).Distinct().Order());
            Assert.Equal(zoom, renderer.Zoom);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));

            Assert.True(renderer.TrySetViewPreset(CubeViewPreset.GreenRed, cube));
            var angled = renderer.MainStickerCenters(1600, 1100, cube);
            Assert.Equal(new[] { ColorFace(green), ColorFace(red), ColorFace(white) }.Order(),
                angled.Select(p => p.Hit.Face).Distinct().Order());
            var greenPixels = angled.Where(p => p.Hit.Face == ColorFace(green)).ToArray();
            var redPixels = angled.Where(p => p.Hit.Face == ColorFace(red)).ToArray();
            Assert.True(greenPixels.Average(p => p.Center.X) < redPixels.Average(p => p.Center.X));
            Assert.Equal(zoom, renderer.Zoom);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));

            Assert.True(renderer.TrySetViewPreset(CubeViewPreset.Reference, cube));
            // 전체 회전으로 센터가 옮겨져도 시점 초기화는 흰색 센터를 위, 주황을 왼쪽 앞, 녹색을 오른쪽에 둡니다.
            var orange = CubeColorScheme.Choices.Single(c => c.Code == 'O').Color;
            var reset = renderer.MainStickerCenters(1600, 1100, cube);
            Assert.Equal(new[] { ColorFace(orange), ColorFace(green), ColorFace(white) }.Order(),
                reset.Select(p => p.Hit.Face).Distinct().Order());
            var whitePixels = reset.Where(p => p.Hit.Face == ColorFace(white)).ToArray();
            Assert.True(whitePixels.Average(p => p.Center.Y) < reset.Where(p => p.Hit.Face != ColorFace(white)).Average(p => p.Center.Y));
            Assert.True(reset.Where(p => p.Hit.Face == ColorFace(orange)).Average(p => p.Center.X)
                < reset.Where(p => p.Hit.Face == ColorFace(green)).Average(p => p.Center.X));
            Assert.Equal(zoom, renderer.Zoom);
            Assert.Equal(before, CubeStateCodec.Fingerprint(cube));
        }
    }

    [Fact]
    public void Mixed_even_centers_reject_color_presets_without_partially_changing_the_view()
    {
        var cube = new CubeNxN(4); CubeColorScheme.ResetForPlay(cube);
        cube.RotateLayer(LayerAxis.X, cube.Layers[1], true);
        var renderer = new CubeRenderer(); renderer.Rotate(0.3f, 0.7f);
        var before = renderer.CaptureView();
        string colors = CubeStateCodec.Fingerprint(cube);
        Assert.False(renderer.TrySetViewPreset(CubeViewPreset.GreenFront, cube));
        Assert.False(renderer.TrySetViewPreset(CubeViewPreset.GreenRed, cube));
        Assert.Equal(before.Xx, renderer.CaptureView().Xx);
        Assert.Equal(before.Yz, renderer.CaptureView().Yz);
        Assert.Equal(before.Zx, renderer.CaptureView().Zx);
        Assert.Equal(colors, CubeStateCodec.Fingerprint(cube));
        Assert.True(renderer.TrySetViewPreset(CubeViewPreset.Reference, cube));
    }

    [Fact]
    public void Angle_only_reset_restores_reference_direction_and_preserves_current_zoom()
    {
        var renderer = new CubeRenderer();
        renderer.Rotate(1.4f, -2.3f);
        renderer.ZoomByWheel(4);
        float zoom = renderer.Zoom;
        renderer.ResetViewAngle();
        var actual = renderer.CaptureView();
        var expected = new CubeRenderer().CaptureView();

        Assert.Equal(zoom, renderer.Zoom);
        Assert.True(zoom > 1f);
        Assert.Equal("Front", renderer.GetFrontFaceName());
        Assert.Equal(new[] { expected.Xx, expected.Xy, expected.Xz, expected.Yx, expected.Yy, expected.Yz, expected.Zx, expected.Zy, expected.Zz },
            new[] { actual.Xx, actual.Xy, actual.Xz, actual.Yx, actual.Yy, actual.Yz, actual.Zx, actual.Zy, actual.Zz });
    }

    [Fact]
    public void Reset_restores_the_reference_front_top_right_angle_and_unit_zoom()
    {
        var renderer = new CubeRenderer();
        renderer.Rotate(1.4f, -2.3f);
        renderer.ZoomByWheel(8);
        renderer.ResetView();
        var view = renderer.CaptureView();

        Assert.Equal(1f, renderer.Zoom);
        Assert.Equal("Front", renderer.GetFrontFaceName());
        Assert.InRange(view.Yz, -0.60f, -0.45f); // U is the visible upper face.
        Assert.InRange(view.Xz, -0.50f, -0.35f); // Right face is visible.
        Assert.InRange(view.Zz, 0.70f, 0.80f);   // Front remains the dominant face.

        var camera = new Camera();
        PointF Project(Vector3 point)
        {
            var transformed = new Vector3(
                view.Xx * point.X + view.Yx * point.Y + view.Zx * point.Z,
                view.Xy * point.X + view.Yy * point.Y + view.Zy * point.Z,
                view.Xz * point.X + view.Yz * point.Y + view.Zz * point.Z);
            return camera.Project(transformed, 1000, 1000).screen;
        }
        var topLeft = Project(new Vector3(-1.45f, 1.45f, -1.45f));
        var topRight = Project(new Vector3(1.45f, 1.45f, -1.45f));
        var bottomLeft = Project(new Vector3(-1.45f, -1.45f, -1.45f));
        // Match the reference's front horizontal and vertical edge slopes.
        Assert.InRange((topRight.Y - topLeft.Y) / (topRight.X - topLeft.X), 0.12f, 0.16f);
        Assert.InRange((bottomLeft.X - topLeft.X) / (bottomLeft.Y - topLeft.Y), 0.30f, 0.36f);
        Assert.Equal((CubeGame.Avalonia.Scene.LayerAxis.Y, 1), renderer.ResolveViewLayer(CubeGame.Avalonia.Scene.LayerAxis.Y, 1));
    }

    [Fact]
    public void World_up_projects_up_and_legacy_views_reset_without_losing_zoom()
    {
        var camera = new Camera();
        Assert.True(camera.Project(Vector3.UnitY, 1000, 1000).screen.Y < camera.Project(Vector3.Zero, 1000, 1000).screen.Y);
        var renderer = new CubeRenderer();
        renderer.RestoreView(new ViewState { Xx = 1, Yy = 1, Zz = 1, Zoom = 1.5f });
        Assert.Equal(1.5f, renderer.Zoom);
        Assert.Equal(new CubeRenderer().CaptureView().Yz, renderer.CaptureView().Yz);
        Assert.Equal(1, renderer.CaptureView().ProjectionVersion);
    }
}
