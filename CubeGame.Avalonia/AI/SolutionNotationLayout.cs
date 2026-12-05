using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CubeGame.Avalonia.AI;

/// <summary>Separates LBL phases using whitespace only, keeping copied moves executable.</summary>
internal static class SolutionNotationLayout
{
    public static string SeparateLblStages(string notation, IReadOnlyList<SolveStage> stages, int size)
    {
        var boundaries = Enumerable.Range(1, Math.Max(0, stages.Count - 1))
            .Where(i => stages[i].Name.StartsWith("LBL ", StringComparison.Ordinal))
            .Select(i => stages[i - 1].EndTurn).ToHashSet();
        if (boundaries.Count == 0) return notation;

        var spans = RubikNotation.TokenSpans(notation, size);
        if (spans.Count == 0) return notation;
        var text = new StringBuilder();
        foreach (var span in spans)
        {
            if (text.Length > 0) text.Append(boundaries.Contains(span.FirstTurn) ? "\n\n" : " ");
            text.Append(notation, span.Start, span.Length);
        }
        return text.ToString();
    }
}
