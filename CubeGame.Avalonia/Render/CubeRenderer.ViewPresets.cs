using System;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    // 녹색 정면은 녹색 면을 정면에 두되 화면에서 약 15° 기울어 보이게 윗면·오른쪽 면을 살짝 보여 줍니다.
    // 원근 투영이 큐브 가장자리에서 약 18°를 가리므로 실제 회전각은 그만큼 더 크게 둡니다
    // (회전 15°만 주면 옆면이 거의 보이지 않습니다).
    public const float GreenFrontPitchDegrees = 25f;
    public const float GreenFrontYawDegrees = 20f;
    private static Vector3 GreenFrontTilt(Vector3 axis)
        => axis.RotateX(-GreenFrontPitchDegrees * MathF.PI / 180f).RotateY(GreenFrontYawDegrees * MathF.PI / 180f);

    public bool TrySetViewPreset(CubeViewPreset preset, CubeNxN cube)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (preset == CubeViewPreset.Reference)
        {
            // 현재 센터색 기준 흰색 위·주황 앞·녹색 오른쪽. 판별할 수 없으면 고정 모델 축의 기본 각도입니다.
            SetViewPreset(preset, CubeNotationFrame.ReferenceFront(cube) ?? CubeNotationFrame.Identity);
            return true;
        }

        // Use current center colors, so a previously reoriented cube still shows green in front.
        var frame = CubeNotationFrame.GreenFront(cube);
        if (frame is null) return false;
        SetViewPreset(preset, frame);
        return true;
    }

    /// <summary>
    /// 180° 위아래 반전에 쓸 큐브 축: 화면 위아래를 향한 축을 제외하고 보는 사람 쪽을 가장 많이 향한 축입니다.
    /// 이 축으로 180° 돌리면 정면 면은 그대로이고 윗면·아랫면(예: 흰색↔노랑)과 좌우 면이 바뀝니다.
    /// </summary>
    public int UpsideDownFlipAxis()
    {
        CompleteViewTransition();
        var views = new[] { _viewX, _viewY, _viewZ };
        int up = 0;
        for (int i = 1; i < 3; i++) if (MathF.Abs(views[i].Y) > MathF.Abs(views[up].Y)) up = i;
        int front = -1;
        for (int i = 0; i < 3; i++)
            if (i != up && (front < 0 || MathF.Abs(views[i].Z) > MathF.Abs(views[front].Z))) front = i;
        return front;
    }

    /// <summary>큐브를 자기 축(0=X,1=Y,2=Z) 둘레로 돌린 것처럼 보기만 회전합니다. 배치·표기 기준은 바뀌지 않습니다.</summary>
    public void RotateAboutModelAxis(int axis, float angle)
    {
        if (axis is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(axis));
        if (angle == 0) return;
        CompleteViewTransition();
        ClosePeek();
        var views = new[] { _viewX, _viewY, _viewZ };
        int a = (axis + 1) % 3, b = (axis + 2) % 3;
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        var va = views[a];
        var vb = views[b];
        views[a] = va * c + vb * s;
        views[b] = vb * c - va * s;
        (_viewX, _viewY, _viewZ) = (views[0], views[1], views[2]);
    }

    internal void SetViewPreset(CubeViewPreset preset, CubeNotationFrame frame)
    {
        if (!Enum.IsDefined(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        ClosePeek();
        CompleteViewTransition();
        if (preset == CubeViewPreset.Reference && frame.IsIdentity) { ResetViewAngle(); return; }

        Vector3 View(Vector3 axis)
        {
            var local = frame.ToDisplay(axis);
            return preset == CubeViewPreset.GreenFront ? GreenFrontTilt(local) : DefaultView(local); // Reference·GreenRed
        }
        _viewX = View(Vector3.UnitX);
        _viewY = View(Vector3.UnitY);
        _viewZ = View(Vector3.UnitZ);
    }

}
