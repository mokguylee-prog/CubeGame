using System;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    public bool TrySetViewPreset(CubeViewPreset preset, CubeNxN cube)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (preset == CubeViewPreset.Reference)
        {
            SetViewPreset(preset, CubeNotationFrame.Identity);
            return true;
        }

        // Use current center colors, so a previously reoriented cube still shows green in front.
        var frame = CubeNotationFrame.GreenFront(cube);
        if (frame is null) return false;
        SetViewPreset(preset, frame);
        return true;
    }

    internal void SetViewPreset(CubeViewPreset preset, CubeNotationFrame frame)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        ClosePeek();
        if (preset == CubeViewPreset.Reference) { ResetViewAngle(); return; }

        Vector3 View(Vector3 axis)
        {
            var local = frame.ToDisplay(axis);
            return preset == CubeViewPreset.GreenFront ? local : DefaultView(local);
        }
        _viewX = View(Vector3.UnitX);
        _viewY = View(Vector3.UnitY);
        _viewZ = View(Vector3.UnitZ);
    }

}
