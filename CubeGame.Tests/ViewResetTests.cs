using CubeGame.Avalonia;
using CubeGame.Avalonia.Render;

namespace CubeGame.Tests;

public class ViewResetTests
{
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
