using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;
using static CubeGame.Avalonia.AI.CubeAlgorithmTools;

namespace CubeGame.Avalonia.AI;

/// <summary>Seven LBL phases. Small piece/pattern searches choose verified beginner formulas.</summary>
internal sealed class LayerByLayerSolver(CubeNxN cube, CancellationToken cancellationToken)
{
    private readonly List<RubikNotation.Move> _moves = new();
    private readonly List<SolveStage> _stages = new();
    private Dictionary<FaceDir, Color> _scheme = new();
    public long Nodes { get; private set; }
    private static readonly Lazy<CrossTable> Cross = new(() => new CrossTable());

    internal static List<RubikNotation.Move> SolveWhiteCross(CubeNxN cube, CancellationToken cancellationToken)
    {
        var solver = new LayerByLayerSolver(cube, cancellationToken);
        solver.OrientWhiteDown();
        solver._scheme = Centers(cube);
        solver.SolveCross();
        return solver._moves;
    }

    public (List<RubikNotation.Move> Moves, List<SolveStage> Stages) Solve(Action<string> progress,
        int startStage = 1, bool keepOrientation = false)
    {
        if (cube.Size != 3) throw new ArgumentException("LBL 마무리에는 3×3 상태가 필요합니다.");
        if (startStage is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(startStage));
        _scheme = Centers(cube);
        Phase(1, "흰색 십자", () => { if (!keepOrientation) OrientWhiteDown(); _scheme = Centers(cube); SolveCross(); }, () => CrossSolved(cube));
        Phase(2, "흰색 코너", SolveCorners, () => BottomSolved(cube));
        Phase(3, "2층 모서리", SolveMiddle, () => FirstTwoLayers(cube));
        Phase(4, "노란 십자", () => MacroSearch(EdgeOrientationKey,
            c => EdgeOrientationKey(c) == "1111", new[] { "U", "U'", "F R U R' U' F'" }),
            () => FirstTwoLayers(cube) && EdgeOrientationKey(cube) == "1111");
        Phase(5, "노란 면", () => MacroSearch(CornerOrientationKey,
            c => c.AllCubies.Where(p => p.GY == 1 && StickerCount(p) == 3)
                .All(p => p.FaceColors[(int)FaceDir.Up] == _scheme[FaceDir.Up]),
            new[] { "U", "U'", "R U R' U R U2 R'", "R U2 R' U' R U' R'" }),
            () => FirstTwoLayers(cube) && YellowFace(cube));
        Phase(6, "노란 코너 자리", () => MacroSearch(c => PermutationKey(c, corners: true),
            c => TopCorners(c).All(p => Home(p, _scheme)),
            new[] { "U", "U'", "R' F R' B2 R F' R' B2 R2" }),
            () => FirstTwoLayers(cube) && YellowFace(cube) && TopCorners(cube).All(p => Home(p, _scheme)));
        Phase(7, "노란 모서리 자리", () => MacroSearch(c => PermutationKey(c, corners: false),
            CubeVerifier.IsSolved, Enumerable.Range(0, 4).SelectMany(yaw => new[]
            {
                Yaw("R U' R U R U R U' R' U' R2", yaw),
                Yaw("R2 U R U R' U' R' U' R' U R'", yaw),
            }).ToArray()), () => CubeVerifier.IsSolved(cube));
        return (_moves, _stages);

        void Phase(int number, string title, Action solve, Func<bool> check)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (number < startStage)
            {
                if (!check()) throw new InvalidOperationException($"이미 완료된 LBL {number}단계의 조건이 맞지 않습니다.");
                return;
            }
            if (keepOrientation) title = number switch
            {
                1 => "아랫면 십자", 2 => "아랫면 코너", 3 => "2층 모서리", 4 => "윗면 십자",
                5 => "윗면", 6 => "윗층 코너 자리", _ => "윗층 모서리 자리",
            };
            string name = $"LBL {number}단계 · {title}";
            progress(name);
            solve();
            if (!check()) throw new InvalidOperationException($"{name} 검증에 실패했습니다.");
            _stages.Add(new(name, _moves.Count));
        }
    }

    private void Apply(IEnumerable<RubikNotation.Move> word)
    {
        foreach (var move in word)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cube.RotateLayer(move.Axis, move.Layer, move.Clockwise);
            _moves.Add(move);
        }
    }
    private void Apply(string notation) => Apply(RubikNotation.Parse(notation));
    private static string Yaw(string formula, int yaw)
    {
        const string ring = "FRBL";
        return string.Join(' ', formula.Split(' ').Select(token =>
            ring.IndexOf(token[0]) is int i && i >= 0 ? ring[(i + yaw) % 4] + token[1..] : token));
    }
    private static GridPoint Slot(int yaw, int y)
    {
        var a = Normal(Sides[yaw]); var b = Normal(Sides[(yaw + 1) % 4]);
        return new(a.X + b.X, y, a.Z + b.Z);
    }
    private Cubie FindPiece(params Color[] colors)
    {
        string key = ColorSet(colors);
        return cube.AllCubies.Single(p => ColorSet(p) == key);
    }

    private void OrientWhiteDown()
    {
        var queue = new Queue<(CubeNxN Cube, List<RubikNotation.Move> Path)>();
        var seen = new HashSet<string>();
        queue.Enqueue((CubeVerifier.Clone(cube), new()));
        while (queue.TryDequeue(out var node))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var centers = Centers(node.Cube);
            string key = string.Join(',', Enum.GetValues<FaceDir>().Select(face => ColorId(centers[face])));
            if (!seen.Add(key)) continue;
            if (centers[FaceDir.Down] == Colors.White && centers[FaceDir.Front] == Color.FromRgb(50, 200, 50))
            { Apply(node.Path); return; }
            foreach (var axis in Enum.GetValues<LayerAxis>())
            foreach (bool cw in new[] { true, false })
            {
                var word = cube.Layers.Select(layer => new RubikNotation.Move(axis, layer, cw)).ToList();
                var next = CubeVerifier.Clone(node.Cube); CubeAlgorithmTools.Apply(next, word);
                queue.Enqueue((next, node.Path.Concat(word).ToList()));
            }
        }
        throw new InvalidOperationException("센터 색을 흰색 아래·초록 앞 방향으로 정렬할 수 없습니다.");
    }

    private void SolveCross()
    {
        int state = 0, scale = 1;
        foreach (var side in Sides)
        {
            var piece = FindPiece(_scheme[FaceDir.Down], _scheme[side]);
            var direction = Enum.GetValues<FaceDir>().Single(face => piece.FaceColors[(int)face] == _scheme[FaceDir.Down]);
            state += Cross.Value.Index[(Position(piece), Normal(direction))] * scale;
            scale *= 24;
        }
        while (state != Cross.Value.Goal)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int action = Cross.Value.TowardGoal[state];
            if (action < 0) throw new InvalidOperationException("흰 십자 조각 상태가 유효하지 않습니다.");
            Apply(new[] { CrossTable.Actions[action] });
            state = Cross.Value.Next(state, action);
        }
    }

    private void SolveCorners()
    {
        for (int yaw = 0; yaw < 4; yaw++)
        {
            var piece = FindPiece(_scheme[FaceDir.Down], _scheme[Sides[yaw]], _scheme[Sides[(yaw + 1) % 4]]);
            if (Home(piece, _scheme)) continue;
            if (piece.GY == -1)
            {
                int at = Enumerable.Range(0, 4).Single(i => Position(piece) == Slot(i, -1));
                Apply(Yaw("R U R' U'", at));
            }
            for (int i = 0; Position(piece) != Slot(yaw, 1); i++)
            {
                if (i == 4) throw new InvalidOperationException("흰 코너를 윗층에 놓지 못했습니다.");
                Apply("U");
            }
            for (int repeat = 0; !Home(piece, _scheme); repeat++)
            {
                if (repeat == 6) throw new InvalidOperationException("흰 코너 삽입 공식이 종료되지 않았습니다.");
                Apply(Yaw("R U R' U'", yaw));
            }
        }
    }

    private void SolveMiddle()
    {
        const string right = "U R U' R' U' F' U F", left = "U' L' U L U F U' F'";
        for (int yaw = 0; yaw < 4; yaw++)
        {
            var front = Sides[yaw]; var side = Sides[(yaw + 1) % 4];
            var piece = FindPiece(_scheme[front], _scheme[side]);
            if (Home(piece, _scheme)) continue;
            if (piece.GY == 0)
            {
                int at = Enumerable.Range(0, 4).Single(i => Position(piece) == Slot(i, 0));
                Apply(Yaw(right, at));
            }
            bool inserted = false;
            for (int i = 0; i < 4; i++)
            {
                if (Position(piece) == Normal(front) + new GridPoint(0, 1, 0) &&
                    piece.FaceColors[(int)front] == _scheme[front])
                { Apply(Yaw(right, yaw)); inserted = true; break; }
                if (Position(piece) == Normal(side) + new GridPoint(0, 1, 0) &&
                    piece.FaceColors[(int)side] == _scheme[side])
                { Apply(Yaw(left, (yaw + 1) % 4)); inserted = true; break; }
                Apply("U");
            }
            if (!inserted || !Home(piece, _scheme)) throw new InvalidOperationException("2층 모서리 삽입 검증에 실패했습니다.");
        }
    }

    // The key contains exactly the pattern this formula stage changes. No neural/global solve is used.
    private void MacroSearch(Func<CubeNxN, string> key, Func<CubeNxN, bool> goal, string[] formulas)
    {
        if (goal(cube)) return;
        var actions = formulas.Select(f => RubikNotation.Parse(f)).ToArray();
        var queue = new Queue<(CubeNxN Cube, List<RubikNotation.Move> Path)>();
        var seen = new HashSet<string> { key(cube) };
        queue.Enqueue((CubeVerifier.Clone(cube), new()));
        while (queue.TryDequeue(out var node))
        {
            cancellationToken.ThrowIfCancellationRequested();
            Nodes++;
            foreach (var word in actions)
            {
                var next = CubeVerifier.Clone(node.Cube); CubeAlgorithmTools.Apply(next, word);
                if (!seen.Add(key(next))) continue;
                var path = node.Path.Concat(word).ToList();
                if (goal(next)) { Apply(path); return; }
                if (seen.Count > 600) throw new InvalidOperationException("LBL 공식 패턴 범위를 벗어났습니다.");
                queue.Enqueue((next, path));
            }
        }
        throw new InvalidOperationException("LBL 공식으로 다음 단계에 도달할 수 없는 상태입니다.");
    }

    private bool CrossSolved(CubeNxN c) => c.AllCubies.Where(p => p.GY == -1 && StickerCount(p) == 2).All(p => Home(p, _scheme));
    private bool BottomSolved(CubeNxN c) => c.AllCubies.Where(p => p.GY == -1).All(p => Home(p, _scheme));
    private bool FirstTwoLayers(CubeNxN c) => c.AllCubies.Where(p => p.GY <= 0).All(p => Home(p, _scheme));
    private bool YellowFace(CubeNxN c) => c.AllCubies.Where(p => p.GY == 1).All(p => p.FaceColors[(int)FaceDir.Up] == _scheme[FaceDir.Up]);
    private static IEnumerable<Cubie> TopCorners(CubeNxN c) => Enumerable.Range(0, 4).Select(i => Piece(c, Slot(i, 1)));
    private string EdgeOrientationKey(CubeNxN c) => string.Concat(Sides.Select(face =>
        Piece(c, Normal(face) + new GridPoint(0, 1, 0)).FaceColors[(int)FaceDir.Up] == _scheme[FaceDir.Up] ? '1' : '0'));
    private string CornerOrientationKey(CubeNxN c) => string.Concat(TopCorners(c).Select(p =>
        (char)('0' + Array.FindIndex(p.FaceColors, color => color == _scheme[FaceDir.Up]))));
    private string PermutationKey(CubeNxN c, bool corners) => string.Join(';', Enumerable.Range(0, 4).Select(i =>
        ColorSet(Piece(c, corners ? Slot(i, 1) : Normal(Sides[i]) + new GridPoint(0, 1, 0)))));

    private sealed class CrossTable
    {
        public static readonly RubikNotation.Move[] Actions = RubikNotation.Parse("F F' R R' B B' L L' U U' D D'").ToArray();
        public readonly Dictionary<(GridPoint Pos, GridPoint Normal), int> Index = new();
        public readonly sbyte[] TowardGoal = new sbyte[24 * 24 * 24 * 24];
        private readonly int[,] _transition = new int[24, Actions.Length];
        public int Goal { get; }

        public CrossTable()
        {
            foreach (var c in new CubeNxN().AllCubies.Where(p => StickerCount(p) == 2))
            foreach (var face in Enum.GetValues<FaceDir>().Where(f => c.FaceColors[(int)f].A != 0))
                Index.Add((Position(c), Normal(face)), Index.Count);
            foreach (var (pose, i) in Index)
            for (int a = 0; a < Actions.Length; a++)
            {
                var move = Actions[a];
                var next = pose.Pos.At(move.Axis) == move.Layer
                    ? (pose.Pos.Rotate(move.Axis, move.Clockwise), pose.Normal.Rotate(move.Axis, move.Clockwise)) : pose;
                _transition[i, a] = Index[next];
            }
            int goal = 0, scale = 1;
            foreach (var side in Sides)
            { goal += Index[(Normal(side) + new GridPoint(0, -1, 0), Normal(FaceDir.Down))] * scale; scale *= 24; }
            Goal = goal;
            Array.Fill(TowardGoal, (sbyte)-1);
            var queue = new int[TowardGoal.Length]; int read = 0, write = 0;
            queue[write++] = Goal; TowardGoal[Goal] = -2;
            while (read < write)
            {
                int current = queue[read++];
                for (int action = 0; action < Actions.Length; action++)
                {
                    int next = Next(current, action);
                    if (TowardGoal[next] != -1) continue;
                    TowardGoal[next] = (sbyte)(action ^ 1);
                    queue[write++] = next;
                }
            }
        }
        public int Next(int state, int action)
        {
            int next = 0, scale = 1;
            for (int i = 0; i < 4; i++)
            { next += _transition[state % 24, action] * scale; scale *= 24; state /= 24; }
            return next;
        }
    }
}
