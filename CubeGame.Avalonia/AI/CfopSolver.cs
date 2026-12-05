using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

/// <summary>Cross, four corner/edge pairs, two-look OLL, then two-look PLL.</summary>
internal sealed class CfopSolver(CubeNxN cube, CancellationToken cancellationToken)
{
    private readonly List<RubikNotation.Move> _moves = new();
    private readonly List<SolveStage> _stages = new();
    private Dictionary<FaceDir, Color> _scheme = new();
    public long Nodes { get; private set; }

    private const string Line = "F R U R' U' F'";
    private const string LShape = "F S R U R' U' S' F'"; // f R U R' U' f'
    private const string APerm = "R' F R' B2 R F' R' B2 R2";
    private const string YPerm = "F R U' R' U' R U R' F' R U R' U' R' F R F'";
    private static readonly string[] Upper = ["U", "U'", "U2"];
    private static readonly string[] CornerOll =
    [
        "R U R' U R U2 R'", "R U2 R' U' R U' R'",
        "R U R' U R U' R' U R U2 R'", "R U2 R2 U' R2 U' R2 U2 R",
        "R2 D R' U2 R D' R' U2 R'",
        "R M' U R' U' R' M F R F'", // r U R' U' r' F R F'
        "F' R M' U R' U' R' M F R", // F' r U R' U' r' F R
    ];
    private static readonly string[] EdgePll =
    [
        "R U' R U R U R U' R' U' R2", "R2 U R U R' U' R' U' R' U R'",
        "M2 U M2 U2 M2 U M2", "M' U M2 U M2 U M' U2 M2 U'",
    ];

