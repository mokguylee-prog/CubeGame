using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

/// <summary>Model-free C# counterpart of ai/reduction.py; pure center/wing three-cycles.</summary>
internal sealed class ReductionSolver(CubeNxN cube, CancellationToken cancellationToken)
{
    private const string WingCycle = "2R U 2R' D 2R U' 2R' D'";
    private const string DiagonalCycle = "L' 2D' L 2U L' 2D L 2U'";
    private const string CrossCycle = "L' 2D' L E' L' 2D L E";
    private const string WingParity = "2R2 B2 U2 2L U2 2R' U2 2R U2 F2 2R F2 2L' B2 2R2";
    private const string PllParity = "2R2 U2 2R2 U2 2U2 2R2 U2 2U2";
    private static readonly ConcurrentDictionary<(int Size, string Orbit), Lazy<CycleLibrary>> Libraries = new();
    private readonly List<RubikNotation.Move> _moves = new();
    private readonly List<SolveStage> _stages = new();

    internal static bool TryGetLegalReducedCube(CubeNxN source, out CubeNxN reduced)
    {
        reduced = null!;
        if (source.Size is not (4 or 5)) return false;
        var faces = CubeStateCodec.CaptureFaces(source);
        int n = source.Size;
        var centers = faces.Values.Select(face => Enumerable.Range(1, n - 2)
            .SelectMany(row => Enumerable.Range(1, n - 2).Select(col => face[row * n + col])).Distinct().ToArray()).ToArray();
        if (centers.Any(colors => colors.Length != 1) || centers.Select(colors => colors[0]).Distinct().Count() != 6 ||
            !EdgesPaired(source)) return false;
        var candidate = VirtualCube(source);
        // A visually paired 4×4 can still have OLL/PLL parity; that state must use the reduction path.
        if (!CubeColorInput.IsReachable(candidate)) return false;
        reduced = candidate;
        return true;
    }

    public (List<RubikNotation.Move> Moves, List<SolveStage> Stages) Reduce(Action<string> progress)
    {
        if (cube.Size is not (4 or 5)) throw new ArgumentException("축소법은 4×4·5×5에서 사용합니다.");
        var scheme = Centers(cube.Size % 2 == 0 ? new CubeNxN(3) : cube);
        if (scheme.Values.Distinct().Count() != 6) throw new InvalidOperationException("센터 색이 유효하지 않습니다.");
        var centers = cube.AllCubies.Where(c => StickerCount(c) == 1)
            .GroupBy(c => string.Join(',', new[] { c.GX, c.GY, c.GZ }.Where(v => Math.Abs(v) != cube.Radius).Select(Math.Abs).Order()))
            .Where(group => group.Count() == 24).ToArray();
        for (int i = 0; i < centers.Length; i++)
        {
            string name = $"축소법 · 센터 {i + 1}/{centers.Length}";
            progress(name);
            var positions = centers[i].Select(Position).ToArray();
            var actual = positions.Select(p => Piece(cube, p).FaceColors.Single(c => c.A != 0)).ToArray();
            var target = positions.Select(p => scheme[SurfaceDirections(p, cube.Radius).Single()]).ToArray();
            var desired = Enumerable.Repeat(-1, 24).ToArray();
            var available = new SortedSet<int>(Enumerable.Range(0, 24));
            for (int j = 0; j < 24; j++)
                if (actual[j] == target[j]) { desired[j] = j; available.Remove(j); }
            for (int j = 0; j < 24; j++)
                if (desired[j] < 0)
                {
                    int match = available.First(k => actual[k] == target[j]);
                    desired[j] = match; available.Remove(match);
                }
            if (Parity(desired))
            {
                var equal = Enumerable.Range(0, 24).Where(j => target[j] == target[0]).Take(2).ToArray();
                (desired[equal[0]], desired[equal[1]]) = (desired[equal[1]], desired[equal[0]]);
            }
            var permutation = new int[24];
            for (int j = 0; j < 24; j++) permutation[desired[j]] = j;
            string formula = centers[i].Key.Contains('0') ? CrossCycle : DiagonalCycle;
            Append(name, SolveEven(positions, permutation, formula, "center:" + centers[i].Key));
        }
        Require(CentersSolved(cube, scheme), "센터 정렬 검증 실패");
        var wings = cube.AllCubies.Where(c => StickerCount(c) == 2 &&
            new[] { c.GX, c.GY, c.GZ }.Any(v => Math.Abs(v) != cube.Radius && v != 0)).Select(Position).ToArray();
        int[] wingsPermutation = WingPermutation(wings, scheme);
        if (Parity(wingsPermutation))
        {
            progress("축소법 · 모서리 패리티 보정");
            var word = RubikNotation.Parse(WingParity, cube.Size);
            Apply(cube, word); Append("축소법 · 모서리 패리티 보정", word);
            Require(CentersSolved(cube, scheme), "패리티 공식이 센터를 바꿨습니다.");
            wingsPermutation = WingPermutation(wings, scheme);
        }
        progress("축소법 · 모서리 짝 맞추기");
        Append("축소법 · 모서리 짝 맞추기", SolveEven(wings, wingsPermutation, WingCycle, "wings"));
        if (cube.Size == 4 && CornerParity(scheme))
        {
            progress("축소법 · 4×4 PLL 패리티 보정");
            var word = RubikNotation.Parse(PllParity, cube.Size);
            Apply(cube, word); Append("축소법 · 4×4 PLL 패리티 보정", word);
        }
        Require(CentersSolved(cube, scheme) && EdgesPaired(cube), "3×3 축소 검증에 실패했습니다.");
        return (_moves, _stages);
    }

