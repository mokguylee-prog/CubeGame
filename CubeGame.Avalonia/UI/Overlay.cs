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
                     SolveController solver, bool showFrontFace = true, bool greenFront = false)
    {
        DrawText(dc, ReferenceLabel(greenFront), new Typeface("Segoe UI"), 12,
            new SolidColorBrush(Colors.LightGray), 20, 18);
        // 보기 위치 변경 안내: 가운데 큐브 보드의 왼쪽 위에 작은 글씨 두 줄(스텝 패널 기본 위치는 오른쪽 위).
        var hint = new SolidColorBrush(Color.FromRgb(150, 172, 198));
        for (int i = 0; i < ViewDragHint.Length; i++)
            DrawText(dc, ViewDragHint[i], new Typeface("Segoe UI"), 10, hint, ViewDragHintLeft, 10 + i * 13);
        DrawActionButtons(dc, state);
        if (showFrontFace) DrawFrontFace(dc, w, h, frontFace);

        // 솔루션 직접 입력 패널 (왼쪽 하단)
        SolutionPanelOverlay.Draw(dc, w, h, solver);

        DrawSignature(dc, h);
    }

    public const float ViewDragHintLeft = 312; // 왼쪽 조작부(300px) 바로 오른쪽, 큐브 보드 안
    public static readonly string[] ViewDragHint =
    [
        "위치 변경: 마우스(오른쪽 버튼)로",
        "큐브를 잡고 시계 · 반시계 방향으로",
        "마우스를 움직이세요.",
    ];

    public static string ReferenceLabel(bool greenFront) => greenFront
        ? "기본 방향: U 흰색 · F 녹색 · R 빨강"
        : "기본 방향: U 흰색 · F 주황 · R 녹색";

    // ── 히트 테스트 ─────────────────────────────────────────────────────
    public static bool HitRotationButton(Point point)  => RotationButtonRect.Contains(point);
    public static bool HitCubeResetButton(Point point) => CubeResetButtonRect.Contains(point);
    // 풀이 패널은 별도의 네이티브 Avalonia 컨트롤에서 입력을 처리합니다.

    // ── 조작 버튼들 ─────────────────────────────────────────────────────
    private static void DrawActionButtons(DrawingContext dc, GameState state)
    {
        DrawButton(dc, RotationButtonRect,
            state.AutoRotate ? "자동 회전: 켜짐" : "자동 회전: 꺼짐", state.AutoRotate);
        DrawButton(dc, CubeResetButtonRect, "큐브 초기화",   false);
    }

    // ── 기타 HUD 요소 ───────────────────────────────────────────────────
    private static void DrawFrontFace(DrawingContext dc, int w, int h, string face)
    {
        string letter = face switch { "Front" => "F", "Back" => "B", "Left" => "L", "Right" => "R", "Top" => "U", "Bottom" => "D", _ => face };
        DrawText(dc, $"현재 정면: {letter}", new Typeface("Segoe UI"), 12,
            new SolidColorBrush(Colors.LightGray),
            CubeRenderer.GetCubeCenterX(w) - 45,
            h - 64);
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
    private static Rect RotationButtonRect  => new(20, 446, 254, 34);
    private static Rect CubeResetButtonRect => new(20, 488, 254, 34);
}
