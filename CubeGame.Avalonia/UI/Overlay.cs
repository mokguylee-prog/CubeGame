using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Game;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;
using CubeGame.Avalonia.UI;

namespace CubeGame.Avalonia.UI;

/// <summary>
/// 게임 HUD 렌더링 전담 클래스.
/// 풀이 UI는 MainWindow의 네이티브 CubeSolvePanel에서 표시합니다.
/// </summary>
public class Overlay
{
    // ── 그리기 진입점 ───────────────────────────────────────────────────
    public void Draw(DrawingContext dc, int w, int h,
                     GameState state, string frontFace,
                     SolveController solver)
    {
        DrawTopBar(dc, state);
        DrawActionButtons(dc, state);
        DrawFrontFace(dc, w, h, frontFace);

        // 솔루션 직접 입력 패널 (왼쪽 하단)
        SolutionPanelOverlay.Draw(dc, w, h, solver);

        if (!string.IsNullOrEmpty(state.LastResult))
            DrawResult(dc, w, h, state.LastResult);
        DrawSignature(dc, h);
    }

    // ── 히트 테스트 ─────────────────────────────────────────────────────
    public static bool TryHitModeButton(Point point, out CubeMode mode)
    {
        if (StandardButtonRect.Contains(point)) { mode = CubeMode.Standard; return true; }
        if (CurrentButtonRect.Contains(point))  { mode = CubeMode.Current;  return true; }
        mode = CubeMode.Standard;
        return false;
    }

    public static bool HitSelectButton(Point point)    => SelectButtonRect.Contains(point);
    public static bool HitRotationButton(Point point)  => RotationButtonRect.Contains(point);
    public static bool HitCubeResetButton(Point point) => CubeResetButtonRect.Contains(point);
    // 풀이 패널은 별도의 네이티브 Avalonia 컨트롤에서 입력을 처리합니다.

    // ── 상단 바 ─────────────────────────────────────────────────────────
    private static void DrawTopBar(DrawingContext dc, GameState state)
    {
        float x = 20, y = 15;
        var white = new SolidColorBrush(Colors.White);
        var gold  = new SolidColorBrush(Colors.Gold);
        var gray  = new SolidColorBrush(Colors.LightGray);
        var cyan  = new SolidColorBrush(Colors.Cyan);
        var font  = new Typeface("Segoe UI");
        var bold  = new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold);

        DrawText(dc, $"Score: {state.Score}",         bold, 16, white, x, y); y += 22;
        DrawText(dc, $"Match: {state.TargetFace}",    bold, 18, gold,  x, y); y += 24;
        DrawText(dc, $"Accuracy: {state.AccuracyText}", font, 12, gray, x, y); y += 16;
        DrawText(dc, state.ComboText,                 bold, 14, cyan,  x, y);
    }

    // ── 조작 버튼들 ─────────────────────────────────────────────────────
    private static void DrawActionButtons(DrawingContext dc, GameState state)
    {
        DrawButton(dc, StandardButtonRect,  "Standard cube",
            state.Mode == CubeMode.Standard);
        DrawButton(dc, CurrentButtonRect,   "Current cube",
            state.Mode == CubeMode.Current);
        DrawButton(dc, SelectButtonRect,    "Select",       false);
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

    private static void DrawResult(DrawingContext dc, int w, int h, string result)
    {
        var color = result == "Match!" ? Colors.Lime : Colors.Red;
        var ft = new FormattedText(result, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold),
            24, new SolidColorBrush(color));
        dc.DrawText(ft, new Point(w / 2f + 40 - ft.Width / 2, h / 2f - 100));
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
    private static Rect StandardButtonRect  => new(20, 154, 126, 32);
    private static Rect CurrentButtonRect   => new(154, 154, 120, 32);
    private static Rect SelectButtonRect    => new(20, 194, 254, 34);
    private static Rect RotationButtonRect  => new(20, 236, 254, 34);
    private static Rect CubeResetButtonRect => new(20, 278, 254, 34);
}