    private void Append(string name, IEnumerable<RubikNotation.Move> word)
    {
        _moves.AddRange(Simplify(word));
        _stages.Add(new(name, _moves.Count));
    }
    private List<RubikNotation.Move> SolveEven(GridPoint[] positions, int[] permutation, string formula, string orbit)
    {
        Require(!Parity(permutation), "홀수 순열은 3순환으로 풀 수 없습니다.");
        var result = new List<RubikNotation.Move>();
        if (permutation.Select((value, i) => value == i).All(same => same)) return result;
        var cycles = Libraries.GetOrAdd((cube.Size, orbit), _ => new Lazy<CycleLibrary>(() => new(cube.Size, positions, formula))).Value;
        while (permutation.Where((value, i) => value != i).Any())
        {
            cancellationToken.ThrowIfCancellationRequested();
            int a = Enumerable.Range(0, permutation.Length).First(i => permutation[i] != i);
            int b = permutation[a], c = permutation[b];
            if (c == a) c = Enumerable.Range(0, permutation.Length).First(i => i != a && i != b && permutation[i] != i);
            var word = cycles.Word((a, b, c));
            Apply(cube, word); result.AddRange(word);
            (permutation[a], permutation[b], permutation[c]) = (permutation[c], permutation[a], permutation[b]);
        }
        return result;
    }

    private int[] WingPermutation(GridPoint[] positions, IReadOnlyDictionary<FaceDir, Color> scheme)
    {
        var targets = positions.Select(p => WingKey(p, SurfaceDirections(p, cube.Radius).Select(face =>
        {
            Color color = cube.Size % 2 == 0 ? scheme[face] : Piece(cube, new(
                Math.Abs(p.X) == cube.Radius ? p.X : 0,
                Math.Abs(p.Y) == cube.Radius ? p.Y : 0,
                Math.Abs(p.Z) == cube.Radius ? p.Z : 0)).FaceColors[(int)face];
            return (Color: color, Face: face);
        }))).ToArray();
        var targetIndex = targets.Select((key, i) => (key, i)).ToDictionary(pair => pair.key, pair => pair.i);
        return positions.Select(p => targetIndex[WingKey(p, SurfaceDirections(p, cube.Radius)
            .Select(face => (Piece(cube, p).FaceColors[(int)face], face)))]).ToArray();
    }
    private static (uint A, uint B, int Sign) WingKey(GridPoint p, IEnumerable<(Color Color, FaceDir Face)> stickers)
    {
        var ordered = stickers.OrderBy(s => ColorId(s.Color)).ToArray();
        var a = Normal(ordered[0].Face); var b = Normal(ordered[1].Face);
        int determinant = p.X * (a.Y * b.Z - a.Z * b.Y) + p.Y * (a.Z * b.X - a.X * b.Z) + p.Z * (a.X * b.Y - a.Y * b.X);
        Require(ordered.Length == 2 && ordered[0].Color != ordered[1].Color && determinant != 0, "모서리 날개 색이 유효하지 않습니다.");
        return (ColorId(ordered[0].Color), ColorId(ordered[1].Color), Math.Sign(determinant));
    }
    private bool CornerParity(IReadOnlyDictionary<FaceDir, Color> scheme)
    {
        var corners = cube.AllCubies.Where(c => StickerCount(c) == 3).ToArray();
        var target = corners.Select(c => ColorSet(SurfaceDirections(Position(c), cube.Radius).Select(face => scheme[face])))
            .Select((key, i) => (key, i)).ToDictionary(pair => pair.key, pair => pair.i);
        return Parity(corners.Select(c => target[ColorSet(c)]).ToArray());
    }
    private static bool Parity(int[] permutation)
    {
        int inversions = 0;
        for (int i = 0; i < permutation.Length; i++)
        for (int j = i + 1; j < permutation.Length; j++) if (permutation[i] > permutation[j]) inversions++;
        return inversions % 2 != 0;
    }
    private static IEnumerable<FaceDir> SurfaceDirections(GridPoint p, int radius)
        => Enum.GetValues<FaceDir>().Where(face => { var n = Normal(face); return p.X * n.X + p.Y * n.Y + p.Z * n.Z == radius; });
    private static bool CentersSolved(CubeNxN c, IReadOnlyDictionary<FaceDir, Color> scheme)
        => c.AllCubies.Where(p => StickerCount(p) == 1).All(p => Home(p, scheme, c.Radius));
    private static bool EdgesPaired(CubeNxN c)
    {
        int n = c.Size;
        return CubeStateCodec.CaptureFaces(c).Values.All(face =>
            Enumerable.Range(1, n - 2).Select(i => face[i]).Distinct().Count() == 1 &&
            Enumerable.Range(1, n - 2).Select(i => face[(n - 1) * n + i]).Distinct().Count() == 1 &&
            Enumerable.Range(1, n - 2).Select(i => face[i * n]).Distinct().Count() == 1 &&
            Enumerable.Range(1, n - 2).Select(i => face[i * n + n - 1]).Distinct().Count() == 1);
    }
    private static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    public static CubeNxN VirtualCube(CubeNxN source)
    {
        var result = new CubeNxN(3);
        int Map(int coordinate) => coordinate == -1 ? -source.Radius : coordinate == 1 ? source.Radius : source.Layers[source.Size / 2];
        var pieces = result.AllCubies.Select(c =>
        {
            var sampled = source[Map(c.GX), Map(c.GY), Map(c.GZ)];
            foreach (var face in Enum.GetValues<FaceDir>())
                if (c.FaceColors[(int)face].A != 0) c.FaceColors[(int)face] = sampled.FaceColors[(int)face];
            return c;
        }).ToArray();
        result.Restore(pieces);
        return result;
    }

