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
