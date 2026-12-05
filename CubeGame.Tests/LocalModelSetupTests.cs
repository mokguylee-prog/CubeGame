using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using CubeGame.Avalonia.AI;

namespace CubeGame.Tests;

/// <summary>모델 확인·다운로드를 임시 폴더와 file:// 주소로 시험합니다. 네트워크와 실제 모델이 필요 없습니다.</summary>
public sealed class LocalModelSetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cubegame-setup-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _model = Enumerable.Range(0, 700_000).Select(i => (byte)(i * 31)).ToArray();

    public LocalModelSetupTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "ai"));
        File.Copy(Path.Combine(FindRoot(), "ai", "prepare_model.py"), Path.Combine(_root, "ai", "prepare_model.py"));
        string source = Path.Combine(_root, "published.bin");
        File.WriteAllBytes(source, _model);
        WriteManifest(new Uri(source).AbsoluteUri, Hash(_model), _model.Length);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Missing_python_environment_is_reported_before_the_model()
    {
        Assert.Equal(LocalModelState.EnvironmentMissing, new LocalModelSetup(_root).Check());
    }

    [Fact]
    public void Missing_wrong_and_valid_checkpoints_are_distinguished()
    {
        if (!LinkPython()) return;
        var setup = new LocalModelSetup(_root);
        Assert.Equal(LocalModelState.ModelMissing, setup.Check());
        Assert.False(setup.IsReady);

        Directory.CreateDirectory(Path.Combine(_root, ".ai-models"));
        string model = Path.Combine(_root, ".ai-models", "small.zip");
        byte[] wrong = (byte[])_model.Clone();
        wrong[^1] ^= 0xFF;
        File.WriteAllBytes(model, wrong);
        Assert.Equal(LocalModelState.ModelCorrupt, setup.Check());

        File.WriteAllBytes(model, _model);
        Assert.Equal(LocalModelState.Ready, setup.Check());
        Assert.True(setup.IsReady);
        Assert.Equal(_model.Length, setup.ModelBytes);
    }

    [Fact]
    public async Task Download_reports_progress_and_ends_ready_with_a_verified_file()
    {
        if (!LinkPython()) return;
        var setup = new LocalModelSetup(_root);
        var seen = new List<double>();
        Task install = setup.InstallAsync();
        while (!install.IsCompleted)
        {
            if (setup.Progress is { } value) seen.Add(value);
            await Task.Delay(5);
        }
        await install;
        Assert.Equal(LocalModelState.Ready, setup.State);
        Assert.Equal(_model, File.ReadAllBytes(Path.Combine(_root, ".ai-models", "small.zip")));
        Assert.False(File.Exists(Path.Combine(_root, ".ai-models", "small.download")));
        Assert.All(seen, value => Assert.InRange(value, 0, 1));
    }

    [Fact]
    public async Task Checksum_mismatch_fails_without_leaving_a_model_file()
    {
        if (!LinkPython()) return;
        WriteManifest(new Uri(Path.Combine(_root, "published.bin")).AbsoluteUri, new string('0', 64), _model.Length);
        var setup = new LocalModelSetup(_root);
        await setup.InstallAsync();
        Assert.Equal(LocalModelState.Failed, setup.State);
        Assert.Contains("checksum", setup.Message);
        Assert.False(File.Exists(Path.Combine(_root, ".ai-models", "small.zip")));

        await setup.InstallAsync(); // 다시 시도해도 같은 이유로 실패하며 예외를 밖으로 던지지 않음
        Assert.Equal(LocalModelState.Failed, setup.State);
    }

    private void WriteManifest(string url, string sha256, long bytes)
    {
        File.WriteAllText(Path.Combine(_root, "ai", "model-manifest.json"), JsonSerializer.Serialize(new
        {
            name = "Test model", model_id = "small", filename = "small.zip",
            url, sha256, bytes, package_version = "0", source = "test", license = "MIT",
        }));
    }

    /// <summary>.ai-venv/bin/python 자리에 실제 Python 3.11+를 연결합니다. 없으면 false.</summary>
    private bool LinkPython()
    {
        string? python = new[] { Path.Combine(FindRoot(), ".ai-venv", "bin", "python") }
            .Concat(new[] { "/opt/homebrew/bin/python3", "/usr/local/bin/python3", "/usr/bin/python3" })
            .FirstOrDefault(path => File.Exists(path) && SupportsFileDigest(path));
        if (python is null) return false;
        string bin = Path.Combine(_root, ".ai-venv", "bin");
        Directory.CreateDirectory(bin);
        File.CreateSymbolicLink(Path.Combine(bin, "python"), python);
        return true;
    }

    private static bool SupportsFileDigest(string python)
    {
        using var process = Process.Start(new ProcessStartInfo(python, "-c \"import hashlib; hashlib.file_digest\"")
        { RedirectStandardError = true, UseShellExecute = false })!;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ai", "prepare_model.py"))) return directory.FullName;
        throw new InvalidOperationException("ai/prepare_model.py not found");
    }
}
