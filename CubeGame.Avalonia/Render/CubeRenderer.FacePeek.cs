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

    private static Rect BoundsOf(IEnumerable<FaceData> faces)
    {
        var points = faces.SelectMany(f => f.Points).ToArray();
        if (points.Length == 0) return default;
        double left = points.Min(p => p.X), top = points.Min(p => p.Y);
        return new Rect(left, top, points.Max(p => p.X) - left, points.Max(p => p.Y) - top);
    }

    private static void FitFaces(List<FaceData> faces, Rect area, bool enlarge)
    {
        var bounds = BoundsOf(faces);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        double scale = Math.Min(area.Width / bounds.Width, area.Height / bounds.Height);
        if (!enlarge) scale = Math.Min(1, scale);
        for (int i = 0; i < faces.Count; i++)
        {
            var face = faces[i];
            face.Points = face.Points.Select(p => area.Center + (p - bounds.Center) * scale).ToList();
            faces[i] = face;
        }
    }

    private Rect InspectionViewport(int w, int h) => new(306, 92, Math.Max(120, w - 612), Math.Max(220, h - 166));

    private (Rect Body, Rect Face) InspectionAreas(int w, int h)
    {
        var v = InspectionViewport(w, h);
        var body = new Rect(v.Left + 118, v.Top + 76, Math.Max(80, v.Width - 236), Math.Max(120, v.Height - 152));
        if (ExpandedSide is PeekSide.Left or PeekSide.Right)
        {
            double width = Math.Clamp(v.Width * 0.29, 120, 200), height = Math.Min(260, v.Height * 0.5);
            var face = new Rect(ExpandedSide == PeekSide.Left ? v.Left + 8 : v.Right - width - 8,
                v.Center.Y - height / 2, width, height);
            body = new Rect(ExpandedSide == PeekSide.Left ? face.Right + 28 : v.Left + 114,
                body.Y, Math.Max(80, v.Width - width - 150), body.Height);
            return (body, face);
        }
        if (PeekFace is not null)
        {
            double height = Math.Clamp(v.Height * 0.23, 140, 190), width = Math.Clamp(v.Width * 0.6, 200, 300);
            bool bottom = ExpandedSide == PeekSide.Below;
            var face = new Rect(v.Center.X - width / 2, bottom ? v.Bottom - 52 - height : v.Top + 52, width, height);
            double top = bottom ? v.Top + 76 : face.Bottom + 34;
            body = new Rect(body.X, top, body.Width, Math.Max(100, (bottom ? face.Top - 34 : v.Bottom - 76) - top));
            return (body, face);
        }
        return (body, default);
    }

    private void FitCubeForInspection(List<FaceData> faces, int w, int h)
    {
        var area = InspectionAreas(w, h).Body;
        if (PeekFace is null && area.Contains(BoundsOf(faces))) return;
        FitFaces(faces, area, false);
    }

    public IReadOnlyDictionary<FaceDir, Rect> FaceButtonBounds(int w, int h, CubeNxN cube)
    {
        if (w < 900 || h < 700) return new Dictionary<FaceDir, Rect>();
        var viewport = InspectionViewport(w, h);
        var body = BoundsOf(BuildFaces(w, h, cube, null));
        var flap = BoundsOf(BuildPeekFaces(w, h, cube));
        const double width = 96, height = 32, gap = 18;
        Rect At(double x, double y) => new(Math.Clamp(x, viewport.Left, viewport.Right - width),
            Math.Clamp(y, viewport.Top, viewport.Bottom - height), width, height);
        var result = new Dictionary<FaceDir, Rect>();
        foreach (var (side, face) in HiddenFaceTargets())
        {
            result[face] = PeekFace == face
                ? side == PeekSide.Below ? At(flap.Center.X - width / 2, flap.Bottom + gap)
                    : At(flap.Center.X - width / 2, flap.Top - height - gap)
                : side switch
                {
                    PeekSide.Left => At(body.Left - width - gap, body.Center.Y - height / 2),
                    PeekSide.Right => At(body.Right + gap, body.Center.Y - height / 2),
                    PeekSide.Above => At(body.Center.X - width / 2, body.Top - height - gap),
                    _ => At(body.Center.X - width / 2, body.Bottom + gap),
                };
        }
        return result;
    }

    internal Rect InspectionBodyBounds(int w, int h, CubeNxN cube) => BoundsOf(BuildFaces(w, h, cube, null));
    internal Rect InspectionFaceBounds(int w, int h, CubeNxN cube) => BoundsOf(BuildPeekFaces(w, h, cube));
    internal IReadOnlyList<(StickerHit Hit, Point Center)> MainStickerCenters(int w, int h, CubeNxN cube) =>
        BuildFaces(w, h, cube, null).Select(f => (new StickerHit(f.Cubie, f.Face),
            new Point(f.Points.Average(p => p.X), f.Points.Average(p => p.Y)))).ToArray();

    private List<FaceData> BuildPeekFaces(int w, int h, CubeNxN cube)
    {
        var faces = new List<FaceData>();
        if (PeekFace is not { } direction) return faces;
        var camera = new Camera();
        bool horizontal = ExpandedSide is PeekSide.Above or PeekSide.Below;
        float sign = ExpandedSide is PeekSide.Left or PeekSide.Above ? -1 : 1;
        float angle = PeekAngle * sign;
        Vector3 Unfold(Vector3 p)
        {
            // A real 45-degree hinge transform in the face's own readable coordinate frame.
            var pivot = horizontal ? new Vector3(0, ExpandedSide == PeekSide.Below ? 1.6f : -1.6f, 0)
                : new Vector3(ExpandedSide == PeekSide.Left ? 1.6f : -1.6f, 0, 0);
            var relative = p - pivot;
            return pivot + (horizontal ? relative.RotateX(angle) : relative.RotateY(angle));
        }
        float cell = 3f / cube.Size;
        for (int row = 0; row < cube.Size; row++)
        for (int col = 0; col < cube.Size; col++)
        {
            float x = -1.5f + (col + 0.5f) * cell, y = 1.5f - (row + 0.5f) * cell;
            var points = new List<Point>();
            float depth = 0;
            foreach (var (dx, dy) in new[] { (-1, 1), (1, 1), (1, -1), (-1, -1) })
            {
                var p = Unfold(new Vector3(x + dx * cell * 0.45f, y + dy * cell * 0.45f, 0));
                var (screen, z) = camera.Project(p, w, h);
                points.Add(new Point(screen.X, screen.Y)); depth += z;
            }
            var cubie = CubeFaceLayout.Sticker(cube, direction, row, col);
            faces.Add(new FaceData { Cubie = cubie, Face = direction, Color = cubie.FaceColors[(int)direction],
                Points = points, Depth = depth / 4 });
        }
        // Keep the auxiliary face separate from both the main cube and the native panels, at every zoom.
        FitFaces(faces, InspectionAreas(w, h).Face, true);
        return faces;
    }

    private void DrawPeekSupport(DrawingContext dc, int w, int h, List<FaceData> cube, List<FaceData> peek)
    {
        if (peek.Count == 0) return;
        var bounds = BoundsOf(peek);
        var body = BoundsOf(cube);
        var guide = new Pen(new SolidColorBrush(Color.FromArgb(150, 88, 168, 195)), 1.3) { DashStyle = DashStyle.Dash };
        bool side = ExpandedSide is PeekSide.Left or PeekSide.Right;
        if (side)
        {
            double from = ExpandedSide == PeekSide.Left ? body.Left : body.Right;
            double to = ExpandedSide == PeekSide.Left ? bounds.Right : bounds.Left;
            dc.DrawLine(guide, new Point(from, body.Center.Y - 30), new Point(to, bounds.Center.Y - 30));
            dc.DrawLine(guide, new Point(from, body.Center.Y + 30), new Point(to, bounds.Center.Y + 30));
        }
        else
        {
            bool down = ExpandedSide == PeekSide.Below;
            double from = down ? body.Bottom : body.Top, to = down ? bounds.Top : bounds.Bottom;
            dc.DrawLine(guide, new Point(body.Center.X - 30, from), new Point(bounds.Center.X - 30, to));
            dc.DrawLine(guide, new Point(body.Center.X + 30, from), new Point(bounds.Center.X + 30, to));
        }
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(210, 12, 22, 36)),
            new Pen(new SolidColorBrush(Color.FromRgb(67, 104, 130)), 1), bounds.Inflate(8), 8, 8);
        var text = new FormattedText($"{FacePeekName(PeekFace!.Value)} · 45°",
            System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, Brushes.LightCyan);
        dc.DrawText(text, new Point(bounds.Center.X - text.Width / 2,
            ExpandedSide == PeekSide.Below ? bounds.Top - 24 : bounds.Bottom + 10));
    }

    public static string FacePeekName(FaceDir face) => face switch
    {
        FaceDir.Front => "앞면 F", FaceDir.Back => "뒷면 B", FaceDir.Left => "왼쪽 면 L",
        FaceDir.Right => "오른쪽 면 R", FaceDir.Up => "윗면 U", _ => "아랫면 D",
    };

    internal IReadOnlyList<(StickerHit Hit, Point Center)> PeekStickerCenters(int w, int h, CubeNxN cube) =>
        BuildPeekFaces(w, h, cube).Select(f => (new StickerHit(f.Cubie, f.Face),
            new Point(f.Points.Average(p => p.X), f.Points.Average(p => p.Y)))).ToArray();
}
