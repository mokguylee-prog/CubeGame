using System;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public sealed class CubeNotationReference
{
    public bool Enabled { get; private set; }
    public CubeViewPreset ViewPreset { get; private set; } = CubeViewPreset.Reference;
    public CubeNotationFrame GreenFrame { get; private set; } = CubeNotationFrame.Identity;
    public CubeNotationFrame ActiveFrame => Enabled ? GreenFrame : CubeNotationFrame.Identity;
    public bool TryApplyViewPreset(CubeViewPreset preset, CubeNxN cube, CubeRenderer renderer)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        // Explicit view selection defines the holding frame; keep it fixed until the next selection.
        bool green = preset != CubeViewPreset.Reference;
        var frame = green ? CubeNotationFrame.GreenFront(cube) : CubeNotationFrame.Identity;
        if (frame is null || !renderer.TrySetViewPreset(preset, cube)) return false;
        if (green) GreenFrame = frame;
        Enabled = green;
        ViewPreset = preset;
        renderer.NotationFrame = ActiveFrame;
        return true;
    }
    public bool SetEnabled(bool enabled, CubeNxN cube, CubeNotationFrame? solutionReference = null)
    {
        if (!enabled) { Enabled = false; ViewPreset = CubeViewPreset.Reference; return true; }
        var frame = solutionReference ?? CubeNotationFrame.GreenFront(cube);
        if (frame is null) return false;
        GreenFrame = frame; Enabled = true;
        if (ViewPreset == CubeViewPreset.Reference) ViewPreset = CubeViewPreset.GreenRed;
        return true;
    }
    public void RestoreSelectedView(CubeNxN cube, CubeRenderer renderer)
    {
        if (Enabled && CubeNotationFrame.GreenFront(cube) is { } frame) GreenFrame = frame;
        // A mixed even center group retains its saved, known holding frame rather than guessing colors.
        renderer.SetViewPreset(ViewPreset, ActiveFrame);
        renderer.NotationFrame = ActiveFrame;
    }
    public int[]? Capture() => Enabled ? GreenFrame.Capture() : null;
    public void Restore(int[]? axes, CubeViewPreset? viewPreset = null)
    {
        Enabled = false; GreenFrame = CubeNotationFrame.Identity; ViewPreset = CubeViewPreset.Reference;
        if (viewPreset is { } preset && !Enum.IsDefined(preset)) throw new ArgumentException("저장된 보기 종류가 올바르지 않습니다.");
        if (axes is null) return;
        GreenFrame = CubeNotationFrame.Restore(axes); Enabled = true;
        ViewPreset = viewPreset is CubeViewPreset.GreenFront or CubeViewPreset.GreenRed ? viewPreset.Value : CubeViewPreset.GreenRed;
    }
}