    private sealed class CycleLibrary
    {
        private readonly Dictionary<(int A, int B, int C), int[]> _paths = new();
        private readonly RubikNotation.Move[] _actions;
        private readonly List<RubikNotation.Move> _base;
        public CycleLibrary(int size, GridPoint[] positions, string formula)
        {
            var simulation = new CubeNxN(size);
            var index = positions.Select((p, i) => (p, i)).ToDictionary(pair => pair.p, pair => pair.i);
            var source = simulation.AllCubies.ToDictionary(c => c, Position);
            _base = RubikNotation.Parse(formula, size);
            Apply(simulation, _base);
            var affected = simulation.AllCubies.Where(c => Position(c) != source[c]).ToArray();
            Require(affected.Length == 3 && affected.All(c => index.ContainsKey(Position(c))), "축소 교환자가 순수 3순환이 아닙니다.");
            var permutation = new int[24];
            foreach (var c in simulation.AllCubies.Where(c => index.ContainsKey(source[c]))) permutation[index[source[c]]] = index[Position(c)];
            int start = Enumerable.Range(0, 24).First(i => permutation[i] != i);
            var triple = Canonical((start, permutation[start], permutation[permutation[start]]));
            _actions = Enum.GetValues<LayerAxis>().SelectMany(axis => simulation.Layers.SelectMany(layer =>
                new[] { new RubikNotation.Move(axis, layer, true), new RubikNotation.Move(axis, layer, false) })).ToArray();
            var maps = _actions.Select(move => positions.Select(p => index[p.At(move.Axis) == move.Layer ? p.Rotate(move.Axis, move.Clockwise) : p]).ToArray()).ToArray();
            var queue = new Queue<(int A, int B, int C)>();
            _paths[triple] = Array.Empty<int>(); queue.Enqueue(triple);
            while (queue.TryDequeue(out triple))
            {
                var path = _paths[triple];
                for (int i = 0; i < maps.Length; i++)
                {
                    var map = maps[i]; var next = Canonical((map[triple.A], map[triple.B], map[triple.C]));
                    if (_paths.ContainsKey(next)) continue;
                    _paths.Add(next, path.Append(i).ToArray()); queue.Enqueue(next);
                }
            }
            Require(_paths.Count == 4048, "축소 3순환이 모든 조각 배치를 포함하지 않습니다.");
        }
        public List<RubikNotation.Move> Word((int A, int B, int C) triple)
        {
            var setup = _paths[Canonical(triple)].Select(i => _actions[i]).ToList();
            return Inverse(setup).Concat(_base).Concat(setup).ToList();
        }
        private static (int A, int B, int C) Canonical((int A, int B, int C) t)
            => t.A < t.B && t.A < t.C ? t : t.B < t.C ? (t.B, t.C, t.A) : (t.C, t.A, t.B);
    }
}
