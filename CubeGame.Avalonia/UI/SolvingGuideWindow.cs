using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace CubeGame.Avalonia.UI;

public sealed class SolvingGuideWindow : Window
{
    private readonly Dictionary<string, Bitmap> _diagrams = new();

    public SolvingGuideWindow()
    {
        Title = "큐브 해법 도움말 · LBL / CFOP / 축소법";
        Width = 1100; Height = 820;
        MinWidth = 840; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        RequestedThemeVariant = ThemeVariant.Dark;
        Background = new SolidColorBrush(Color.FromRgb(10, 15, 27));
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), Margin = new Thickness(18) };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = "큐브 해법 · 3×3 / 4×4 / 5×5", Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeight.SemiBold,
        });
        var close = new Button { Content = "닫기", Foreground = Brushes.White, Padding = new Thickness(18, 5) };
        close.Click += (_, _) => Close();
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        root.Children.Add(header);
        var hint = new TextBlock
        {
            Text = "풀이 방식 탭과 왼쪽 단계를 선택하세요. · SOLVING_GUIDE 문서와 그림 포함 · H / Esc: 닫기",
            Foreground = new SolidColorBrush(Color.FromRgb(185, 200, 220)), FontSize = 12,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14),
        };
        Grid.SetRow(hint, 1);
        root.Children.Add(hint);
        var tabs = new TabControl();
        foreach (var method in SolvingGuide.Load())
            tabs.Items.Add(new TabItem { Header = method.Name, Content = MethodPage(method) });
        tabs.SelectedIndex = 0;
        Grid.SetRow(tabs, 2);
        root.Children.Add(tabs);
        Content = root;
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.H) { Close(); e.Handled = true; }
        };
        Closed += (_, _) =>
        {
            foreach (var image in _diagrams.Values) image.Dispose();
            _diagrams.Clear();
        };
    }

    private Control MethodPage(GuideMethod method)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("218,14,*"), Margin = new Thickness(0, 12, 0, 0),
        };
        var navigation = new ListBox
        {
            ItemsSource = method.Sections.Select(section => new ListBoxItem
            {
                Content = new TextBlock
                {
                    Text = section.Title, Foreground = Brushes.White, FontSize = 13,
                    TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                },
                Padding = new Thickness(10, 8),
            }).ToArray(),
            Background = new SolidColorBrush(Color.FromRgb(18, 26, 43)),
        };
        AutomationProperties.SetName(navigation, method.Name + " 단계");
        grid.Children.Add(navigation);
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(4, 0, 12, 16),
        };
        Grid.SetColumn(scroll, 2);
        grid.Children.Add(scroll);
        navigation.SelectionChanged += (_, _) =>
        {
            if (navigation.SelectedIndex < 0) return;
            scroll.Content = GuideMarkdown.Render(method.Sections[navigation.SelectedIndex].Markdown, LoadDiagram);
            scroll.Offset = new Vector(0, 0);
        };
        navigation.SelectedIndex = 0;
        return grid;
    }

    private Bitmap LoadDiagram(string path)
    {
        if (!_diagrams.TryGetValue(path, out var image))
        {
            using var stream = SolvingGuide.OpenDiagram(path);
            _diagrams.Add(path, image = new Bitmap(stream));
        }
        return image;
    }
}

/// <summary>Renders the headings, tables, inline notation and diagrams used in the bundled guide.</summary>
internal static class GuideMarkdown
{
    private static readonly Regex Image = new(@"!\[([^\]]*)\]\((img/[^)]+\.svg)\)");
    private static readonly Regex LinkedImage = new(@"(?<!!)\[([^\]]*)\]\((img/[^)]+\.svg)\)");
    private static readonly Regex Inline = new(@"(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\))");

