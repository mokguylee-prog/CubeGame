using System;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    public bool TrySetViewPreset(CubeViewPreset preset, CubeNxN cube)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (preset == CubeViewPreset.Reference)
        {
            ClosePeek(); ResetViewAngle();
            return true;
        }

        // Use current center colors, so a previously reoriented cube still shows green in front.
        if (!CubeColorScheme.TryGetGreenFrame(cube, out var frame)) return false;

        Vector3 View(Vector3 axis)
        {
            var local = new Vector3(Vector3.Dot(axis, frame.Right), Vector3.Dot(axis, frame.Up), -Vector3.Dot(axis, frame.Front));
            return preset == CubeViewPreset.GreenFront ? local : DefaultView(local);
        }
        ClosePeek();
        _viewX = View(Vector3.UnitX);
        _viewY = View(Vector3.UnitY);
        _viewZ = View(Vector3.UnitZ);
        return true;
    }

}