    public (List<RubikNotation.Move> Moves, List<SolveStage> Stages) Solve(Action<string> progress)
    {
        if (cube.Size != 3) throw new ArgumentException("CFOP 마무리에는 3×3 상태가 필요합니다.");
        Phase(1, "Cross · 흰색 십자", () =>
        {
            _moves.AddRange(LayerByLayerSolver.SolveWhiteCross(cube, cancellationToken));
            _scheme = Centers(cube);
        }, () => cube.AllCubies.Where(p => p.GY == -1 && StickerCount(p) == 2).All(p => Home(p, _scheme)));
        Phase(2, "F2L · 코너·모서리 네 쌍", SolvePairs, () => FirstTwoLayers(cube));
        Phase(3, "OLL · 윗면 방향 (2-look)", () =>
        {
            MacroSearch(EdgeOrientationKey, c => EdgeOrientationKey(c) == "1111",
                Upper.Concat(new[] { Line, LShape, Line + " " + LShape }));
            MacroSearch(CornerOrientationKey, YellowFace, Upper.Concat(CornerOll));
        }, () => FirstTwoLayers(cube) && YellowFace(cube));
        Phase(4, "PLL · 윗층 자리 (2-look)", () =>
        {
            MacroSearch(c => PermutationKey(c, true), c => TopCorners(c).All(p => Home(p, _scheme)),
                Upper.Concat(new[] { APerm, YPerm }));
            MacroSearch(c => PermutationKey(c, false), CubeVerifier.IsSolved,
                Enumerable.Range(0, 4).SelectMany(yaw => EdgePll.Take(2).Select(word => Yaw(word, yaw))).Concat(EdgePll.Skip(2)));
        }, () => CubeVerifier.IsSolved(cube));
        return (_moves, _stages);

        void Phase(int number, string title, Action solve, Func<bool> check)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = $"CFOP {number}단계 · {title}";
            progress(name);
            solve();
            if (!check()) throw new InvalidOperationException($"{name} 검증에 실패했습니다.");
            _stages.Add(new(name, _moves.Count));
        }
    }

    private void Apply(IEnumerable<RubikNotation.Move> moves)
    {
        foreach (var move in moves)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            _moves.Add(move);
        }
    }

    private static GridPoint Slot(int slot, int y)
    {
        var a = Normal(Sides[slot]); var b = Normal(Sides[(slot + 1) % 4]);
        return new(a.X + b.X, y, a.Z + b.Z);
    }
    private bool PairHome(int slot) => Home(Piece(cube, Slot(slot, -1)), _scheme) && Home(Piece(cube, Slot(slot, 0)), _scheme);
    private static Cubie Find(CubeNxN c, params Color[] colors) => c.AllCubies.Single(p =>
        StickerCount(p) == colors.Length && colors.All(color => p.FaceColors.Contains(color)));
    private static FaceDir ColorFace(Cubie p, Color color) => (FaceDir)Array.IndexOf(p.FaceColors, color);
    private static FaceDir Direction(GridPoint n) => Enum.GetValues<FaceDir>().Single(face => Normal(face) == n);

    private void SolvePairs()
    {
        for (int slot = 0; slot < 4; slot++)
        {
            if (PairHome(slot)) continue;
            int mask = Enumerable.Range(0, 4).Where(i => !PairHome(i)).Aggregate(0, (bits, i) => bits | (1 << i));
            var table = PairTables.GetOrAdd((mask, slot), key => new Lazy<PairTable>(() => new(key.Mask, key.Slot))).Value;
            var front = _scheme[Sides[slot]]; var side = _scheme[Sides[(slot + 1) % 4]];
            var corner = Find(cube, _scheme[FaceDir.Down], front, side);
            var edge = Find(cube, front, side);
            var pose = new PairPose(new(Position(corner), ColorFace(corner, _scheme[FaceDir.Down])),
                new(Position(edge), ColorFace(edge, front)));
            while (pose != table.Goal)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Nodes++;
                if (!table.TowardGoal.TryGetValue(pose, out var step))
                    throw new InvalidOperationException("CFOP F2L 조각의 위치·방향이 올바르지 않습니다.");
                Apply(table.Actions[step.Action]);
                pose = step.Next;
            }
            if (!PairHome(slot)) throw new InvalidOperationException("CFOP F2L 쌍 삽입 검증에 실패했습니다.");
        }
    }

    private readonly record struct PiecePose(GridPoint Position, FaceDir Marker);
    private readonly record struct PairPose(PiecePose Corner, PiecePose Edge);
    private static readonly ConcurrentDictionary<(int Mask, int Slot), Lazy<PairTable>> PairTables = new();

    private sealed class PairTable
    {
        public PairPose Goal { get; }
        public List<RubikNotation.Move>[] Actions { get; }
        public Dictionary<PairPose, (PairPose Next, int Action)> TowardGoal { get; } = new();

        public PairTable(int mask, int slot)
        {
            Goal = new(new(Slot(slot, -1), FaceDir.Down), new(Slot(slot, 0), Sides[slot]));
            Actions = Upper.Concat(Enumerable.Range(0, 4).Where(i => (mask & (1 << i)) != 0).SelectMany(i =>
                new[] { "R U R'", "R U' R'", "F' U F", "F' U' F" }.Select(word => Yaw(word, i))))
                .Select(word => RubikNotation.Parse(word)).ToArray();
            // All actions retain the cross and the previously completed pairs.
            var solved = new CubeNxN(); var scheme = Centers(solved);
            foreach (var action in Actions)
            {
                var check = CubeVerifier.Clone(solved); CubeAlgorithmTools.Apply(check, action);
                if (!check.AllCubies.Where(p => p.GY == -1 && StickerCount(p) == 2).All(p => Home(p, scheme)) ||
                    Enumerable.Range(0, 4).Where(i => (mask & (1 << i)) == 0)
                    .Any(i => !Home(Piece(check, Slot(i, -1)), scheme) || !Home(Piece(check, Slot(i, 0)), scheme)))
                    throw new InvalidOperationException("CFOP F2L 공식이 완료한 쌍을 보존하지 않습니다.");
            }
            var inverse = Actions.Select(Inverse).ToArray();
            var queue = new Queue<PairPose>();
            TowardGoal.Add(Goal, (Goal, -1)); queue.Enqueue(Goal);
            while (queue.TryDequeue(out var next))
            for (int action = 0; action < Actions.Length; action++)
            {
                var before = Transform(next, inverse[action]);
                if (TowardGoal.TryAdd(before, (next, action))) queue.Enqueue(before);
            }
            int locations = 4 + BitOperations.PopCount((uint)mask);
            if (TowardGoal.Count != 6 * locations * locations)
                throw new InvalidOperationException("CFOP F2L의 모든 쌍 위치·방향을 구성하지 못했습니다.");
        }

        private static PairPose Transform(PairPose pose, IEnumerable<RubikNotation.Move> moves)
        {
            foreach (var move in moves) pose = new(Turn(pose.Corner, move), Turn(pose.Edge, move));
            return pose;
        }
        private static PiecePose Turn(PiecePose pose, RubikNotation.Move move) => pose.Position.At(move.Axis) != move.Layer ? pose
            : new(pose.Position.Rotate(move.Axis, move.Clockwise), Direction(Normal(pose.Marker).Rotate(move.Axis, move.Clockwise)));
    }

    private void MacroSearch(Func<CubeNxN, string> key, Func<CubeNxN, bool> goal, IEnumerable<string> formulas)
    {
        if (goal(cube)) return;
        var actions = formulas.Select(word => RubikNotation.Parse(word)).ToArray();
        var queue = new Queue<(CubeNxN Cube, List<RubikNotation.Move> Path)>();
        var seen = new HashSet<string> { key(cube) };
        queue.Enqueue((CubeVerifier.Clone(cube), new()));
        while (queue.TryDequeue(out var node))
        {
            cancellationToken.ThrowIfCancellationRequested(); Nodes++;
            foreach (var word in actions)
            {
                var next = CubeVerifier.Clone(node.Cube); CubeAlgorithmTools.Apply(next, word);
                if (!seen.Add(key(next))) continue;
                var path = node.Path.Concat(word).ToList();
                if (goal(next)) { Apply(path); return; }
                if (seen.Count > 600) throw new InvalidOperationException("CFOP 공식 패턴 범위를 벗어났습니다.");
                queue.Enqueue((next, path));
            }
        }
        throw new InvalidOperationException("CFOP 공식으로 다음 단계에 도달할 수 없는 상태입니다.");
    }

    private static string Yaw(string word, int yaw)
    {
        const string ring = "FRBL";
        return string.Join(' ', word.Split(' ').Select(token => ring.IndexOf(token[0]) is int i && i >= 0
            ? ring[(i + yaw) % 4] + token[1..] : token));
    }
    private bool FirstTwoLayers(CubeNxN c) => c.AllCubies.Where(p => p.GY <= 0).All(p => Home(p, _scheme));
    private bool YellowFace(CubeNxN c) => c.AllCubies.Where(p => p.GY == 1).All(p => p.FaceColors[(int)FaceDir.Up] == _scheme[FaceDir.Up]);
    private static IEnumerable<Cubie> TopCorners(CubeNxN c) => Enumerable.Range(0, 4).Select(i => Piece(c, Slot(i, 1)));
    private string EdgeOrientationKey(CubeNxN c) => string.Concat(Sides.Select(face =>
        Piece(c, Normal(face) + new GridPoint(0, 1, 0)).FaceColors[(int)FaceDir.Up] == _scheme[FaceDir.Up] ? '1' : '0'));
    private string CornerOrientationKey(CubeNxN c) => string.Concat(TopCorners(c).Select(p =>
        (char)('0' + Array.FindIndex(p.FaceColors, color => color == _scheme[FaceDir.Up]))));
    private static string PermutationKey(CubeNxN c, bool corners) => string.Join(';', Enumerable.Range(0, 4).Select(i =>
        ColorSet(Piece(c, corners ? Slot(i, 1) : Normal(Sides[i]) + new GridPoint(0, 1, 0)))));
}