    public static Control Render(string markdown, Func<string, Bitmap> load)
    {
        var content = new StackPanel { Spacing = 12 };
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0) continue;
            if (line == "---")
            {
                content.Children.Add(new Border
                {
                    Height = 1, Background = new SolidColorBrush(Color.FromRgb(55, 75, 105)),
                    Margin = new Thickness(0, 6),
                });
            }
            else if (line.StartsWith('#'))
            {
                string text = line.TrimStart('#').Trim();
                var heading = Text(text, line.StartsWith("###") ? 18 : 22);
                heading.FontWeight = FontWeight.SemiBold;
                heading.Margin = new Thickness(0, 6, 0, 0);
                content.Children.Add(heading);
            }
            else if (Image.Match(line) is { Success: true } image)
                content.Children.Add(Diagram(image.Groups[1].Value, image.Groups[2].Value, load));
            else if (line.StartsWith('|'))
            {
                var rows = new List<string[]>();
                do
                {
                    string[] cells = lines[i].Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray();
                    if (!cells.All(cell => Regex.IsMatch(cell, @"^:?-+:?$"))) rows.Add(cells);
                    i++;
                } while (i < lines.Length && lines[i].TrimStart().StartsWith('|'));
                i--;
                content.Children.Add(Table(rows));
            }
            else if (line.StartsWith("- ") || Regex.IsMatch(line, @"^\d+\. "))
            {
                var item = Text(line.StartsWith("- ") ? "• " + line[2..] : line);
                item.Margin = new Thickness(6, 0, 0, 0);
                content.Children.Add(item);
            }
            else
            {
                var paragraph = new List<string> { line };
                while (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(lines[i + 1]) &&
                    !Regex.IsMatch(lines[i + 1].Trim(), @"^(#|\||!\[|- |\d+\. )"))
                    paragraph.Add(lines[++i].Trim());
                string text = string.Join(' ', paragraph);
                content.Children.Add(Text(text));
                foreach (Match link in LinkedImage.Matches(text))
                    content.Children.Add(Diagram(link.Groups[1].Value, link.Groups[2].Value, load));
            }
        }
        return content;
    }

    private static Control Diagram(string caption, string path, Func<string, Bitmap> load)
    {
        Bitmap bitmap = load(path);
        var image = new global::Avalonia.Controls.Image
        {
            Source = bitmap, Stretch = Stretch.Uniform, MaxWidth = bitmap.PixelSize.Width / 2.0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetName(image, caption);
        return new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), Child = image };
    }

    private static Control Table(IReadOnlyList<string[]> rows)
    {
        if (rows.Count == 0) return new TextBlock();
        int columns = rows.Max(row => row.Length);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", columns))) };
        for (int row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int column = 0; column < rows[row].Length; column++)
            {
                var text = Text(rows[row][column], 13);
                if (row == 0) text.FontWeight = FontWeight.SemiBold;
                var cell = new Border
                {
                    Child = text, Padding = new Thickness(8), BorderThickness = new Thickness(0.5),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(65, 85, 115)),
                    Background = new SolidColorBrush(row == 0 ? Color.FromRgb(32, 47, 69) : Color.FromRgb(16, 24, 39)),
                };
                Grid.SetColumn(cell, column);
                Grid.SetRow(cell, row);
                grid.Children.Add(cell);
            }
        }
        return grid;
    }

    private static TextBlock Text(string markdown, double size = 14)
    {
        var text = new TextBlock
        {
            Foreground = Brushes.White, FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.65,
        };
        int position = 0;
        foreach (Match token in Inline.Matches(markdown))
        {
            if (token.Index > position) text.Inlines!.Add(new Run(markdown[position..token.Index]));
            string value = token.Value;
            var run = new Run();
            if (value.StartsWith('`'))
            {
                run.Text = value[1..^1];
                run.FontFamily = new FontFamily("Menlo, Courier New");
                run.Foreground = new SolidColorBrush(Color.FromRgb(140, 220, 255));
            }
            else if (value.StartsWith("**")) { run.Text = value[2..^2]; run.FontWeight = FontWeight.SemiBold; }
            else run.Text = value[1..value.IndexOf(']')];
            text.Inlines!.Add(run);
            position = token.Index + token.Length;
        }
        if (position < markdown.Length) text.Inlines!.Add(new Run(markdown[position..]));
        return text;
    }
}
