using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public sealed class CubeNotationReference
{
    public bool Enabled { get; private set; }
    public CubeNotationFrame GreenFrame { get; private set; } = CubeNotationFrame.Identity;
    public CubeNotationFrame ActiveFrame => Enabled ? GreenFrame : CubeNotationFrame.Identity;
    public bool TryApplyViewPreset(CubeViewPreset preset, CubeNxN cube, CubeRenderer renderer)
    {
        // Explicit view selection defines the holding frame; keep it fixed until the next selection.
        bool green = preset != CubeViewPreset.Reference;
        var frame = green ? CubeNotationFrame.GreenFront(cube) : CubeNotationFrame.Identity;
        if (frame is null || !renderer.TrySetViewPreset(preset, cube)) return false;
        if (green) GreenFrame = frame;
        Enabled = green;
        renderer.NotationFrame = ActiveFrame;
        return true;
    }
    public bool SetEnabled(bool enabled, CubeNxN cube, CubeNotationFrame? solutionReference = null)
    {
        if (!enabled) { Enabled = false; return true; }
        var frame = solutionReference ?? CubeNotationFrame.GreenFront(cube);
        if (frame is null) return false;
        GreenFrame = frame; Enabled = true;
        return true;
    }
    public void RefreshForCube(CubeNxN cube)
    {
        if (Enabled && CubeNotationFrame.GreenFront(cube) is { } frame) GreenFrame = frame;
    }
    public int[]? Capture() => Enabled ? GreenFrame.Capture() : null;
    public void Restore(int[]? axes)
    {
        Enabled = false; GreenFrame = CubeNotationFrame.Identity;
        if (axes is null) return;
        GreenFrame = CubeNotationFrame.Restore(axes); Enabled = true;
    }
}
