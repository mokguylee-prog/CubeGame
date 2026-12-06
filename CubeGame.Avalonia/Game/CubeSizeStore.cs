using System;
using System.IO;

namespace CubeGame.Avalonia.Game;

/// <summary>Last selected size, shared by startup and reset.</summary>
internal static class CubeSizeStore
{
    private static string SettingsPath(string? directory)
        => Path.Combine(CubeStateStore.StateDirectory(directory), "last-size");

    public static int Load(string? directory, int fallback = 3)
    {
        try
        {
            string path = SettingsPath(directory);
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path), out int size) && size is 3 or 4 or 5)
                return size;
            if (!File.Exists(path))
            {
                // Older desktop builds saved each cube size without a selected-size preference.
                DateTime latest = DateTime.MinValue;
                int restored = fallback;
                foreach (int candidate in new[] { 3, 4, 5 })
                {
                    string saved = Path.Combine(CubeStateStore.StateDirectory(directory),
                        candidate == 3 ? "cube-state.json" : $"cube-state-{candidate}.json");
                    try
                    {
                        if (File.Exists(saved) && CubeStateStore.ReadSize(File.ReadAllText(saved)) == candidate &&
                            File.GetLastWriteTimeUtc(saved) > latest)
                        { latest = File.GetLastWriteTimeUtc(saved); restored = candidate; }
                    }
                    catch { /* Ignore an unreadable legacy save and try the remaining sizes. */ }
                }
                if (restored is 3 or 4 or 5) return restored;
            }
        }
        catch { /* A missing or unavailable preference must not prevent opening or resetting the cube. */ }
        return fallback is 3 or 4 or 5 ? fallback : 3;
    }

    public static void Save(int size, string? directory)
    {
        if (size is not (3 or 4 or 5)) throw new ArgumentOutOfRangeException(nameof(size));
        File.WriteAllText(SettingsPath(directory), size.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
