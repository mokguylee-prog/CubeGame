using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

/// <summary>Completes user-confirmed 3×3 facelets with an exactly reachable cubie assignment.</summary>
public sealed class CubeColorInput
{
    public readonly record struct Sticker(int X, int Y, int Z, FaceDir Face, Color Color);
    public readonly record struct Result(bool Changed, int ChangedPieces);
    private readonly record struct Key(GridPoint Position, FaceDir Face);
    private readonly record struct Option(int Source, int Orientation, Color[] Colors, int Cost);
    private readonly Dictionary<Key, Color> _confirmed = new();
    public int Count => _confirmed.Count;
    public IReadOnlyList<Sticker> Confirmed => _confirmed.Select(p =>
        new Sticker(p.Key.Position.X, p.Key.Position.Y, p.Key.Position.Z, p.Key.Face, p.Value)).ToArray();

    public bool IsConfirmed(Cubie piece, FaceDir face) => _confirmed.ContainsKey(new(Position(piece), face));
    public void Clear() => _confirmed.Clear();

    /// <summary>Checks the fully specified cube without completing or changing any facelet.</summary>
    internal static bool IsReachable(CubeNxN cube)
    {
        if (cube.Size != 3 || cube.AllCubies.Count(c => StickerCount(c) == 3) != 8 ||
            cube.AllCubies.Count(c => StickerCount(c) == 2) != 12) return false;
        var centers = Centers(cube);
        if (centers.Values.Distinct().Count() != 6 || centers.Values.Any(color => color.A == 0)) return false;
        var known = cube.AllCubies.SelectMany(piece => Enum.GetValues<FaceDir>()
            .Where(face => piece.FaceColors[(int)face].A != 0)
            .Select(face => new KeyValuePair<Key, Color>(new(Position(piece), face), piece.FaceColors[(int)face])))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var corners = new Assignment(cube, centers, known, 3);
        var edges = new Assignment(cube, centers, known, 2);
        return Enumerable.Range(0, 2).Any(parity => corners.Cost(parity) == 0 && edges.Cost(parity) == 0);
    }
    public void Release(Cubie piece, FaceDir face) => _confirmed.Remove(new(Position(piece), face));

    public Result ChangeColor(CubeNxN cube, Cubie selected, FaceDir face, Color target)
    {
        if (cube.Size != 3) throw new ArgumentException("누적 색상 입력은 3×3에서 사용합니다.");
        Validate(cube, selected, face, target);
        var next = new Dictionary<Key, Color>(_confirmed) { [new(Position(selected), face)] = target };
        var centers = Centers(cube);
        if (centers.Values.Distinct().Count() != 6 || centers.Values.Any(c => !IsColor(c)))
            throw new InvalidOperationException("여섯 중심색이 올바르지 않습니다.");
        var corners = new Assignment(cube, centers, next, 3);
        var edges = new Assignment(cube, centers, next, 2);
        int parity = Enumerable.Range(0, 2).OrderBy(p => (long)corners.Cost(p) + edges.Cost(p)).First();
        if (corners.Cost(parity) == int.MaxValue || edges.Cost(parity) == int.MaxValue)
            throw new InvalidOperationException("기존 입력과 함께 만족할 수 없는 색입니다. 조각 중복·꼬임·뒤집힘·교환 홀짝 조건을 확인하세요.\n잘못 지정한 칸을 수정하거나 입력 조건을 해제하세요. 기존 배치는 유지합니다.");

        // Plan both orbits completely before touching the live cube or confirmed input.
        var planned = corners.Plan(parity).Concat(edges.Plan(parity)).ToArray();
        int changed = planned.Count(p => !p.Piece.FaceColors.SequenceEqual(p.Colors));
        foreach (var (piece, colors) in planned) piece.FaceColors = colors;
        _confirmed.Clear();
        foreach (var entry in next) _confirmed.Add(entry.Key, entry.Value);
        return new(changed != 0, changed);
    }

    public void RotateLayer(LayerAxis axis, int layer, bool clockwise)
    {
        var rotated = _confirmed.Select(entry =>
        {
            var key = entry.Key;
            if (key.Position.At(axis) == layer)
                key = new(key.Position.Rotate(axis, clockwise), Direction(Normal(key.Face).Rotate(axis, clockwise)));
            return (key, entry.Value);
        }).ToArray();
        _confirmed.Clear();
        foreach (var (key, value) in rotated) _confirmed.Add(key, value);
    }

    public void Restore(CubeNxN cube, IEnumerable<Sticker> stickers)
    {
        var restored = new Dictionary<Key, Color>();
        if (cube.Size != 3) { Clear(); return; }
        foreach (var sticker in stickers)
        {
            if (!cube.IsLayer(sticker.X) || !cube.IsLayer(sticker.Y) || !cube.IsLayer(sticker.Z))
                throw new ArgumentException("저장된 색상 입력 좌표가 올바르지 않습니다.");
            var piece = cube[sticker.X, sticker.Y, sticker.Z];
            Validate(cube, piece, sticker.Face, sticker.Color);
            if (piece.FaceColors[(int)sticker.Face] != sticker.Color)
                throw new ArgumentException("저장된 색상 입력이 큐브와 다릅니다.");
            if (!restored.TryAdd(new(Position(piece), sticker.Face), sticker.Color))
                throw new ArgumentException("저장된 색상 입력이 중복됩니다.");
        }
        _confirmed.Clear();
        foreach (var entry in restored) _confirmed.Add(entry.Key, entry.Value);
    }

