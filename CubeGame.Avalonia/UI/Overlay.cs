using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;

namespace CubeGame.Avalonia.UI;

/// <summary>
/// 큐브 화면 HUD 렌더링 전담 클래스.
/// 풀이 UI는 MainWindow의 네이티브 CubeSolvePanel에서 표시합니다.
/// </summary>
public class Overlay
{
    // ── 그리기 진입점 ───────────────────────────────────────────────────
    public void Draw(DrawingContext dc, int w, int h,
                     GameState state, string frontFace,
                     SolveController solver, bool showFrontFace = true)
    {
        DrawText(dc, "기본 방향: U 흰색 · F 주황 · R 초록", new Typeface("Segoe UI"), 12,
            new SolidColorBrush(Colors.LightGray), 20, 18);
        DrawActionButtons(dc, state);
        if (showFrontFace) DrawFrontFace(dc, w, h, frontFace);

        // 솔루션 직접 입력 패널 (왼쪽 하단)
        SolutionPanelOverlay.Draw(dc, w, h, solver);

        DrawSignature(dc, h);
    }

    // ── 히트 테스트 ─────────────────────────────────────────────────────
    public static bool HitViewResetButton(Point point) => ViewResetButtonRect.Contains(point);
    public static bool HitRotationButton(Point point)  => RotationButtonRect.Contains(point);
    public static bool HitCubeResetButton(Point point) => CubeResetButtonRect.Contains(point);
    // 풀이 패널은 별도의 네이티브 Avalonia 컨트롤에서 입력을 처리합니다.

    // ── 조작 버튼들 ─────────────────────────────────────────────────────
    private static void DrawActionButtons(DrawingContext dc, GameState state)
    {
        DrawButton(dc, ViewResetButtonRect, "시점 초기화", false);
        // The other two positions remain reserved for future controls.
        DrawButton(dc, DummyButton2Rect, "dummy", false);
        DrawButton(dc, DummyButton3Rect, "dummy", false);
        DrawButton(dc, RotationButtonRect,
            state.AutoRotate ? "Rotation: On" : "Rotation: Off", state.AutoRotate);
        DrawButton(dc, CubeResetButtonRect, "Reset cube",   false);
    }

    // ── 기타 HUD 요소 ───────────────────────────────────────────────────
    private static void DrawFrontFace(DrawingContext dc, int w, int h, string face)
    {
        DrawText(dc, $"Front: {face}", new Typeface("Segoe UI"), 12,
            new SolidColorBrush(Colors.LightGray),
            CubeRenderer.GetCubeCenterX(w) - 45,
            CubeRenderer.GetCubeCenterY(h) + 132);
    }

    private static void DrawSignature(DrawingContext dc, int h)
    {
        var brush  = new SolidColorBrush(Color.FromArgb(220, 245, 245, 250));
        var shadow = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        var font   = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold);
        const string text = "이다안 큐브 by 월평동 이상목";
        float x = 20, y = h - 20;
        DrawText(dc, text, font, 12, shadow, x + 1, y + 1);
        DrawText(dc, text, font, 12, brush,  x,     y);
    }

    // ── 레이어 버튼 ─────────────────────────────────────────────────────
    // ── 공통 그리기 헬퍼 ────────────────────────────────────────────────
    private static void DrawButton(DrawingContext dc, Rect rect, string text, bool selected)
    {
        var fillColor   = selected ? Color.FromRgb(55, 115, 190) : Color.FromRgb(42, 45, 58);
        var borderColor = selected ? Colors.White : Color.FromRgb(105, 110, 126);
        dc.DrawRectangle(new SolidColorBrush(fillColor),
            new Pen(new SolidColorBrush(borderColor), selected ? 2 : 1), rect, 6, 6);

        var ft = new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold),
            13, new SolidColorBrush(Colors.White));
        dc.DrawText(ft, new Point(
            rect.X + (rect.Width  - ft.Width)  / 2,
            rect.Y + (rect.Height - ft.Height) / 2));
    }

    private static void DrawText(DrawingContext dc, string text, Typeface font,
                                  float size, IBrush brush, float x, float y)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, font, size, brush);
        dc.DrawText(ft, new Point(x, y));
    }

    // ── 버튼 위치 상수 ──────────────────────────────────────────────────
    private static Rect ViewResetButtonRect => new(20, 154, 126, 32);
    private static Rect DummyButton2Rect    => new(154, 154, 120, 32);
    private static Rect DummyButton3Rect    => new(20, 194, 254, 34);
    private static Rect RotationButtonRect  => new(20, 236, 254, 34);
    private static Rect CubeResetButtonRect => new(20, 278, 254, 34);
}
