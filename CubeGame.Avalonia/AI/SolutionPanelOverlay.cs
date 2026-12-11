using System;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using CubeGame.Avalonia.UI;

namespace CubeGame.Avalonia.AI;

/// <summary>
/// 솔루션 직접 입력 패널 — 왼쪽 하단에 독립 패널로 표시.
///
/// 레이아웃 (패널 기준):
///   y=  9 : "🔧 솔루션 직접 입력" 제목
///   y= 35 : 네이티브 TextBox (36px)
///   y= 79 : 붙여넣기 / 실행 / 지우기 (26px)
///   y=113 : 파싱/검증 상태 (2줄)
///   패널 크기: 278 × 148, 보기 조절 아래에 10px 간격으로 배치.
///
/// TextBox와 버튼은 MainWindow.cs의 네이티브 컨트롤로 배치합니다.
/// </summary>
public static class SolutionPanelOverlay
{
    // ── 왼쪽 조작부와 같은 간격으로 배치 ─────────────────────────
    public static Rect Panel => new(LeftPanelLayout.Left, LeftPanelLayout.InputTop, LeftPanelLayout.Width, 148);

    // TextBox 영역 (네이티브 컨트롤과 픽셀 단위 일치)
    //   HorizontalAlignment=Left, VerticalAlignment=Top; Top = Panel.Y + 35.
    public const double TextBoxLeft        = LeftPanelLayout.Left + 9;
    public const double TextBoxTop         = LeftPanelLayout.InputTop + 35;
    public const double ButtonsTop         = LeftPanelLayout.InputTop + 79;
    public const double TextBoxWidth       = LeftPanelLayout.Width - 18;
    public const double TextBoxHeight      = 36;

    // ── 그리기 ──────────────────────────────────────────────────────
    public static void Draw(DrawingContext dc, int w, int h, SolveController solver)
    {
        var p = Panel;

        // 배경 (초록 계열 테두리 → 솔루션 패널 구분)
        dc.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(215, 6, 12, 22)),
            new Pen(new SolidColorBrush(Color.FromArgb(180, 60, 190, 80)), 1.5),
            p, 8, 8);

        // 제목 + 표기법 레이블
        DrawSmallText(dc, "솔루션 직접 입력", p.X + 9, p.Y + 9,
            Color.FromArgb(255, 255, 255, 255), 13f, bold: true);
        DrawSmallText(dc, "싱마스터 표기", p.Right - 9 - 80, p.Y + 10,
            Color.FromArgb(160, 140, 200, 255), 9.5f);

        // TextBox 구역 배경 힌트 (실제 TextBox는 네이티브 컨트롤)
        var tbRect = new Rect(p.X + 9, p.Y + 35, p.Width - 18, TextBoxHeight);
        dc.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(60, 20, 40, 80)),
            new Pen(new SolidColorBrush(Color.FromArgb(80, 70, 130, 220)), 1),
            tbRect, 4, 4);

        // 상태 메시지
        DrawStatus(dc, p, solver.SolutionStatus);
    }

    // ── 상태 텍스트 (파싱 결과 / 검증 결과) ────────────────────────
    private static void DrawStatus(DrawingContext dc, Rect panel, string status)
    {
        if (string.IsNullOrEmpty(status)) return;

        var lines = status.Replace("\r\n", "\n").Split('\n');
        double y = panel.Y + 113;
        for (int i = 0; i < Math.Min(lines.Length, 2); i++)
        {
            var line  = lines[i].Trim();
            if (line.Length == 0) continue;
            bool isOk = line.StartsWith("✅");
            bool isErr = line.StartsWith("❌") || line.StartsWith("⚠️");
            var color = isOk  ? Color.FromArgb(220, 100, 240, 120)
                      : isErr ? Color.FromArgb(220, 255, 130,  80)
                              : Color.FromArgb(200, 190, 210, 250);
            DrawSmallText(dc, Truncate(line, 40), panel.X + 9, y + i * 13, color, 10.5f);
        }
    }

    // ── 텍스트 헬퍼 ─────────────────────────────────────────────────
    private static void DrawSmallText(
        DrawingContext dc, string text, double x, double y,
        Color color, float size = 11f, bool bold = false)
    {
        var weight = bold ? FontWeight.SemiBold : FontWeight.Normal;
        var font   = new Typeface("Segoe UI", FontStyle.Normal, weight);
        var ft     = new FormattedText(text, CultureInfo.CurrentCulture,
                         FlowDirection.LeftToRight, font, size,
                         new SolidColorBrush(color));
        dc.DrawText(ft, new Point(x, y));
    }

    private static string Truncate(string s, int max)
        => s.Length <= max ? s : s[..(max - 1)] + "…";
}
