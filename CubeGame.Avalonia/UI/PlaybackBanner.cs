using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.AI;

namespace CubeGame.Avalonia.UI;

/// <summary>화면 상단 가운데에 해법 재생 순번(몇 번째 / 전체)과 남은 회전 수를 표시합니다.</summary>
public sealed class PlaybackBanner : Border
{
    private readonly TextBlock _count;
    private readonly TextBlock _detail;
    private readonly ProgressBar _bar;
    private string _shown = "";

    public PlaybackBanner(double rightPanelWidth)
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        // 왼쪽 조작부와 오른쪽 풀이 패널 사이, 도움말 버튼 아래에 둡니다.
        Margin = new Thickness(300, 64, rightPanelWidth, 0);
        MinWidth = 260;
        Padding = new Thickness(18, 8, 18, 10);
        CornerRadius = new CornerRadius(10);
        Background = new SolidColorBrush(Color.FromArgb(235, 10, 18, 36));
        BorderBrush = new SolidColorBrush(Color.FromRgb(70, 170, 255));
        BorderThickness = new Thickness(1.5);
        IsHitTestVisible = false;
        IsVisible = false;

        _count = new TextBlock
        {
            FontSize = 26, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _detail = new TextBlock
        {
            FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(170, 215, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };
        _bar = new ProgressBar
        {
            Minimum = 0, Maximum = 1, Height = 6, MinHeight = 6, Margin = new Thickness(0, 6, 0, 0),
            Foreground = new SolidColorBrush(Color.FromRgb(70, 170, 255)),
            Background = new SolidColorBrush(Color.FromRgb(30, 45, 70)),
        };
        var stack = new StackPanel { Spacing = 1 };
        stack.Children.Add(_detail);
        stack.Children.Add(_count);
        stack.Children.Add(_bar);
        Child = stack;
    }

    public void Refresh(SolveController solver)
    {
        IsVisible = solver.IsPlaybackVisible;
        if (!IsVisible) return;
        int total = solver.SolutionTurnCount;
        int position = solver.PlaybackPosition;
        int remaining = total - position;
        string phase = solver.PlaybackStageName;
        string state = solver.IsPlaybackPaused ? "중지됨 · 처리를 누르면 이어서" : $"{solver.ExecutionLabel} 재생 중";
        if (!string.IsNullOrEmpty(phase)) state = phase + "\n" + state;
        string key = $"{state}|{position}|{total}";
        if (key == _shown) return;
        _shown = key;
        _detail.Text = state;
        _count.Text = $"{position} / {total}회 · 남은 {remaining}회";
        _bar.Value = total > 0 ? (double)position / total : 0;
        BorderBrush = new SolidColorBrush(solver.IsPlaybackPaused
            ? Color.FromRgb(200, 150, 60) : Color.FromRgb(70, 170, 255));
    }
}
