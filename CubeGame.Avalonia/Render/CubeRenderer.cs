using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Render;

public partial class CubeRenderer
{
    public readonly record struct StickerHit(Cubie Cubie, FaceDir Face);
    private readonly Camera _cam = new();
    public const float MinZoom = 0.4f;
    public const float MaxZoom = 2.5f;
    public float Zoom => _cam.Zoom;
    public CubeNotationFrame NotationFrame { get; set; } = CubeNotationFrame.Identity;
    // Match the reference image: a dominant front face with the top and right faces visible.
    private static Vector3 DefaultView(Vector3 axis) => axis.RotateX(-0.60f).RotateY(0.47f).RotateZ(-0.19f);
    private Vector3 _viewX = DefaultView(Vector3.UnitX);
    private Vector3 _viewY = DefaultView(Vector3.UnitY);
    private Vector3 _viewZ = DefaultView(Vector3.UnitZ);

    private struct FaceData
    {
        public List<global::Avalonia.Point> Points;
        public Color Color;
        public float Depth;
        public Cubie Cubie;
        public FaceDir Face;
    }

    public void Rotate(float dx, float dy)
    {
        if (dx != 0 || dy != 0) CompleteViewTransition();
        if (dx != 0 || dy != 0) ClosePeek();
        _viewX = _viewX.RotateX(dx).RotateY(dy);
        _viewY = _viewY.RotateX(dx).RotateY(dy);
        _viewZ = _viewZ.RotateX(dx).RotateY(dy);
    }

    /// <summary>화면을 바라보는 축으로 큐브를 돌립니다. 양수는 화면에서 시계 방향입니다(화면 y는 아래로 증가).</summary>
    public void RotateScreen(float clockwise)
    {
        if (clockwise == 0) return;
        CompleteViewTransition();
        ClosePeek();
        _viewX = _viewX.RotateZ(-clockwise);
        _viewY = _viewY.RotateZ(-clockwise);
        _viewZ = _viewZ.RotateZ(-clockwise);
    }

    public void ResetView()
    {
        _cam.Zoom = 1f;
        ResetViewAngle();
    }

    public void ResetViewAngle()
    {
        _transitionTo = null;
        _viewX = DefaultView(Vector3.UnitX);
        _viewY = DefaultView(Vector3.UnitY);
        _viewZ = DefaultView(Vector3.UnitZ);
    }

    public ViewState CaptureView()
    {
        // 애니메이션 중에도 저장·복사는 목적지 각도를 씁니다.
        var (vx, vy, vz) = _transitionTo ?? (_viewX, _viewY, _viewZ);
        return new ViewState
        {
            ProjectionVersion = 1,
            Zoom = Zoom,
            Xx = vx.X, Xy = vx.Y, Xz = vx.Z,
            Yx = vy.X, Yy = vy.Y, Yz = vy.Z,
            Zx = vz.X, Zy = vz.Y, Zz = vz.Z
        };
    }

    public void RestoreView(ViewState? state)
    {
        _transitionTo = null;
        if (state is null)
        {
            ResetView();
            return;
        }

        if (state.ProjectionVersion != 1)
        {
            ResetView();
            _cam.Zoom = float.IsFinite(state.Zoom) && state.Zoom > 0 ? Math.Clamp(state.Zoom, MinZoom, MaxZoom) : 1f;
            return;
        }

        _viewX = new Vector3(state.Xx, state.Xy, state.Xz);
        _viewY = new Vector3(state.Yx, state.Yy, state.Yz);
        _viewZ = new Vector3(state.Zx, state.Zy, state.Zz);
        _cam.Zoom = float.IsFinite(state.Zoom) && state.Zoom > 0 ? Math.Clamp(state.Zoom, MinZoom, MaxZoom) : 1f;
    }

    public bool ZoomByWheel(double delta)
    {
        if (!double.IsFinite(delta) || delta == 0) return false;
        float next = (float)Math.Clamp(Zoom * Math.Pow(1.12, Math.Clamp(delta, -20, 20)), MinZoom, MaxZoom);
        if (next == Zoom) return false;
        _cam.Zoom = next;
        return true;
    }

    public void Render(DrawingContext dc, int w, int h, CubeNxN cube, LayerTurnAnimation? turn = null, StickerHit? selected = null)
    {
        var outline = new Pen(new SolidColorBrush(Color.FromRgb(220, 220, 220)), 1.2);
        var selection = new Pen(Brushes.Yellow, 3);
        var scene = BuildInspectionScene(w, h, cube, turn);
        if (PeekFace is not null) DrawPeekSupport(dc, w, h, scene);
        foreach (var face in scene.PaintOrder)
        {
            var geo = CreateRoundedPolygon(face.Points);
            var fill = new SolidColorBrush(Color.FromArgb(245, face.Color.R, face.Color.G, face.Color.B));
            bool isSelected = selected is { } hit && ReferenceEquals(hit.Cubie, face.Cubie) && hit.Face == face.Face;
            dc.DrawGeometry(fill, isSelected ? selection : outline, geo);
        }
    }

