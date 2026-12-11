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
                     SolveController solver, bool showFrontFace = true, bool greenFront = false, int bottomControlsHeight = 0)
    {
        DrawText(dc, ReferenceLabel(greenFront), new Typeface("Segoe UI"), 12,
            new SolidColorBrush(Colors.LightGray), 19, 8);
        // 보기 위치 변경 안내: 가운데 큐브 보드의 왼쪽 위에 작은 글씨 두 줄(스텝 패널 기본 위치는 오른쪽 위).
        var hint = new SolidColorBrush(Color.FromRgb(150, 172, 198));
        for (int i = 0; i < ViewDragHint.Length; i++)
            DrawText(dc, ViewDragHint[i], new Typeface("Segoe UI"), 10, hint, ViewDragHintLeft, ViewDragHintTop + i * 13);
        if (showFrontFace) DrawFrontFace(dc, w, h - bottomControlsHeight, frontFace);

        // 솔루션 직접 입력 패널 (왼쪽 하단)
        SolutionPanelOverlay.Draw(dc, w, h, solver);

        DrawSignature(dc, h);
    }

    public const float ViewDragHintTop = 34; // 정면 기준 표시 아래
    public const float ViewDragHintLeft = 312; // 왼쪽 조작부(300px) 바로 오른쪽, 큐브 보드 안
    public static readonly string[] ViewDragHint =
    [
        "위치 변경: 마우스 오른쪽 버튼으로 끌거나",
        "왼쪽 보기 버튼으로 5°씩 조절하세요.",
    ];

    public static string ReferenceLabel(bool greenFront) => greenFront
        ? "기본 방향: U 흰색 · F 녹색 · R 빨강"
        : "기본 방향: U 흰색 · F 주황 · R 녹색";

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
        string text = $"이다안 큐브 by 월평동 이상목 · {AppVersion.Display}";
        float x = 20, y = h - 20;
        DrawText(dc, text, font, 12, shadow, x + 1, y + 1);
        DrawText(dc, text, font, 12, brush,  x,     y);
    }

    private static void DrawText(DrawingContext dc, string text, Typeface font,
                                  float size, IBrush brush, float x, float y)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, font, size, brush);
        dc.DrawText(ft, new Point(x, y));
    }

}
