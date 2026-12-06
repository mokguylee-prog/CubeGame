using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia.Media;
using CubeGame.Avalonia.AI;
using CubeGame.Avalonia.Render;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.Game;

public static class CubeStateStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>JSON 저장/불러오기 버튼이 쓰는 고정 파일 이름(자동 저장 파일과 같은 폴더).</summary>
    public const string SavedJsonFileName = "cube-saved.json";

    public static string StateDirectory(string? directory)
    {
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CubeGame");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string SavePath(int size, string? directory)
        => Path.Combine(StateDirectory(directory), size == 3 ? "cube-state.json" : $"cube-state-{size}.json");

    public static void Save(CubeNxN cube, CubeRenderer renderer, string? directory = null, CubeColorInput? colorInput = null,
        CubeNotationReference? notationReference = null)
        => File.WriteAllText(SavePath(cube.Size, directory), Serialize(cube, renderer, colorInput, notationReference));

    /// <summary>
    /// 큐브 상태를 JSON으로 만듭니다. 사람이 읽는 StateCode(U·D·L·R·B·F 면 코드)와
    /// 정확한 복원을 위한 조각 배치·보기·입력 조건을 함께 담습니다.
    /// </summary>
    public static string Serialize(CubeNxN cube, CubeRenderer renderer, CubeColorInput? colorInput = null,
        CubeNotationReference? notationReference = null)
    {
        Dictionary<string, string>? stateCode = null;
        try
        {
            stateCode = CubeStateCodec.CaptureFaces(cube).ToDictionary(pair => pair.Key, pair => string.Join('|',
                Enumerable.Range(0, cube.Size).Select(row => pair.Value.Substring(row * cube.Size, cube.Size))));
        }
        catch (InvalidOperationException) { } // 빈 스티커가 있는 비정상 상태도 조각 배치는 저장합니다.
        var data = new CubeSaveData
        {
            Size = cube.Size,
            ReferenceVersion = 1,
            SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            StateCode = stateCode,
            View = renderer.CaptureView(),
            GreenNotationFrame = notationReference?.Capture(),
            ReferenceNotationFrame = notationReference?.CaptureReference(),
            ViewPreset = notationReference?.ViewPreset,
            Cubies = cube.AllCubies.Select(CubieSaveData.FromCubie).ToList(),
            ConfirmedStickers = colorInput?.Confirmed.Select(s => new StickerSaveData
                { X = s.X, Y = s.Y, Z = s.Z, Face = s.Face, Color = s.Color.ToUInt32() }).ToList() ?? []
        };
        return JsonSerializer.Serialize(data, Options);
    }

    /// <summary>JSON 파일의 큐브 크기(3·4·5)를 읽습니다. 형식이 올바르지 않으면 설명과 함께 예외를 냅니다.</summary>
    public static int ReadSize(string json)
    {
        CubeSaveData? data;
        try { data = JsonSerializer.Deserialize<CubeSaveData>(json, Options); }
        catch (JsonException error) { throw new ArgumentException($"JSON 형식이 올바르지 않습니다: {error.Message}"); }
        if (data is null) throw new ArgumentException("빈 JSON 파일입니다.");
        if (data.Size is not (3 or 4 or 5)) throw new ArgumentException("큐브 크기(Size)는 3, 4, 5 중 하나여야 합니다.");
        return data.Size;
    }

    /// <summary>
    /// 내보낸 JSON을 현재 큐브에 적용합니다. 조각 배치(Cubies)가 있으면 그대로 복원하고,
    /// 면 코드(StateCode)만 있으면 여섯 면 색으로 큐브를 만듭니다. 실패하면 큐브를 바꾸지 않습니다.
    /// </summary>
    /// <returns>파일에 보기(View) 정보가 있어 카메라를 복원했으면 true.</returns>
    public static bool Import(string json, CubeNxN cube, CubeRenderer renderer, CubeColorInput? colorInput = null,
        CubeNotationReference? notationReference = null)
    {
        if (ReadSize(json) != cube.Size) throw new ArgumentException("파일의 큐브 크기가 현재 큐브와 다릅니다.");
        var data = JsonSerializer.Deserialize<CubeSaveData>(json, Options)!;
        CubeNxN source;
        if (data.Cubies is { Count: > 0 })
        {
            if (data.Cubies.Count != cube.Size * cube.Size * cube.Size)
                throw new ArgumentException($"조각 수가 {cube.Size}×{cube.Size}×{cube.Size} 큐브와 맞지 않습니다.");
            source = new CubeNxN(cube.Size);
            source.Restore(data.Cubies.Select(c => c.ToCubie()));
        }
        else if (data.StateCode is { Count: > 0 })
            source = CubeStateCodec.DecodeFaces(data.StateCode, cube.Size);
        else throw new ArgumentException("Cubies 또는 StateCode 항목이 없습니다.");
        // 색 코드로 다시 읽어 빈 스티커·잘못된 색을 거부하고, 면 코드가 함께 있으면 서로 일치하는지 확인합니다.
        string fingerprint;
        try { fingerprint = CubeStateCodec.Fingerprint(source); }
        catch (InvalidOperationException error) { throw new ArgumentException(error.Message); }
        if (data.Cubies is { Count: > 0 } && data.StateCode is { Count: > 0 } &&
            CubeStateCodec.Fingerprint(CubeStateCodec.DecodeFaces(data.StateCode, cube.Size)) != fingerprint)
            throw new ArgumentException("StateCode와 Cubies가 서로 다른 배치입니다. 한쪽만 남기고 다시 불러오세요.");

        // 내보낸 파일과 직접 작성한 면 코드는 현재 기준이므로 예전 저장 파일의 방향 보정을 적용하지 않습니다.
        data.ReferenceVersion = Math.Max(1, data.ReferenceVersion);
        cube.Restore(source.AllCubies);
        if (data.View is not null) renderer.RestoreView(data.View);
        Apply(data, cube, renderer, colorInput, notationReference);
        return data.View is not null;
    }

    public static bool Load(CubeNxN cube, CubeRenderer renderer, string? directory = null, CubeColorInput? colorInput = null,
        CubeNotationReference? notationReference = null)
    {
        colorInput?.Clear();
        if (!File.Exists(SavePath(cube.Size, directory))) return false;

        try
        {
            var json = File.ReadAllText(SavePath(cube.Size, directory));
            var data = JsonSerializer.Deserialize<CubeSaveData>(json, Options);
            if (data?.Cubies is null || data.Size != cube.Size || data.Cubies.Count != cube.Size * cube.Size * cube.Size) return false;

            cube.Restore(data.Cubies.Select(c => c.ToCubie()));
            renderer.RestoreView(data.View);
            Apply(data, cube, renderer, colorInput, notationReference);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void Apply(CubeSaveData data, CubeNxN cube, CubeRenderer renderer, CubeColorInput? colorInput,
        CubeNotationReference? notationReference)
    {
        colorInput?.Clear();
        if (notationReference is not null)
        {
            try { notationReference.Restore(data.GreenNotationFrame, data.ViewPreset, data.ReferenceNotationFrame); }
            catch (ArgumentException) { notationReference.Restore(null); }
        }
        if (colorInput is not null)
        {
            try { colorInput.Restore(cube, data.ConfirmedStickers.Select(s =>
                new CubeColorInput.Sticker(s.X, s.Y, s.Z, s.Face, Color.FromUInt32(s.Color)))); }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            { colorInput.Clear(); } // Keep the cube if an old/corrupt input annotation cannot be restored.
        }
        if (data.ReferenceVersion == 0 && CubeColorScheme.AlignLegacyReference(cube,
            (axis, layer, clockwise) => colorInput?.RotateLayer(axis, layer, clockwise)))
            renderer.ResetViewAngle();
    }

    private sealed class CubeSaveData
    {
        public int Version { get; set; } = 3;
        // Missing in previous saves with yellow U/red F/green R.
        public int ReferenceVersion { get; set; }
        public int Size { get; set; } = 3;
        public string? SavedAt { get; set; }
        // 사람이 읽고 고칠 수 있는 면 코드: 각 면을 정면에서 보며 왼쪽 위부터, |는 행 구분.
        public Dictionary<string, string>? StateCode { get; set; }
        public ViewState? View { get; set; }
        public int[]? GreenNotationFrame { get; set; }
        // 시점 초기화 기준(흰색 U·주황 F·녹색 R)이 고정 모델 축과 다를 때만 저장합니다.
        public int[]? ReferenceNotationFrame { get; set; }
        public CubeViewPreset? ViewPreset { get; set; }
        public List<CubieSaveData> Cubies { get; set; } = [];
        public List<StickerSaveData> ConfirmedStickers { get; set; } = [];
    }

    private sealed class StickerSaveData
    {
        public int X { get; set; }
        public int Y { get; set; }
        public int Z { get; set; }
        public FaceDir Face { get; set; }
        public uint Color { get; set; }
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
