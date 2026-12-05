namespace CubeGame.Avalonia.Render;

public sealed class ViewState
{
    // Missing in old saves that used an upside-down screen projection.
    public int ProjectionVersion { get; set; }
    // Old save files omit this field and keep the original 100% view.
    public float Zoom { get; set; } = 1f;
    public float Xx { get; set; }
    public float Xy { get; set; }
    public float Xz { get; set; }
    public float Yx { get; set; }
    public float Yy { get; set; }
    public float Yz { get; set; }
    public float Zx { get; set; }
    public float Zy { get; set; }
    public float Zz { get; set; }
}