    public StickerHit? HitTestSticker(Point point, int w, int h, CubeNxN cube)
    {
        if (w <= 0 || h <= 0 || !new Rect(0, 0, w, h).Contains(point)) return null;
        var faces = BuildInspectionScene(w, h, cube, null).PaintOrder;
        // Reverse painter order picks the visible sticker, never an obscured face behind it.
        for (int i = faces.Count - 1; i >= 0; i--)
            if (CreateRoundedPolygon(faces[i].Points).FillContains(point))
                return new StickerHit(faces[i].Cubie, faces[i].Face);
        return null;
    }

    private List<FaceData> BuildMainFaces(int w, int h, CubeNxN cube, LayerTurnAnimation? turn,
        Func<Vector3, Vector3>? inspectionView = null)
    {
        _cam.Position = new Vector3(0, 0, -6);
        _cam.Target = Vector3.Zero;
        _cam.CenterX = GetCubeCenterX(w);
        _cam.CenterY = GetCubeCenterY(h);

        List<FaceData> allFaces = new();
        foreach (var cubie in cube.AllCubies)
            RenderCubie(cubie, allFaces, w, h, turn, cube.Size, cube.LayerStep, inspectionView ?? RotateView);

        allFaces.Sort((a, b) => b.Depth.CompareTo(a.Depth));

        return allFaces;
    }

    private void RenderCubie(Cubie cubie, List<FaceData> faces, int w, int h, LayerTurnAnimation? turn, int size, int layerStep,
        Func<Vector3, Vector3> view)
    {
        float s = 0.45f * 3 / size;
        bool isTurning = turn?.Includes(cubie) == true;
        var pos = view(ApplyLayerTurn(cubie.WorldPos * (3f / (size * layerStep)), turn, isTurning));

        var verts = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            float x = (i & 1) == 0 ? -s : s;
            float y = (i & 2) == 0 ? -s : s;
            float z = (i & 4) == 0 ? -s : s;
            var v = view(ApplyLayerTurn(new Vector3(x, y, z), turn, isTurning));
            verts[i] = pos + v;
        }

        var dirs = new[] {
            new { Dir = FaceDir.Right, Indices = new[] { 1, 3, 7, 5 } },
            new { Dir = FaceDir.Left, Indices = new[] { 4, 6, 2, 0 } },
            new { Dir = FaceDir.Up, Indices = new[] { 2, 3, 7, 6 } },
            new { Dir = FaceDir.Down, Indices = new[] { 4, 5, 1, 0 } },
            new { Dir = FaceDir.Front, Indices = new[] { 0, 1, 3, 2 } },
            new { Dir = FaceDir.Back, Indices = new[] { 5, 4, 6, 7 } },
        };

