using System;

namespace CubeGame.Avalonia.Render;

/// <summary>
/// 보기 버튼으로 시점을 바꿀 때 카메라를 즉시 바꾸지 않고, 이전 각도에서 새 각도까지
/// 한 축 둘레의 가장 짧은 회전으로 부드럽게 돌립니다. 저장·표기·배치는 처음부터 목적지 기준입니다.
/// </summary>
public partial class CubeRenderer
{
    public const float ViewTransitionSeconds = 0.45f;

    private (Vector3 X, Vector3 Y, Vector3 Z) _transitionFrom;
    private (Vector3 X, Vector3 Y, Vector3 Z)? _transitionTo;
    private Vector3 _transitionAxis;
    private float _transitionAngle;
    private float _transitionProgress;

    internal (Vector3 X, Vector3 Y, Vector3 Z) ViewBasis => (_viewX, _viewY, _viewZ);
    public bool IsViewTransitioning => _transitionTo is not null;

    /// <summary>현재(이미 목적지로 바뀐) 보기를 목적지로 두고, 주어진 이전 각도부터 애니메이션을 시작합니다.</summary>
    internal void AnimateViewFrom((Vector3 X, Vector3 Y, Vector3 Z) from)
    {
        (Vector3 X, Vector3 Y, Vector3 Z) to = (_viewX, _viewY, _viewZ);
        // R = Σ to_i ⊗ from_i: 이전 basis를 목적지 basis로 옮기는 회전 행렬.
        float m00 = 0, m01 = 0, m02 = 0, m10 = 0, m11 = 0, m12 = 0, m20 = 0, m21 = 0, m22 = 0;
        void Add(Vector3 a, Vector3 b)
        {
            m00 += a.X * b.X; m01 += a.X * b.Y; m02 += a.X * b.Z;
            m10 += a.Y * b.X; m11 += a.Y * b.Y; m12 += a.Y * b.Z;
            m20 += a.Z * b.X; m21 += a.Z * b.Y; m22 += a.Z * b.Z;
        }
        Add(to.X, from.X); Add(to.Y, from.Y); Add(to.Z, from.Z);
        float cos = Math.Clamp((m00 + m11 + m22 - 1) / 2, -1, 1);
        float angle = MathF.Acos(cos);
        if (angle < 0.001f) { _transitionTo = null; return; } // 이미 같은 각도면 움직이지 않습니다.
        Vector3 axis;
        if (MathF.Sin(angle) > 0.01f)
            axis = new Vector3(m21 - m12, m02 - m20, m10 - m01) / (2 * MathF.Sin(angle));
        else
        {
            // 거의 180°: (R+I)/2 = k kᵀ 에서 가장 큰 대각 성분의 열로 축을 구합니다.
            float xx = (m00 + 1) / 2, yy = (m11 + 1) / 2, zz = (m22 + 1) / 2;
            axis = xx >= yy && xx >= zz ? new Vector3(xx, (m01 + m10) / 4, (m02 + m20) / 4)
                : yy >= zz ? new Vector3((m01 + m10) / 4, yy, (m12 + m21) / 4)
                : new Vector3((m02 + m20) / 4, (m12 + m21) / 4, zz);
        }
        _transitionAxis = axis.Normalized();
        _transitionAngle = angle;
        _transitionFrom = from;
        _transitionTo = to;
        _transitionProgress = 0;
        (_viewX, _viewY, _viewZ) = from;
    }

    /// <summary>애니메이션을 진행합니다. 이번 호출로 끝났으면 true입니다.</summary>
    public bool AdvanceViewTransition(float seconds)
    {
        if (_transitionTo is not { } to) return false;
        _transitionProgress = MathF.Min(1, _transitionProgress + seconds / ViewTransitionSeconds);
        if (_transitionProgress >= 1) { CompleteViewTransition(); return true; }
        float t = _transitionProgress, eased = t * t * (3 - 2 * t);
        float angle = _transitionAngle * eased;
        _viewX = RotateAround(_transitionFrom.X, angle);
        _viewY = RotateAround(_transitionFrom.Y, angle);
        _viewZ = RotateAround(_transitionFrom.Z, angle);
        return false;
    }

    /// <summary>진행 중인 시점 애니메이션을 목적지에서 끝냅니다(드래그·반전·다른 보기 선택 전).</summary>
    public void CompleteViewTransition()
    {
        if (_transitionTo is not { } to) return;
        (_viewX, _viewY, _viewZ) = to;
        _transitionTo = null;
    }

    private Vector3 RotateAround(Vector3 v, float angle)
    {
        var k = _transitionAxis;
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        return v * c + Vector3.Cross(k, v) * s + k * (Vector3.Dot(k, v) * (1 - c));
    }
}
