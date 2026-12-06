using System;
using System.IO;
using System.Text.Json;

namespace CubeGame.Avalonia.Game;

/// <summary>스텝 패널 위치와 재생 속도처럼 큐브 상태와 무관한 화면 설정을 저장합니다.</summary>
public static class UiSettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public sealed class UiSettings
    {
        public double? StepPanelX { get; set; }
        public double? StepPanelY { get; set; }
        public double PlaybackSpeed { get; set; } = 1;
        /// <summary>최대화·전체 화면을 풀었을 때 돌아갈 보통 창의 클라이언트 크기(DIP)와 위치(픽셀)입니다.</summary>
        public double? WindowWidth { get; set; }
        public double? WindowHeight { get; set; }
        public int? WindowX { get; set; }
        public int? WindowY { get; set; }
        /// <summary>마지막 창 상태: Normal, Maximized, FullScreen. 최소화는 Normal로 저장합니다.</summary>
        public string? WindowState { get; set; }
    }

    private static string SettingsPath(string? directory)
        => Path.Combine(CubeStateStore.StateDirectory(directory), "ui-settings.json");

    public static UiSettings Load(string? directory)
    {
        try
        {
            string path = SettingsPath(directory);
            if (!File.Exists(path)) return new UiSettings();
            var settings = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(path), Options) ?? new UiSettings();
            if (!double.IsFinite(settings.PlaybackSpeed) || settings.PlaybackSpeed <= 0) settings.PlaybackSpeed = 1;
            if (settings.StepPanelX is { } x && !double.IsFinite(x)) settings.StepPanelX = null;
            if (settings.StepPanelY is { } y && !double.IsFinite(y)) settings.StepPanelY = null;
            if (settings.WindowWidth is { } ww && (!double.IsFinite(ww) || ww <= 0)) settings.WindowWidth = null;
            if (settings.WindowHeight is { } wh && (!double.IsFinite(wh) || wh <= 0)) settings.WindowHeight = null;
            return settings;
        }
        catch { return new UiSettings(); }
    }

    public static void Save(UiSettings settings, string? directory)
    {
        try { File.WriteAllText(SettingsPath(directory), JsonSerializer.Serialize(settings, Options)); }
        catch { /* 화면 설정 저장 실패는 큐브 조작에 영향을 주지 않습니다. */ }
    }
}
