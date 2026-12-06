using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using CubeGame.Avalonia.AI;

namespace CubeGame.Avalonia.UI;

internal sealed class LblSolveChoiceWindow : Window
{
    public LblSolveChoiceWindow(string currentStage)
    {
        Title = "LBL 계산 방식 선택";
        Width = 540;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = new SolidColorBrush(Color.FromRgb(10, 15, 29));
        var layout = new StackPanel { Spacing = 14, Margin = new Thickness(22) };
        layout.Children.Add(new TextBlock
        {
            Text = "LBL을 어디서부터 계산할까요?", FontSize = 20, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
        });
        layout.Children.Add(new TextBlock
        {
            Text = currentStage, FontSize = 14, TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(155, 215, 255)),
        });
        AddChoice("기존 방식", "흰색 아래·녹색 앞 기준으로 기존 7단계 방식으로 계산합니다.", LblStartMode.FromBeginning);
        AddChoice("근접 단계부터", "현재 맞춘 층과 윗면을 판단하고, 완료된 단계는 건너뜁니다.", LblStartMode.NearestStage);
        var cancel = new Button
        {
            Content = "취소", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(20, 8),
        };
        cancel.Click += (_, _) => Close(null);
        layout.Children.Add(cancel);
        Content = layout;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(null); e.Handled = true; } };

        void AddChoice(string label, string description, LblStartMode mode)
        {
            var content = new StackPanel { Spacing = 5 };
            content.Children.Add(new TextBlock { Text = label, FontSize = 16, FontWeight = FontWeight.SemiBold });
            content.Children.Add(new TextBlock { Text = description, FontSize = 12, TextWrapping = TextWrapping.Wrap });
            var button = new Button
            {
                Content = content, Tag = mode, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(14, 12),
                Foreground = Brushes.White,
                Background = new SolidColorBrush(mode == LblStartMode.NearestStage ? Color.FromRgb(25, 105, 65) : Color.FromRgb(30, 55, 85)),
            };
            global::Avalonia.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) => Close(mode);
            layout.Children.Add(button);
        }
    }
}
