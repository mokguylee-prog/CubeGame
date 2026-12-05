using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

/// <summary>Face turns and individual inner slices: 2R = second layer, R2 = half turn.</summary>
public static class RubikNotation
{
    public record Move(LayerAxis Axis, int Layer, bool Clockwise);
    public readonly record struct TokenSpan(int Start, int Length, int FirstTurn, int TurnCount);
    private static readonly Regex TokenRe = new(@"^(?<depth>[1-5]?)(?<face>[UDRLFBMES])(?<suffix>2'?|')?$", RegexOptions.Compiled);

    public static List<Move> Parse(string text, int size = 3)
        => TryParse(text, out var moves, out _, size) ? moves : new List<Move>();

    public static bool TryParse(string text, out List<Move> result, out string error, int size = 3)
    {
        result = new List<Move>();
        error = "";
        if (size is not (3 or 4 or 5)) { error = "지원하지 않는 큐브 크기입니다."; return false; }
        if (string.IsNullOrWhiteSpace(text)) { error = "큐브 수순이 비어 있습니다."; return false; }
        int radius = size % 2 == 0 ? size - 1 : size / 2;
        int step = size % 2 == 0 ? 2 : 1;
        foreach (string raw in Regex.Split(text.Trim().Replace('’', '\'').Replace('′', '\''), @"\s+"))
        {
            var match = TokenRe.Match(raw);
            if (!match.Success)
            {
                error = $"지원하지 않는 수순: {raw}. 면 기호, 안쪽 층(2R 등), '·2 표기를 사용하세요.";
                result.Clear(); return false;
            }
            char face = match.Groups["face"].Value[0];
            string prefix = match.Groups["depth"].Value;
            int depth = prefix.Length == 0 ? 1 : int.Parse(prefix);
            bool middle = face is 'M' or 'E' or 'S';
            if (depth > size || (middle && (size % 2 == 0 || prefix.Length != 0)))
            {
                error = $"{size}×{size}에서 사용할 수 없는 층입니다: {raw}";
                result.Clear(); return false;
            }
            LayerAxis axis = face switch
            {
                'R' or 'L' or 'M' => LayerAxis.X,
                'U' or 'D' or 'E' => LayerAxis.Y,
                _ => LayerAxis.Z,
            };
            bool positive = face is 'U' or 'R' or 'B';
            int layer = middle ? 0 : (positive ? 1 : -1) * (radius - (depth - 1) * step);
            string suffix = match.Groups["suffix"].Value;
            bool clockwise = positive != suffix.Contains('\'');
            var move = new Move(axis, layer, clockwise);
            result.Add(move);
            if (suffix.StartsWith('2')) result.Add(move);
        }
        return true;
    }

    public static string ToNotation(Move move, int size = 3)
    {
        int radius = size % 2 == 0 ? size - 1 : size / 2;
        int step = size % 2 == 0 ? 2 : 1;
        if (Math.Abs(move.Layer) > radius || (move.Layer + radius) % step != 0) return "?";
        char face;
        string prefix = "";
        if (move.Layer == 0) face = move.Axis switch { LayerAxis.X => 'M', LayerAxis.Y => 'E', _ => 'S' };
        else
        {
            face = move.Axis switch
            {
                LayerAxis.X => move.Layer > 0 ? 'R' : 'L',
                LayerAxis.Y => move.Layer > 0 ? 'U' : 'D',
                _ => move.Layer > 0 ? 'B' : 'F',
            };
            int depth = (radius - Math.Abs(move.Layer)) / step + 1;
            if (depth > 1) prefix = depth.ToString();
        }
        bool normalClockwise = face is 'U' or 'R' or 'B';
        return prefix + face + (move.Clockwise == normalClockwise ? "" : "'");
    }

    public static string ToNotationString(IEnumerable<Move> moves, int size = 3)
    {
        var parts = new List<string>();
        foreach (var move in moves) parts.Add(ToNotation(move, size));
        return string.Join(" ", parts);
    }

    public static List<TokenSpan> TokenSpans(string text, int size = 3)
    {
        var spans = new List<TokenSpan>();
        int turn = 0;
        foreach (Match token in Regex.Matches(text, @"\S+"))
        {
            if (!TryParse(token.Value, out var moves, out _, size)) return new();
            spans.Add(new(token.Index, token.Length, turn, moves.Count));
            turn += moves.Count;
        }
        return spans;
    }
}
