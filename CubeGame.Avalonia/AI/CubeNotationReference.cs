using System;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public sealed class CubeNotationReference
{
    public bool Enabled { get; private set; }
    public CubeViewPreset ViewPreset { get; private set; } = CubeViewPreset.Reference;
    public CubeNotationFrame GreenFrame { get; private set; } = CubeNotationFrame.Identity;
    // 시점 초기화(Reference)의 흰색 U·주황 F·녹색 R 기준. 센터가 표준 위치면 Identity입니다.
    public CubeNotationFrame ReferenceFrame { get; private set; } = CubeNotationFrame.Identity;
    public CubeNotationFrame ActiveFrame => Enabled ? GreenFrame : ReferenceFrame;
    public bool TryApplyViewPreset(CubeViewPreset preset, CubeNxN cube, CubeRenderer renderer)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        // Explicit view selection defines the holding frame; keep it fixed until the next selection.
        bool green = preset != CubeViewPreset.Reference;
        // 시점 초기화도 현재 센터색으로 흰색이 위에 오게 맞춥니다. 센터가 섞여 판별할 수 없으면 고정 모델 축을 씁니다.
        var frame = green ? CubeNotationFrame.GreenFront(cube) : CubeNotationFrame.ReferenceFront(cube) ?? CubeNotationFrame.Identity;
        if (frame is null || !renderer.TrySetViewPreset(preset, cube)) return false;
        if (green) GreenFrame = frame;
        else ReferenceFrame = frame;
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
        else if (!Enabled && CubeNotationFrame.ReferenceFront(cube) is { } reference) ReferenceFrame = reference;
        // A mixed even center group retains its saved, known holding frame rather than guessing colors.
        renderer.SetViewPreset(ViewPreset, ActiveFrame);
        renderer.NotationFrame = ActiveFrame;
    }
    public int[]? Capture() => Enabled ? GreenFrame.Capture() : null;
    public int[]? CaptureReference() => ReferenceFrame.IsIdentity ? null : ReferenceFrame.Capture();
    public void CopyFrom(CubeNotationReference other)
    {
        Enabled = other.Enabled; ViewPreset = other.ViewPreset;
        GreenFrame = other.GreenFrame; ReferenceFrame = other.ReferenceFrame;
    }
    public void Restore(int[]? axes, CubeViewPreset? viewPreset = null, int[]? referenceAxes = null)
    {
        Enabled = false; GreenFrame = CubeNotationFrame.Identity; ViewPreset = CubeViewPreset.Reference;
        ReferenceFrame = CubeNotationFrame.Identity;
        if (referenceAxes is not null) ReferenceFrame = CubeNotationFrame.Restore(referenceAxes);
        if (viewPreset is { } preset && !Enum.IsDefined(preset)) throw new ArgumentException("저장된 보기 종류가 올바르지 않습니다.");
        if (axes is null) return;
        GreenFrame = CubeNotationFrame.Restore(axes); Enabled = true;
        ViewPreset = viewPreset is CubeViewPreset.GreenFront or CubeViewPreset.GreenRed ? viewPreset.Value : CubeViewPreset.GreenRed;
    }
}
