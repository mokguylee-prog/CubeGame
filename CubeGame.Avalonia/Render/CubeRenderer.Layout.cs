using System;
using Avalonia;

namespace CubeGame.Avalonia.Render;

/// <summary>
/// 스텝 패널처럼 큐브 화면 위에 떠 있는 패널과 큐브가 겹치지 않도록, 큐브(와 펼친 면)를 남는 공간으로
/// 부드럽게 옮기고 공간이 모자랄 때만 줄입니다. 겹치지 않으면 원래 정중앙 위치를 그대로 씁니다.
/// 그리기·스티커 선택·숨은 면 버튼이 같은 변환을 쓰므로 항상 일치합니다.
/// </summary>
public partial class CubeRenderer
{
    // 큐브 둘레의 숨은 면 버튼 자리(좌우 96+18, 위아래 32+18)와 패널과의 여유 간격.
    public const double ButtonReserveX = 114, ButtonReserveY = 50, ObstacleGap = 18;

    /// <summary>큐브가 피해야 할 화면 영역(CubeView 좌표). null이면 피하지 않습니다.</summary>
    public Rect? Obstacle { get; set; }
    /// <summary>하단 층 회전 패널이 열렸을 때 큐브와 숨은 면 버튼을 그 위에 배치합니다.</summary>
    public double BottomOverlayHeight { get; set; }

    private Vector _layoutShift, _layoutTargetShift;
    private double _layoutScale = 1, _layoutTargetScale = 1;

    /// <summary>현재 적용 중인 큐브 이동량(배경 중심도 함께 옮길 때 사용).</summary>
    public Vector LayoutShift => _layoutShift;
    public double LayoutScale => _layoutScale;
    public bool IsLayoutSettled => (_layoutShift - _layoutTargetShift).Length < 0.5 && Math.Abs(_layoutScale - _layoutTargetScale) < 0.002;

    /// <summary>목표 위치로 부드럽게 다가갑니다(약 0.25초).</summary>
    public void AdvanceLayout(float seconds)
    {
        double k = 1 - Math.Exp(-seconds * 14);
        _layoutShift += (_layoutTargetShift - _layoutShift) * k;
        _layoutScale += (_layoutTargetScale - _layoutScale) * k;
        if (IsLayoutSettled) { _layoutShift = _layoutTargetShift; _layoutScale = _layoutTargetScale; }
    }

    /// <summary>애니메이션 없이 바로 목표 위치로 옮깁니다(테스트·첫 표시용).</summary>
    public void SnapLayout() { _layoutShift = _layoutTargetShift; _layoutScale = _layoutTargetScale; }

    /// <summary>
    /// 큐브와 둘레 버튼 자리(footprint)가 장애물(간격 포함)과 겹치면, 큐브 화면 <paramref name="area"/> 안에서 장애물의
    /// 위·아래·왼쪽·오른쪽 중 가장 크게 그릴 수 있는 곳(비슷하면 가장 적게 움직이는 곳)으로 옮길 이동량과 배율을 계산합니다.
    /// </summary>
    internal static (Vector Shift, double Scale) AvoidObstacle(Rect bounds, Rect area, Rect? obstacle)
    {
        if (obstacle is not { } raw || bounds.Width <= 0 || bounds.Height <= 0) return (default, 1);
        var o = raw.Inflate(ObstacleGap);
        var footprint = bounds.Inflate(new Thickness(ButtonReserveX, ButtonReserveY));
        if (!footprint.Intersects(o)) return (default, 1);
        Rect[] regions =
        [
            new(new Point(area.Left, area.Top), new Point(area.Right, Math.Clamp(o.Top, area.Top, area.Bottom))),       // 위
            new(new Point(area.Left, Math.Clamp(o.Bottom, area.Top, area.Bottom)), new Point(area.Right, area.Bottom)), // 아래
            new(new Point(area.Left, area.Top), new Point(Math.Clamp(o.Left, area.Left, area.Right), area.Bottom)),     // 왼쪽
            new(new Point(Math.Clamp(o.Right, area.Left, area.Right), area.Top), new Point(area.Right, area.Bottom)),   // 오른쪽
        ];
        (Vector Shift, double Scale, double Distance)? best = null;
        foreach (var region in regions)
        {
            double roomW = region.Width - 2 * ButtonReserveX, roomH = region.Height - 2 * ButtonReserveY;
            if (roomW < 40 || roomH < 40) continue;
            double scale = Math.Min(1, Math.Min(roomW / bounds.Width, roomH / bounds.Height));
            double halfW = bounds.Width * scale / 2 + ButtonReserveX, halfH = bounds.Height * scale / 2 + ButtonReserveY;
            double cx = Math.Clamp(bounds.Center.X, region.Left + halfW, region.Right - halfW);
            double cy = Math.Clamp(bounds.Center.Y, region.Top + halfH, region.Bottom - halfH);
            var shift = new Vector(cx - bounds.Center.X, cy - bounds.Center.Y);
            double distance = shift.Length;
            if (best is not { } b || scale > b.Scale + 0.02 || Math.Abs(scale - b.Scale) <= 0.02 && distance < b.Distance)
                best = (shift, scale, distance);
        }
        return best is { } chosen ? (chosen.Shift, chosen.Scale) : (default, 1);
    }

    /// <summary>스텝 패널을 피해 큐브를 놓을 수 있는 큐브 화면 전체(좌우 조작부·아래 안내 글자 제외).</summary>
    internal static Rect LayoutArea(int w, int h) => new(306, 8, Math.Max(120, w - 612), Math.Max(220, h - 82));

    private void ApplyObstacleLayout(InspectionScene scene, int w, int h)
    {
        var bounds = scene.LayoutBounds;
        var area = LayoutArea(w, h);
        area = new Rect(area.X, area.Y, area.Width, Math.Max(220, area.Height - BottomOverlayHeight));
        (_layoutTargetShift, _layoutTargetScale) = AvoidObstacle(bounds, area, Obstacle);
        if (_layoutShift == default && _layoutScale == 1) return;
        var center = bounds.Center;
        Point Move(Point p) => center + _layoutShift + (p - center) * _layoutScale;
        void MoveFaces(System.Collections.Generic.List<FaceData> faces)
        {
            for (int i = 0; i < faces.Count; i++)
            {
                var face = faces[i];
                face.Points = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Select(face.Points, Move));
                faces[i] = face;
            }
        }
        MoveFaces(scene.Body); MoveFaces(scene.Peek);
        for (int i = 0; i < scene.Outline.Count; i++) scene.Outline[i] = Move(scene.Outline[i]);
        scene.HingeStart = Move(scene.HingeStart); scene.HingeEnd = Move(scene.HingeEnd);
        if (scene.StableBounds is { } stable) scene.StableBounds = MapRect(stable, Move);
    }
}
