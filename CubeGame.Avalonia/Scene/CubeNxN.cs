using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;

namespace CubeGame.Avalonia.Scene;

/// <summary>3/4/5-layer cube. Even sizes use doubled integer grid coordinates.</summary>
public class CubeNxN
{
    private readonly Cubie[,,] _cubies;
    public int Size { get; }
    public int LayerStep => Size % 2 == 0 ? 2 : 1;
    public int Radius => Size % 2 == 0 ? Size - 1 : Size / 2;
    public IReadOnlyList<int> Layers { get; }
    public Cubie this[int x, int y, int z] => _cubies[Index(x), Index(y), Index(z)];

    public CubeNxN(int size = 3)
    {
        if (size is not (3 or 4 or 5)) throw new ArgumentOutOfRangeException(nameof(size));
        Size = size;
        Layers = Enumerable.Range(0, size).Select(i => -Radius + i * LayerStep).ToArray();
        _cubies = new Cubie[size, size, size];
        Reset();
    }

    public bool IsLayer(int coordinate) => coordinate >= -Radius && coordinate <= Radius &&
        (coordinate + Radius) % LayerStep == 0;

    private int Index(int coordinate) => IsLayer(coordinate)
        ? (coordinate + Radius) / LayerStep : throw new ArgumentOutOfRangeException(nameof(coordinate));

    public IEnumerable<Cubie> AllCubies
    {
        get
        {
            for (int x = 0; x < Size; x++)
            for (int y = 0; y < Size; y++)
            for (int z = 0; z < Size; z++) yield return _cubies[x, y, z];
        }
    }

    public void Reset()
    {
        foreach (int x in Layers)
        foreach (int y in Layers)
        foreach (int z in Layers)
        {
            var c = new Cubie(x, y, z);
            if (x == Radius) c.SetFace(FaceDir.Right, Color.FromRgb(200, 50, 50));
            if (x == -Radius) c.SetFace(FaceDir.Left, Color.FromRgb(255, 150, 0));
            if (y == Radius) c.SetFace(FaceDir.Up, Colors.White);
            if (y == -Radius) c.SetFace(FaceDir.Down, Color.FromRgb(255, 230, 0));
            if (z == -Radius) c.SetFace(FaceDir.Front, Color.FromRgb(50, 200, 50));
            if (z == Radius) c.SetFace(FaceDir.Back, Color.FromRgb(50, 100, 255));
            _cubies[Index(x), Index(y), Index(z)] = c;
        }
    }

    public void Restore(IEnumerable<Cubie> cubies)
    {
        var list = cubies.ToList();
        if (list.Count != Size * Size * Size ||
            list.Any(c => !IsLayer(c.GX) || !IsLayer(c.GY) || !IsLayer(c.GZ)) ||
            list.Select(c => (c.GX, c.GY, c.GZ)).Distinct().Count() != list.Count)
            throw new ArgumentException("저장된 큐브의 크기 또는 조각 좌표가 올바르지 않습니다.");
        foreach (var c in list) _cubies[Index(c.GX), Index(c.GY), Index(c.GZ)] = c;
    }

    public void RotateLayer(LayerAxis axis, int layer, bool clockwise)
    {
        if (!IsLayer(layer)) throw new ArgumentOutOfRangeException(nameof(layer));
        var selected = AllCubies.Where(c => axis switch
        {
            LayerAxis.X => c.GX == layer,
            LayerAxis.Y => c.GY == layer,
            _ => c.GZ == layer,
        }).ToArray();
        foreach (var c in selected)
        {
            (int x, int y, int z) = (c.GX, c.GY, c.GZ);
            (c.GX, c.GY, c.GZ) = axis switch
            {
                LayerAxis.X => clockwise ? (x, -z, y) : (x, z, -y),
                LayerAxis.Y => clockwise ? (z, y, -x) : (-z, y, x),
                _ => clockwise ? (-y, x, z) : (y, -x, z),
            };
            c.RotateStickers(axis, clockwise);
        }
        foreach (var c in selected) _cubies[Index(c.GX), Index(c.GY), Index(c.GZ)] = c;
    }
}
