using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.UI;

/// <summary>Controls around the cube follow the three faces hidden by the current view.</summary>
public sealed class FacePeekPanel : Canvas
{
    private readonly Dictionary<FaceDir, Button> _buttons = new();
    private static readonly IBrush Normal = new SolidColorBrush(Color.FromRgb(31, 47, 68));
    private static readonly IBrush Active = new SolidColorBrush(Color.FromRgb(26, 106, 145));

    public FacePeekPanel(Action<FaceDir> toggle)
    {
        foreach (var face in Enum.GetValues<FaceDir>())
        {
            var button = new Button
            {
                IsVisible = false,
                Content = CubeRenderer.FacePeekName(face), Tag = face,
                FontSize = 12, Padding = new Thickness(8, 5),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = Normal, Foreground = Brushes.White,
            };
            button.Click += (_, _) => toggle(face);
            ToolTip.SetTip(button, "이 방향으로 면을 약 45도 펼칩니다. 다시 누르면 접힙니다. 펼친 칸을 눌러 색상을 변경하세요.");
            Children.Add(button); _buttons.Add(face, button);
        }
    }

    public void Refresh(IReadOnlyDictionary<FaceDir, Rect> positions, FaceDir? expanded, bool busy,
        CubeNotationFrame? notationFrame = null)
    {
        foreach (var (face, button) in _buttons)
        {
            if (!positions.TryGetValue(face, out var bounds)) { button.IsVisible = false; continue; }
            button.IsVisible = true;
            SetLeft(button, bounds.X); SetTop(button, bounds.Y);
            button.Width = bounds.Width; button.Height = bounds.Height;
            var displayed = (notationFrame ?? CubeNotationFrame.Identity).ToDisplay(face);
            string name = displayed switch { FaceDir.Left => "왼쪽 L", FaceDir.Right => "오른쪽 R", FaceDir.Back => "뒷면 B",
                FaceDir.Down => "아래 D", FaceDir.Up => "위 U", _ => "앞면 F" };
            button.Content = expanded == face ? name + " 접기" : name;
            AutomationProperties.SetName(button, $"{CubeRenderer.FacePeekName(displayed)} {(expanded == face ? "접기" : "펼치기")}");
            button.Background = expanded == face ? Active : Normal;
            button.IsEnabled = !busy;
        }
    }
}
