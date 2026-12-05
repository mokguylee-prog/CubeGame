using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

/// <summary>Changes clicked pieces through legal cycles, keeping every center fixed.</summary>
public static class CubieColorEditor
{
    public sealed record Result(bool Changed, int ChangedPieces, IReadOnlyList<RubikNotation.Move> Moves);
    private enum Kind { Corner, Edge, Wing }
    private readonly record struct Pose(GridPoint Position, FaceDir Right, FaceDir Up);
    private static readonly ConcurrentDictionary<(int Size, Kind Kind), Lazy<CycleLibrary>> Libraries = new();

    public static bool IsCenter(Cubie cubie) => StickerCount(cubie) == 1;

    public static Result ChangeColor(CubeNxN cube, Cubie selected, FaceDir face, Color target)
    {
        if (!CubeColorScheme.Choices.Any(choice => choice.Color == target))
            throw new ArgumentException("큐브의 여섯 기본 색만 사용할 수 있습니다.");
        if (!Enum.IsDefined(face) || !cube.IsLayer(selected.GX) || !cube.IsLayer(selected.GY) || !cube.IsLayer(selected.GZ) ||
            !ReferenceEquals(cube[selected.GX, selected.GY, selected.GZ], selected) || selected.FaceColors[(int)face].A == 0)
            throw new ArgumentException("선택한 큐브 조각을 찾을 수 없습니다.");
        if (IsCenter(selected)) throw new InvalidOperationException("가운데 조각은 기준색이므로 변경할 수 없습니다.");
        Kind kind = StickerCount(selected) == 3 ? Kind.Corner
            : new[] { selected.GX, selected.GY, selected.GZ }.Any(value => value == 0) ? Kind.Edge : Kind.Wing;
        var library = GetLibrary(cube.Size, kind);
        var position = Position(selected);
        // A lower-piece edit should not disturb a completed top (and vice versa)
        // merely because that cycle has a shorter setup. Keep this a preference:
        // some requested colors necessarily come from the opposite layer.
        var protectedFaces = new[] { FaceDir.Up, FaceDir.Down }.Where(direction =>
            selected.FaceColors[(int)direction].A == 0 && cube.AllCubies
                .Select(cubie => cubie.FaceColors[(int)direction]).Where(color => color.A != 0)
                .Distinct().Count() == 1).ToArray();
        if (selected.FaceColors[(int)face] == target)
            return new(false, 0, Array.Empty<RubikNotation.Move>());
        (int A, int B, int C)? best = null;
        (int ProtectedStickers, int OtherSelectedStickers, int Pieces, int Stickers, int Length) bestScore =
            (int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (var (cycle, path) in library.Paths)
        {
            int from, to;
            if (library.Poses[cycle.A].Position == position) { from = cycle.C; to = cycle.A; }
            else if (library.Poses[cycle.B].Position == position) { from = cycle.A; to = cycle.B; }
            else if (library.Poses[cycle.C].Position == position) { from = cycle.B; to = cycle.C; }
            else continue;
            if (library.ColorAfter(cube, from, to, face) != target) continue;
            int a = library.Difference(cube, cycle.A, cycle.B);
            int b = library.Difference(cube, cycle.B, cycle.C);
            int c = library.Difference(cube, cycle.C, cycle.A);
            int protectedChanges = library.DifferenceOnFaces(cube, cycle.A, cycle.B, protectedFaces)
                + library.DifferenceOnFaces(cube, cycle.B, cycle.C, protectedFaces)
                + library.DifferenceOnFaces(cube, cycle.C, cycle.A, protectedFaces);
            var score = (protectedChanges, library.Difference(cube, from, to) - 1,
                (a > 0 ? 1 : 0) + (b > 0 ? 1 : 0) + (c > 0 ? 1 : 0), a + b + c, path.Length);
            if (score.CompareTo(bestScore) >= 0) continue;
            best = cycle;
            bestScore = score;
        }
        if (best is null)
            throw new InvalidOperationException("가운데를 고정한 채 선택한 색으로 바꿀 조각 교환을 찾지 못했습니다.");
        var word = best is { } first ? library.Word(first) : new List<RubikNotation.Move>();
        var before = cube.AllCubies.ToDictionary(Position, cubie => (Color[])cubie.FaceColors.Clone());
        Apply(cube, word);
        int changedPieces = cube.AllCubies.Count(cubie => !cubie.FaceColors.SequenceEqual(before[Position(cubie)]));
        return new(changedPieces != 0, changedPieces, word);
    }

    private static CycleLibrary GetLibrary(int size, Kind kind) => Libraries.GetOrAdd((size, kind),
        key => new Lazy<CycleLibrary>(() => BuildLibrary(key.Size, key.Kind))).Value;

    private static CycleLibrary BuildLibrary(int size, Kind kind)
    {
        List<RubikNotation.Move> word;
        if (kind == Kind.Corner) word = RubikNotation.Parse("R' F R' B2 R F' R' B2 R2", size);
        else if (kind == Kind.Wing) word = RubikNotation.Parse("2R U 2R' D 2R U' 2R' D'", size);
        else
        {
            var ua = RubikNotation.Parse("R U' R U R U R U' R' U' R2", size);
            word = ua.Concat(RubikNotation.Parse("U", size)).Concat(Inverse(ua))
                .Concat(RubikNotation.Parse("U'", size)).ToList();
            if (size == 5)
            {
                // The outer edge cycle also cycles wings. Undo those two wing cycles so
                // the final edit moves only three middle edges, leaving all other pieces fixed.
                var wings = GetLibrary(size, Kind.Wing);
                for (int guard = 0; wings.MovedCycle(word) is { } cycle; guard++)
                {
                    if (guard >= 4) throw new InvalidOperationException("날개 조각 보정에 실패했습니다.");
                    word.AddRange(Inverse(wings.Word(cycle)));
                }
            }
        }
        return new CycleLibrary(size, kind, word);
    }

    private static FaceDir Direction(GridPoint normal) => (normal.X, normal.Y, normal.Z) switch
    {
        (1, 0, 0) => FaceDir.Right, (-1, 0, 0) => FaceDir.Left,
        (0, 1, 0) => FaceDir.Up, (0, -1, 0) => FaceDir.Down,
        (0, 0, -1) => FaceDir.Front, _ => FaceDir.Back,
    };

    private static Pose Rotate(Pose pose, LayerAxis axis, bool clockwise) => new(
        pose.Position.Rotate(axis, clockwise), Direction(Normal(pose.Right).Rotate(axis, clockwise)),
        Direction(Normal(pose.Up).Rotate(axis, clockwise)));

    private static int[] FaceMap(Pose pose)
    {
        var x = Normal(pose.Right);
        var y = Normal(pose.Up);
        var z = new GridPoint(x.Y * y.Z - x.Z * y.Y, x.Z * y.X - x.X * y.Z, x.X * y.Y - x.Y * y.X);
        return Enum.GetValues<FaceDir>().Select(face =>
        {
            var n = Normal(face);
            return (int)Direction(x * n.X + y * n.Y + z * n.Z);
        }).ToArray();
    }

    private sealed class CycleLibrary
    {
        public Pose[] Poses { get; }
        public Dictionary<(int A, int B, int C), int[]> Paths { get; } = new();
        private readonly RubikNotation.Move[] _actions;
        private readonly Dictionary<RubikNotation.Move, int[]> _maps;
        private readonly List<RubikNotation.Move> _base;
        private readonly int[][] _faces;
        private readonly int[][] _inverseFaces;

        public CycleLibrary(int size, Kind kind, List<RubikNotation.Move> word)
        {
            _base = word;
            var simulation = new CubeNxN(size);
            int r = simulation.Radius;
            var initial = new Pose(new GridPoint(r, r, kind == Kind.Corner ? r : kind == Kind.Edge ? 0 : 1), FaceDir.Right, FaceDir.Up);
            var poses = new List<Pose> { initial };
            var seen = new HashSet<Pose> { initial };
            for (int i = 0; i < poses.Count; i++)
            foreach (var axis in Enum.GetValues<LayerAxis>())
            {
                var next = Rotate(poses[i], axis, true);
                if (seen.Add(next)) poses.Add(next);
            }
            if (poses.Count != 24) throw new InvalidOperationException("조각 방향 기준이 올바르지 않습니다.");
            Poses = poses.ToArray();
            var index = Poses.Select((pose, i) => (pose, i)).ToDictionary(pair => pair.pose, pair => pair.i);
            _faces = Poses.Select(FaceMap).ToArray();
            _inverseFaces = _faces.Select(map => Enumerable.Range(0, 6).Select(face => Array.IndexOf(map, face)).ToArray()).ToArray();
            _actions = Enum.GetValues<LayerAxis>().SelectMany(axis => simulation.Layers.SelectMany(layer =>
                new[] { new RubikNotation.Move(axis, layer, true), new RubikNotation.Move(axis, layer, false) })).ToArray();
            _maps = _actions.ToDictionary(move => move, move => Poses.Select(pose => index[
                pose.Position.At(move.Axis) == move.Layer ? Rotate(pose, move.Axis, move.Clockwise) : pose]).ToArray());

            var before = simulation.AllCubies.ToDictionary(cubie => cubie,
                cubie => (Position: Position(cubie), Colors: (Color[])cubie.FaceColors.Clone()));
            Apply(simulation, word);
            var affected = before.Keys.Where(cubie => Position(cubie) != before[cubie].Position ||
                !cubie.FaceColors.SequenceEqual(before[cubie].Colors)).ToArray();
            var positions = Poses.Select(pose => pose.Position).ToHashSet();
            if (affected.Length != 3 || affected.Any(cubie => !positions.Contains(Position(cubie)) || IsCenter(cubie)))
                throw new InvalidOperationException("조각 교환이 가운데를 보존하는 순수 3순환이 아닙니다.");

            var triple = MovedCycle(word) ?? throw new InvalidOperationException("교환할 조각이 없습니다.");
            var queue = new Queue<(int A, int B, int C)>();
            triple = Canonical(triple);
            Paths[triple] = Array.Empty<int>();
            queue.Enqueue(triple);
            while (queue.TryDequeue(out triple))
            foreach (var (move, map) in _maps)
            {
                var next = Canonical((map[triple.A], map[triple.B], map[triple.C]));
                if (Paths.ContainsKey(next)) continue;
                Paths[next] = Paths[triple].Append(Array.IndexOf(_actions, move)).ToArray();
                queue.Enqueue(next);
            }
            int expected = kind == Kind.Corner ? 3024 : kind == Kind.Edge ? 3520 : 4048;
            if (Paths.Count != expected) throw new InvalidOperationException("모든 조각 위치·방향의 교환을 구성하지 못했습니다.");
        }

        public Color ColorAfter(CubeNxN cube, int from, int to, FaceDir face) =>
            Piece(cube, Poses[from].Position).FaceColors[_faces[from][_inverseFaces[to][(int)face]]];

        public int Difference(CubeNxN cube, int from, int to)
            => DifferenceOnFaces(cube, from, to, Enum.GetValues<FaceDir>());

        public int DifferenceOnFaces(CubeNxN cube, int from, int to, IEnumerable<FaceDir> faces)
        {
            var old = Piece(cube, Poses[to].Position);
            return faces.Count(face => ColorAfter(cube, from, to, face) != old.FaceColors[(int)face]);
        }

        public (int A, int B, int C)? MovedCycle(IEnumerable<RubikNotation.Move> word)
        {
            var mapping = Enumerable.Range(0, 24).ToArray();
            foreach (var move in word)
                for (int i = 0; i < mapping.Length; i++) mapping[i] = _maps[move][mapping[i]];
            int a = Enumerable.Range(0, 24).FirstOrDefault(i => Poses[i].Position != Poses[mapping[i]].Position, -1);
            if (a < 0) return null;
            int b = mapping[a], c = mapping[b];
            if (mapping[c] != a || Poses[a].Position == Poses[c].Position)
                throw new InvalidOperationException("조각 방향 교환이 3순환이 아닙니다.");
            return Canonical((a, b, c));
        }

        public List<RubikNotation.Move> Word((int A, int B, int C) triple)
        {
            var setup = Paths[Canonical(triple)].Select(i => _actions[i]).ToList();
            return Inverse(setup).Concat(_base).Concat(setup).ToList();
        }

        private static (int A, int B, int C) Canonical((int A, int B, int C) t) =>
            t.A < t.B && t.A < t.C ? t : t.B < t.C ? (t.B, t.C, t.A) : (t.C, t.A, t.B);
    }
}
