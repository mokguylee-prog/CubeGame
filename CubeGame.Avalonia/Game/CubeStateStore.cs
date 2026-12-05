using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Media;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Game;

public static class CubeStateStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string SavePath(int size, string? directory)
    {
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CubeGame");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, size == 3 ? "cube-state.json" : $"cube-state-{size}.json");
    }

    public static void Save(CubeNxN cube, CubeRenderer renderer, string? directory = null)
    {
        var data = new CubeSaveData
        {
            Size = cube.Size,
            View = renderer.CaptureView(),
            Cubies = cube.AllCubies.Select(CubieSaveData.FromCubie).ToList()
        };

        File.WriteAllText(SavePath(cube.Size, directory), JsonSerializer.Serialize(data, Options));
    }

    public static bool Load(CubeNxN cube, CubeRenderer renderer, string? directory = null)
    {
        if (!File.Exists(SavePath(cube.Size, directory))) return false;

        try
        {
            var json = File.ReadAllText(SavePath(cube.Size, directory));
            var data = JsonSerializer.Deserialize<CubeSaveData>(json, Options);
            if (data?.Cubies is null || data.Size != cube.Size || data.Cubies.Count != cube.Size * cube.Size * cube.Size) return false;

            cube.Restore(data.Cubies.Select(c => c.ToCubie()));
            renderer.RestoreView(data.View);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class CubeSaveData
    {
        public int Version { get; set; } = 2;
        public int Size { get; set; } = 3;
        public ViewState? View { get; set; }
        public List<CubieSaveData> Cubies { get; set; } = [];
    }

    private sealed class CubieSaveData
    {
        public int GX { get; set; }
        public int GY { get; set; }
        public int GZ { get; set; }
        public uint[] FaceColors { get; set; } = [];

        public static CubieSaveData FromCubie(Cubie cubie)
        {
            return new CubieSaveData
            {
                GX = cubie.GX,
                GY = cubie.GY,
                GZ = cubie.GZ,
                FaceColors = cubie.FaceColors.Select(c => c.ToUInt32()).ToArray()
            };
        }

        public Cubie ToCubie()
        {
            var cubie = new Cubie(GX, GY, GZ);
            if (FaceColors.Length == cubie.FaceColors.Length)
            {
                for (int i = 0; i < FaceColors.Length; i++)
                    cubie.FaceColors[i] = Color.FromUInt32(FaceColors[i]);
            }

            return cubie;
        }
    }
}
