namespace CubeGame.Avalonia.UI;

/// <summary>Shared spacing and positions for the left control column.</summary>
public static class LeftPanelLayout
{
    public const double Left = 10, Width = 278, Gap = 10, Padding = 8, InnerGap = 8, ButtonHeight = 32;
    public const double HelpTop = 36;
    public const double SizeTop = HelpTop + ButtonHeight + Gap;
    public const double ScrambleTop = SizeTop + ButtonHeight + Gap;
    public const double ScrambleHeight = 220;
    public const double ViewTop = ScrambleTop + ScrambleHeight + Gap;
    public const double ViewHeight = 156;
    public const double NudgeTop = ViewTop + ViewHeight + Gap;
    public const double NudgeHeight = 180;
    public const double InputTop = NudgeTop + NudgeHeight + Gap;
}