    private static bool IsColor(Color color) => CubeColorScheme.Choices.Any(c => c.Color == color);
    private static void Validate(CubeNxN cube, Cubie piece, FaceDir face, Color color)
    {
        if (!IsColor(color)) throw new ArgumentException("큐브의 여섯 기본 색만 사용할 수 있습니다.");
        if (!Enum.IsDefined(face) || !cube.IsLayer(piece.GX) || !cube.IsLayer(piece.GY) || !cube.IsLayer(piece.GZ) ||
            !ReferenceEquals(cube[piece.GX, piece.GY, piece.GZ], piece) || piece.FaceColors[(int)face].A == 0)
            throw new ArgumentException("선택한 큐브 조각을 찾을 수 없습니다.");
        if (StickerCount(piece) == 1) throw new InvalidOperationException("가운데 조각은 기준색이므로 변경할 수 없습니다.");
    }

    private static FaceDir Direction(GridPoint n) => (n.X, n.Y, n.Z) switch
    {
        (1, 0, 0) => FaceDir.Right, (-1, 0, 0) => FaceDir.Left,
        (0, 1, 0) => FaceDir.Up, (0, -1, 0) => FaceDir.Down,
        (0, 0, -1) => FaceDir.Front, _ => FaceDir.Back,
    };

    private static FaceDir[] FaceOrder(GridPoint position)
    {
        var faces = Enum.GetValues<FaceDir>().Where(f =>
        {
            var n = Normal(f);
            return position.X * n.X + position.Y * n.Y + position.Z * n.Z == 1;
        }).ToArray();
        var first = position.Y != 0 ? position.Y > 0 ? FaceDir.Up : FaceDir.Down
            : position.Z > 0 ? FaceDir.Back : FaceDir.Front;
        var rest = faces.Where(f => f != first).ToArray();
        if (faces.Length == 3)
        {
            var a = Normal(first); var b = Normal(rest[0]);
            var cross = new GridPoint(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
            if (cross != Normal(rest[1])) Array.Reverse(rest);
        }
        return new[] { first }.Concat(rest).ToArray();
    }

    private sealed class Assignment
    {
        private readonly Cubie[] _pieces;
        private readonly Option[][] _options;
        private readonly int _modulus;
        private readonly int[] _cost;
        private readonly int[] _previous;
        private readonly int[] _choice;
        private int State(int mask, int orientation, int parity) => (mask * _modulus + orientation) * 2 + parity;

        public Assignment(CubeNxN cube, IReadOnlyDictionary<FaceDir, Color> centers,
            IReadOnlyDictionary<Key, Color> known, int stickers)
        {
            _modulus = stickers;
            _pieces = cube.AllCubies.Where(c => StickerCount(c) == stickers).ToArray();
            var orders = _pieces.Select(c => FaceOrder(Position(c))).ToArray();
            _options = new Option[_pieces.Length][];
            for (int dest = 0; dest < _pieces.Length; dest++)
            {
                var candidates = new List<Option>();
                for (int source = 0; source < _pieces.Length; source++)
                for (int orientation = 0; orientation < stickers; orientation++)
                {
                    var colors = Enumerable.Repeat(Colors.Transparent, 6).ToArray();
                    // Cyclic corner order permits only proper rotations, never a reflected piece.
                    for (int j = 0; j < stickers; j++)
                        colors[(int)orders[dest][(j + orientation) % stickers]] = centers[orders[source][j]];
                    if (orders[dest].Any(f => known.TryGetValue(new(Position(_pieces[dest]), f), out var color)
                        && colors[(int)f] != color)) continue;
                    int differences = colors.Where((c, i) => c != _pieces[dest].FaceColors[i]).Count();
                    // One changed piece outweighs every possible facelet difference (at most 48).
                    candidates.Add(new(source, orientation, colors, differences == 0 ? 0 : 64 + differences));
                }
                _options[dest] = candidates.ToArray();
            }
            int states = (1 << _pieces.Length) * stickers * 2;
            _cost = Enumerable.Repeat(int.MaxValue, states).ToArray();
            _previous = new int[states];
            _choice = new int[states];
            _cost[0] = 0;
            for (int mask = 0; mask < (1 << _pieces.Length) - 1; mask++)
            {
                int dest = BitOperations.PopCount((uint)mask);
                for (int orientation = 0; orientation < stickers; orientation++)
                for (int parity = 0; parity < 2; parity++)
                {
                    int old = State(mask, orientation, parity);
                    if (_cost[old] == int.MaxValue) continue;
                    for (int i = 0; i < _options[dest].Length; i++)
                    {
                        var option = _options[dest][i];
                        int bit = 1 << option.Source;
                        if ((mask & bit) != 0) continue;
                        int inversions = BitOperations.PopCount((uint)(mask >> (option.Source + 1))) & 1;
                        int next = State(mask | bit, (orientation + option.Orientation) % stickers, parity ^ inversions);
                        int cost = _cost[old] + option.Cost;
                        if (cost >= _cost[next]) continue;
                        _cost[next] = cost; _previous[next] = old; _choice[next] = i;
                    }
                }
            }
        }

        public int Cost(int parity) => _cost[State((1 << _pieces.Length) - 1, 0, parity)];
        public IEnumerable<(Cubie Piece, Color[] Colors)> Plan(int parity)
        {
            int state = State((1 << _pieces.Length) - 1, 0, parity);
            for (int dest = _pieces.Length - 1; dest >= 0; dest--)
            {
                yield return (_pieces[dest], _options[dest][_choice[state]].Colors);
                state = _previous[state];
            }
        }
    }
}
