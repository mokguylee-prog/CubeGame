using System.IO;

namespace CubeGame.Avalonia;

public static class AppVersion
{
    public static string Display { get; } = ReadVersion();

    private static string ReadVersion()
    {
        using var stream = typeof(AppVersion).Assembly.GetManifestResourceStream("CubeGame.BuildVersion")
            ?? throw new InvalidDataException("빌드 버전 정보가 없습니다.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Trim();
    }
}
