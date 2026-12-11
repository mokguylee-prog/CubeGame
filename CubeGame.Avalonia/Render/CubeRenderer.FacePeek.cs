using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    public enum PeekSide { Left, Right, Above, Below }
    public FaceDir? PeekFace { get; private set; }
    public PeekSide? ExpandedSide { get; private set; }
    public float PeekProgress { get; private set; }
    public float PeekAngle => MathF.PI / 4 * PeekEase;
    private float PeekEase => PeekProgress * PeekProgress * (3 - 2 * PeekProgress);

    public IReadOnlyDictionary<PeekSide, FaceDir> HiddenFaceTargets()
    {
        var hidden = new[] { (FaceDir.Right, FaceDir.Left), (FaceDir.Up, FaceDir.Down), (FaceDir.Front, FaceDir.Back) }
            .Select(pair => RotateView(GetFaceNormal(pair.Item1)).Z > RotateView(GetFaceNormal(pair.Item2)).Z
                ? pair.Item1 : pair.Item2)
            .Select(face => (Face: face, Normal: RotateView(GetFaceNormal(face)))).ToArray();
        var vertical = hidden.OrderByDescending(p => Math.Abs(p.Normal.Y)).First();
        var sides = hidden.Where(p => p.Face != vertical.Face).OrderBy(p => p.Normal.X).ToArray();
        return new Dictionary<PeekSide, FaceDir>
        {
            [PeekSide.Left] = sides[0].Face,
            [PeekSide.Right] = sides[1].Face,
            [vertical.Normal.Y >= 0 ? PeekSide.Above : PeekSide.Below] = vertical.Face,
        };
    }

    public void TogglePeek(FaceDir face)
    {
        if (!Enum.IsDefined(face)) throw new ArgumentOutOfRangeException(nameof(face));
        if (PeekFace == face) { ClosePeek(); return; }
        var targets = HiddenFaceTargets();
        if (!targets.Values.Contains(face)) return; // Ignore an outdated button after a view change.
        PeekFace = face;
        ExpandedSide = targets.Single(p => p.Value == face).Key;
        PeekProgress = 0;
    }

    public void ClosePeek() { PeekFace = null; ExpandedSide = null; PeekProgress = 0; }
    public void AdvancePeek(float elapsedSeconds)
    {
        if (PeekFace is not null && float.IsFinite(elapsedSeconds) && elapsedSeconds > 0)
            PeekProgress = Math.Min(1, PeekProgress + elapsedSeconds / 0.24f);
    }

    private sealed class InspectionScene
    {
        public List<FaceData> Body { get; } = new();
        public List<FaceData> Peek { get; } = new();
        public List<Point> Outline { get; } = new();
        public Point HingeStart, HingeEnd;
        public FaceDir? AttachedTo;
        public List<FaceData> PaintOrder => Body.Concat(Peek).OrderByDescending(f => f.Depth).ToList();
        public Rect Bounds => BoundsOf(Body.Concat(Peek).SelectMany(f => f.Points).Concat(Outline));
        // 층 회전 중에는 돌아가는 층이 튀어나와 Bounds가 매 프레임 바뀝니다. 위치 맞춤·버튼 배치는
        // 회전하지 않은 큐브의 범위를 써서, 순방향/역방향 재생 중 큐브 중심이 흔들리지 않게 합니다.
        public Rect? StableBounds;
        public Rect LayoutBounds => StableBounds ?? Bounds;
    }

    // 위치 맞춤 변환(평행 이동 + 균일 배율)을 사각형에도 똑같이 적용합니다.
    private static Rect MapRect(Rect r, Func<Point, Point> map) => new(map(r.TopLeft), map(r.BottomRight));

    private static Rect BoundsOf(IEnumerable<FaceData> faces) => BoundsOf(faces.SelectMany(f => f.Points));
    private static Rect BoundsOf(IEnumerable<Point> source)
    {
        var points = source.ToArray();
        if (points.Length == 0) return default;
        double left = points.Min(p => p.X), top = points.Min(p => p.Y);
        return new Rect(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
    }

    private Rect InspectionViewport(int w, int h) => new(306, 92, Math.Max(120, w - 612), Math.Max(220, h - 166 - BottomOverlayHeight));

    private FaceDir PeekAdjacentFace(FaceDir face)
    {
        var normal = GetFaceNormal(face);
        var adjacent = Enum.GetValues<FaceDir>().Where(f => Math.Abs(Vector3.Dot(normal, GetFaceNormal(f))) < 0.01f).ToArray();
        var visible = adjacent.Where(f => RotateView(GetFaceNormal(f)).Z <= 0.02f).ToArray();
        return (visible.Length > 0 ? visible : adjacent).MaxBy(f =>
        {
            var edge = RotateView(normal + GetFaceNormal(f));
            return ExpandedSide switch { PeekSide.Left => -edge.X, PeekSide.Right => edge.X,
                PeekSide.Above => edge.Y, _ => -edge.Y };
        });
    }

    private static Vector3 RotateAround(Vector3 p, Vector3 axis, float angle)
    {
        float c = MathF.Cos(angle), s = MathF.Sin(angle);
        return p * c + Vector3.Cross(axis, p) * s + axis * (Vector3.Dot(axis, p) * (1 - c));
    }

    private InspectionScene BuildInspectionScene(int w, int h, CubeNxN cube, LayerTurnAnimation? turn = null)
    {
        var scene = new InspectionScene();
        Vector3 inspectionAxis = Vector3.UnitY;
        float inspectionTilt = 0;
        if (PeekFace is { } hidden)
        {
            scene.AttachedTo = PeekAdjacentFace(hidden);
            var n = GetFaceNormal(hidden); var a = GetFaceNormal(scene.AttachedTo.Value);
            // A directly opposite face has its entire hinge behind the front face in a head-on view.
            // Reveal that edge temporarily, without changing the saved viewing basis or notation.
            if (RotateView(n).Z > 0.98f && Math.Abs(RotateView(a).Z) < 0.05f)
            {
                inspectionAxis = RotateView(Vector3.Cross(n, a)).Normalized();
                inspectionTilt = 0.4f * PeekEase;
            }
        }
        Vector3 View(Vector3 p) => inspectionTilt == 0 ? RotateView(p) : RotateAround(RotateView(p), inspectionAxis, inspectionTilt);
        scene.Body.AddRange(BuildMainFaces(w, h, cube, turn, View));
        if (PeekFace is { } direction)
        {
            float extent = 1.5f - 0.15f / cube.Size;
            var normal = GetFaceNormal(direction);
            var adjoining = GetFaceNormal(scene.AttachedTo!.Value);
            var axis = Vector3.Cross(normal, adjoining);
            var pivot = (normal + adjoining) * extent;
            // Open outward past the adjoining plane by 45 degrees, never through the cube interior.
            float angle = (MathF.PI / 2 + MathF.PI / 4) * PeekEase;
            Vector3 Unfold(Vector3 p)
            {
                return pivot + RotateAround(p - pivot, axis, angle);
            }
            Point Project(Vector3 p)
            {
                var (screen, _) = _cam.Project(View(p), w, h);
                return new Point(screen.X, screen.Y);
            }
            scene.HingeStart = Project(pivot - axis * extent);
            scene.HingeEnd = Project(pivot + axis * extent);
            var u = direction switch { FaceDir.Right => Vector3.UnitZ, FaceDir.Left => -Vector3.UnitZ,
                FaceDir.Back => -Vector3.UnitX, _ => Vector3.UnitX };
            var v = direction switch { FaceDir.Up => Vector3.UnitZ, FaceDir.Down => -Vector3.UnitZ, _ => Vector3.UnitY };
            foreach (var (dx, dy) in new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) })
                scene.Outline.Add(Project(Unfold(normal * extent + u * (dx * extent) + v * (dy * extent))));
            float halfCell = 0.45f * 3 / cube.Size;
            for (int row = 0; row < cube.Size; row++)
            for (int column = 0; column < cube.Size; column++)
            {
                var cubie = CubeFaceLayout.Sticker(cube, direction, row, column);
                var center = cubie.WorldPos * (3f / (cube.Size * cube.LayerStep)) + normal * halfCell;
                var points = new List<Point>(); float depth = 0;
                foreach (var (dx, dy) in new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) })
                {
                    var world = Unfold(center + u * (dx * halfCell) + v * (dy * halfCell));
                    var (screen, z) = _cam.Project(View(world), w, h);
                    points.Add(new Point(screen.X, screen.Y)); depth += z;
                }
                scene.Peek.Add(new FaceData { Cubie = cubie, Face = direction, Color = cubie.FaceColors[(int)direction],
                    Points = Inset(points, 0.88), Depth = depth / 4 });
            }
        }
        if (turn is not null)
        {
            var still = BuildMainFaces(w, h, cube, null, View);
            scene.StableBounds = BoundsOf(still.SelectMany(f => f.Points)
                .Concat(scene.Peek.SelectMany(f => f.Points)).Concat(scene.Outline));
        }
        FitInspectionScene(scene, w, h);
        return scene;
    }

    private void FitInspectionScene(InspectionScene scene, int w, int h)
    {
        var viewport = InspectionViewport(w, h);
        Rect area;
        if (PeekFace is null)
            area = new Rect(viewport.Left + 118, viewport.Top + 76,
                Math.Max(80, viewport.Width - 236), Math.Max(120, viewport.Height - 152));
        else
        {
            // Reserve space for buttons around the whole connected assembly.
            double left = ExpandedSide == PeekSide.Left ? 8 : 114;
            double right = ExpandedSide == PeekSide.Right ? 8 : 114;
            area = new Rect(viewport.Left + left, viewport.Top + 58,
                Math.Max(80, viewport.Width - left - right), Math.Max(120, viewport.Height - 116));
        }
        var bounds = scene.LayoutBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || area.Contains(bounds)) { ApplyObstacleLayout(scene, w, h); return; }
        double scale = Math.Min(1, Math.Min(area.Width / bounds.Width, area.Height / bounds.Height));
        Point Fit(Point p) => area.Center + (p - bounds.Center) * scale;
        void FitFaces(List<FaceData> faces)
        {
            for (int i = 0; i < faces.Count; i++)
            {
                var face = faces[i]; face.Points = face.Points.Select(Fit).ToList(); faces[i] = face;
            }
        }
        // A single scale/translation keeps both sides of the hinge coincident at every animation frame.
        FitFaces(scene.Body); FitFaces(scene.Peek);
        for (int i = 0; i < scene.Outline.Count; i++) scene.Outline[i] = Fit(scene.Outline[i]);
        scene.HingeStart = Fit(scene.HingeStart); scene.HingeEnd = Fit(scene.HingeEnd);
        if (scene.StableBounds is { } stable) scene.StableBounds = MapRect(stable, Fit);
        ApplyObstacleLayout(scene, w, h);
    }

    public IReadOnlyDictionary<FaceDir, Rect> FaceButtonBounds(int w, int h, CubeNxN cube)
        => FaceButtonBounds(w, h, BuildInspectionScene(w, h, cube));

    // 펼치기 직전(접힌 상태)의 버튼 위치. 펼친 뒤 접기 버튼을 누른 자리 근처에 그대로 두는 데 씁니다.
    private readonly Dictionary<FaceDir, Rect> _closedButtonAnchors = new();
    // 좌우 버튼의 세로 위치(큐브 높이 비율). 가운데보다 조금 아래에 두어 펼친 면과 덜 겹치게 합니다.
    public const double SideButtonHeightRatio = 0.72;

    private IReadOnlyDictionary<FaceDir, Rect> FaceButtonBounds(int w, int h, InspectionScene scene)
    {
        if (w < 900 || h < 700) return new Dictionary<FaceDir, Rect>();
        var viewport = InspectionViewport(w, h);
        var assembly = scene.LayoutBounds;
        const double width = 96, height = 32, gap = 18, clearance = 8;
        Rect At(double x, double y) => new(Math.Clamp(x, viewport.Left, viewport.Right - width),
            Math.Clamp(y, viewport.Top, viewport.Bottom - height), width, height);
        var result = new Dictionary<FaceDir, Rect>();
        var targets = HiddenFaceTargets();
        double sideY = assembly.Top + assembly.Height * SideButtonHeightRatio - height / 2;
        foreach (var (side, face) in targets)
        {
            if (PeekFace == face) continue;
            result[face] = side switch
            {
                PeekSide.Left => At(assembly.Left - width - gap, sideY),
                PeekSide.Right => At(assembly.Right + gap, sideY),
                PeekSide.Above => At(assembly.Center.X - width / 2, assembly.Top - height - gap),
                _ => At(assembly.Center.X - width / 2, assembly.Bottom + gap),
            };
        }
        if (PeekFace is null)
        {
            _closedButtonAnchors.Clear();
            foreach (var (face, rect) in result) _closedButtonAnchors[face] = rect;
        }
        else if (PeekFace is { } expanded)
        {
            // Keep a fold button even after the open face rotates into the visible half of the cube.
            var side = targets.Where(t => t.Value == expanded).Select(t => (PeekSide?)t.Key).FirstOrDefault()
                ?? ExpandedSide ?? PeekSide.Below;
            result[expanded] = CloseButtonBounds(expanded, side);
        }
        return result;

        // 접기 버튼은 펼치기를 누른 자리에 둡니다. 펼친 면·큐브·다른 버튼과 겹칠 때만 같은 열에서
        // 펼친 면 바로 아래 또는 위 중 더 가까운 쪽으로 옮깁니다.
        Rect CloseButtonBounds(FaceDir face, PeekSide side)
        {
            var flap = BoundsOf(scene.Outline);
            var body = BoundsOf(scene.Body);
            bool Free(Rect r) => !r.Intersects(flap.Inflate(clearance)) && !r.Intersects(body.Inflate(clearance)) &&
                !result.Values.Any(other => r.Intersects(other.Inflate(4)));
            if (_closedButtonAnchors.TryGetValue(face, out var anchor))
            {
                var stay = At(anchor.X, anchor.Y);
                if (Free(stay)) return stay;
                var below = At(anchor.X, Math.Max(flap.Bottom, body.Bottom) + clearance);
                var above = At(anchor.X, Math.Min(flap.Top, body.Top) - height - clearance);
                var options = new[] { below, above }.Where(Free).OrderBy(r => Math.Abs(r.Y - anchor.Y)).ToArray();
                if (options.Length > 0) return options[0];
            }
            // 기준 위치가 없거나 둘 다 막혔으면 예전처럼 펼친 면의 위/아래에 둡니다.
            bool belowFlap = side is PeekSide.Below || side is PeekSide.Left or PeekSide.Right && targets.ContainsKey(PeekSide.Above);
            var fallback = side is PeekSide.Left or PeekSide.Right
                ? At(flap.Center.X - width / 2, belowFlap ? assembly.Bottom + gap : assembly.Top - height - gap)
                : At(assembly.Center.X - width / 2, belowFlap ? assembly.Bottom + gap : assembly.Top - height - gap);
            if (Free(fallback)) return fallback;
            // Rotation can make the expanded face visible, adding a fourth button. Keep folding accessible.
            foreach (var corner in new[] {
                At(viewport.Left, viewport.Top), At(viewport.Right - width, viewport.Top),
                At(viewport.Left, viewport.Bottom - height), At(viewport.Right - width, viewport.Bottom - height),
            })
                if (Free(corner)) return corner;
            return fallback;
        }
    }

    internal Rect InspectionBodyBounds(int w, int h, CubeNxN cube) => BoundsOf(BuildInspectionScene(w, h, cube).Body);
    internal Rect InspectionLayoutBounds(int w, int h, CubeNxN cube, LayerTurnAnimation? turn = null)
        => BuildInspectionScene(w, h, cube, turn).LayoutBounds;
    internal IReadOnlyDictionary<FaceDir, Rect> FaceButtonBounds(int w, int h, CubeNxN cube, LayerTurnAnimation? turn)
        => FaceButtonBounds(w, h, BuildInspectionScene(w, h, cube, turn));
    internal Rect InspectionFaceBounds(int w, int h, CubeNxN cube) => BoundsOf(BuildInspectionScene(w, h, cube).Peek);
    internal (Point Start, Point End, IReadOnlyList<Point> Outline, FaceDir? AttachedTo) InspectionHinge(int w, int h, CubeNxN cube)
    {
        var scene = BuildInspectionScene(w, h, cube);
        return (scene.HingeStart, scene.HingeEnd, scene.Outline, scene.AttachedTo);
    }
    internal IReadOnlyList<(StickerHit Hit, Point Center)> MainStickerCenters(int w, int h, CubeNxN cube) =>
        BuildInspectionScene(w, h, cube).Body.Select(f => (new StickerHit(f.Cubie, f.Face),
            new Point(f.Points.Average(p => p.X), f.Points.Average(p => p.Y)))).ToArray();
    internal IReadOnlyList<(StickerHit Hit, Point Center)> PeekStickerCenters(int w, int h, CubeNxN cube) =>
        BuildInspectionScene(w, h, cube).Peek.Select(f => (new StickerHit(f.Cubie, f.Face),
            new Point(f.Points.Average(p => p.X), f.Points.Average(p => p.Y)))).ToArray();

    private void DrawPeekSupport(DrawingContext dc, int w, int h, InspectionScene scene)
    {
        if (scene.Peek.Count == 0) return;
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(210, 12, 22, 36)),
            new Pen(new SolidColorBrush(Color.FromRgb(67, 104, 130)), 1.2), CreatePolygon(scene.Outline));
        dc.DrawLine(new Pen(Brushes.LightCyan, 2), scene.HingeStart, scene.HingeEnd);
        if (!FaceButtonBounds(w, h, scene).TryGetValue(PeekFace!.Value, out var button)) return;
        var text = new FormattedText($"{PeekFaceLabel(PeekFace.Value)} · 45°",
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, Brushes.LightCyan);
        dc.DrawText(text, new Point(button.Center.X - text.Width / 2,
            button.Top < scene.Bounds.Top ? button.Bottom + 3 : button.Top - 18));
    }

    public string PeekFaceLabel(FaceDir face) => FacePeekName(NotationFrame.ToDisplay(face));
    public static string FacePeekName(FaceDir face) => face switch
    {
        FaceDir.Front => "앞면 F", FaceDir.Back => "뒷면 B", FaceDir.Left => "왼쪽 면 L",
        FaceDir.Right => "오른쪽 면 R", FaceDir.Up => "윗면 U", _ => "아랫면 D",
    };
}
