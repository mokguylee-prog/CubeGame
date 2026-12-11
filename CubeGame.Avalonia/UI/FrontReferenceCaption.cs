using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.UI;

/// <summary>The selected notation front, always visible at the cube board's upper left.</summary>
public sealed class FrontReferenceCaption : TextBlock
{
    private readonly Run _colorName = new() { FontWeight = FontWeight.Bold };

    public FrontReferenceCaption()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(312, 10, 0, 0);
        FontSize = 16;
        Foreground = Brushes.White;
        IsHitTestVisible = false;
        Inlines!.Add(_colorName);
        Inlines.Add(new Run(" 정면 기준"));
        SetReference(false);
    }

    public void SetReference(bool greenFront)
    {
        string name = greenFront ? "녹색" : "주황";
        _colorName.Text = name;
        _colorName.Foreground = new SolidColorBrush(CubeColorScheme.Choices.Single(c => c.Code == (greenFront ? 'G' : 'O')).Color);
        AutomationProperties.SetName(this, $"{name} 정면 기준");
    }
}