        foreach (var d in dirs)
        {
            var normal = view(ApplyLayerTurn(GetFaceNormal(d.Dir), turn, isTurning));
            if (normal.Z >= -0.02f) continue;

            var color = cubie.FaceColors[(int)d.Dir];
            if (color.A == 0) continue;

            var pts = new List<global::Avalonia.Point>();
            float avgZ = 0;
            for (int i = 0; i < 4; i++)
            {
                var v = verts[d.Indices[i]];
                var (sp, depth) = _cam.Project(v, w, h);
                pts.Add(new global::Avalonia.Point(sp.X, sp.Y));
                avgZ += depth;
            }
            avgZ /= 4;

            faces.Add(new FaceData { Points = Inset(pts, 0.88), Color = color, Depth = avgZ, Cubie = cubie, Face = d.Dir });
        }
    }

    public string GetFrontFaceName()
    {
        FaceDir front = FaceDir.Front;
        float minZ = float.MaxValue;

        foreach (var dir in Enum.GetValues<FaceDir>())
        {
            var normal = RotateView(GetFaceNormal(dir));
            if (normal.Z < minZ)
            {
                minZ = normal.Z;
                front = dir;
            }
        }

        return GetFaceName(NotationFrame.ToDisplay(front));
    }

    public (LayerAxis Axis, int Layer) ResolveViewLayer(LayerAxis viewGroup, int visualLayer)
    {
        var (axis, sign) = viewGroup == LayerAxis.X
            ? GetBestScreenAxis(horizontal: true)
            : GetBestScreenAxis(horizontal: false);

        return (axis, visualLayer * sign);
    }

    public static float GetCubeCenterX(int w) => w / 2f + 10; // Between the left controls (320px) and right panel (300px).
    public static float GetCubeCenterY(int h) => h / 2f + 18;

    private Vector3 RotateView(Vector3 vector)
    {
        return _viewX * vector.X + _viewY * vector.Y + _viewZ * vector.Z;
    }

    private (LayerAxis Axis, int Sign) GetBestScreenAxis(bool horizontal)
    {
        var candidates = new[]
        {
            (Axis: LayerAxis.X, View: RotateView(Vector3.UnitX)),
            (Axis: LayerAxis.Y, View: RotateView(Vector3.UnitY)),
            (Axis: LayerAxis.Z, View: RotateView(Vector3.UnitZ))
        };

        var best = candidates[0];
        var bestScore = horizontal ? Math.Abs(best.View.X) : Math.Abs(best.View.Y);

        for (int i = 1; i < candidates.Length; i++)
        {
            var score = horizontal ? Math.Abs(candidates[i].View.X) : Math.Abs(candidates[i].View.Y);
            if (score > bestScore)
            {
                best = candidates[i];
                bestScore = score;
            }
        }

        if (horizontal)
            return (best.Axis, best.View.X >= 0 ? 1 : -1);

        return (best.Axis, best.View.Y >= 0 ? 1 : -1);
    }

    private static Vector3 ApplyLayerTurn(Vector3 vector, LayerTurnAnimation? turn, bool isTurning)
    {
        if (!isTurning || turn is null) return vector;

        return turn.Axis switch
        {
            LayerAxis.X => vector.RotateX(turn.Angle),
            LayerAxis.Y => vector.RotateY(turn.Angle),
            LayerAxis.Z => vector.RotateZ(turn.Angle),
            _ => vector
        };
    }

    private static Vector3 GetFaceNormal(FaceDir dir) => dir switch
    {
        FaceDir.Right => Vector3.UnitX,
        FaceDir.Left => -Vector3.UnitX,
        FaceDir.Up => Vector3.UnitY,
        FaceDir.Down => -Vector3.UnitY,
        FaceDir.Front => -Vector3.UnitZ,
        FaceDir.Back => Vector3.UnitZ,
        _ => -Vector3.UnitZ
    };

    private static string GetFaceName(FaceDir dir) => dir switch
    {
        FaceDir.Right => "Right",
        FaceDir.Left => "Left",
        FaceDir.Up => "Top",
        FaceDir.Down => "Bottom",
        FaceDir.Front => "Front",
        FaceDir.Back => "Back",
        _ => "Front"
    };

    private static StreamGeometry CreatePolygon(List<global::Avalonia.Point> pts)
    {
        var geo = new StreamGeometry();
        using var ctx = geo.Open();
        ctx.BeginFigure(pts[0], true);
        for (int i = 1; i < pts.Count; i++)
            ctx.LineTo(pts[i]);
        ctx.EndFigure(true);
        return geo;
    }

    private static StreamGeometry CreateRoundedPolygon(List<global::Avalonia.Point> pts)
    {
        var geo = new StreamGeometry();
        if (pts.Count < 3) return geo;

        var entries = new global::Avalonia.Point[pts.Count];
        var exits = new global::Avalonia.Point[pts.Count];

        for (int i = 0; i < pts.Count; i++)
        {
            var prev = pts[(i + pts.Count - 1) % pts.Count];
            var current = pts[i];
            var next = pts[(i + 1) % pts.Count];
            var prevLength = Distance(current, prev);
            var nextLength = Distance(current, next);
            var radius = Math.Min(prevLength, nextLength) * 0.10;

            entries[i] = MoveToward(current, prev, radius);
            exits[i] = MoveToward(current, next, radius);
        }

        using var ctx = geo.Open();
        ctx.BeginFigure(exits[0], true);

        for (int i = 1; i < pts.Count; i++)
        {
            ctx.LineTo(entries[i]);
            ctx.QuadraticBezierTo(pts[i], exits[i]);
        }

        ctx.LineTo(entries[0]);
        ctx.QuadraticBezierTo(pts[0], exits[0]);
        ctx.EndFigure(true);
        return geo;
    }

    private static List<global::Avalonia.Point> Inset(List<global::Avalonia.Point> pts, double scale)
    {
        double cx = 0;
        double cy = 0;
        foreach (var pt in pts)
        {
            cx += pt.X;
            cy += pt.Y;
        }

        cx /= pts.Count;
        cy /= pts.Count;

        var inset = new List<global::Avalonia.Point>(pts.Count);
        foreach (var pt in pts)
            inset.Add(new global::Avalonia.Point(cx + (pt.X - cx) * scale, cy + (pt.Y - cy) * scale));

        return inset;
    }

    private static double Distance(global::Avalonia.Point a, global::Avalonia.Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static global::Avalonia.Point MoveToward(global::Avalonia.Point from, global::Avalonia.Point to, double distance)
    {
        var length = Distance(from, to);
        if (length <= 0.001) return from;

        var t = Math.Min(1.0, distance / length);
        return new global::Avalonia.Point(
            from.X + (to.X - from.X) * t,
            from.Y + (to.Y - from.Y) * t);
    }
}
