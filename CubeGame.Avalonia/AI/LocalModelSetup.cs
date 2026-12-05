using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CubeGame.Avalonia.AI;

public enum LocalModelState
{
    Checking,
    Ready,
    EnvironmentMissing,
    ModelMissing,
    ModelCorrupt,
    Installing,
    Downloading,
    Failed,
}

/// <summary>
/// Checks and installs the local AlphaCube files that are not stored in the repository:
/// the Python environment (.ai-venv) and the checkpoint (.ai-models).
/// Properties are read by the UI timer while work runs on background threads.
/// </summary>
public sealed class LocalModelSetup
{
    private readonly object _gate = new();
    private readonly string? _rootOverride;
    private LocalModelState _state = LocalModelState.Checking;
    private string _message = "모델 확인 중";
    private double? _progress;
    private CancellationTokenSource? _work;

    public LocalModelSetup(string? root = null) => _rootOverride = root;

    public string ModelName { get; private set; } = "AlphaCube small";
    public long ModelBytes { get; private set; }

    public LocalModelState State { get { lock (_gate) return _state; } }
    public string Message { get { lock (_gate) return _message; } }
    /// <summary>0–1 while downloading the checkpoint; null when progress is unknown.</summary>
    public double? Progress { get { lock (_gate) return _progress; } }
    public bool IsReady => State == LocalModelState.Ready;
    public bool IsBusy => State is LocalModelState.Checking or LocalModelState.Installing or LocalModelState.Downloading;

    public Task CheckAsync() => Task.Run(Check);

    /// <summary>Installs the Python environment if needed, otherwise downloads only the checkpoint.</summary>
    public async Task InstallAsync()
    {
        CancellationTokenSource work;
        lock (_gate)
        {
            if (_state is LocalModelState.Installing or LocalModelState.Downloading) return;
            _work?.Dispose();
            _work = work = new CancellationTokenSource();
        }
        try
        {
            LocalModelState found = await Task.Run(Check);
            if (found == LocalModelState.Ready) return;
            string root = Root();
            if (found == LocalModelState.EnvironmentMissing)
            {
                Set(LocalModelState.Installing, "AI 실행 환경 설치 중 (Python 패키지)", null);
                await RunAsync("/bin/bash", new[] { Path.Combine(root, "setup-local-ai.sh") }, root,
                    line => Set(LocalModelState.Installing, Shorten(line), null), work.Token);
            }
            else
            {
                Set(LocalModelState.Downloading, $"{ModelName} 다운로드 준비 중", 0);
                await RunAsync(PythonPath(root), new[] { "-u", Path.Combine(root, "ai", "prepare_model.py"), "--json" },
                    root, OnDownloadEvent, work.Token);
            }
            if (Check() != LocalModelState.Ready)
                Set(LocalModelState.Failed, "설치 후 검사에 실패했습니다. 다시 시도하세요.", null);
        }
        catch (OperationCanceledException)
        {
            Check();
            lock (_gate) _message = "취소했습니다. " + _message;
        }
        catch (Exception error)
        {
            Set(LocalModelState.Failed, Shorten(error.Message), null);
        }
    }

    public void Cancel()
    {
        lock (_gate) _work?.Cancel();
    }

    public LocalModelState Check()
    {
        try
        {
            string root = Root();
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "ai", "model-manifest.json")));
            var info = manifest.RootElement;
            ModelName = info.GetProperty("name").GetString() ?? ModelName;
            ModelBytes = info.GetProperty("bytes").GetInt64();
            string model = Path.Combine(root, ".ai-models", info.GetProperty("filename").GetString() ?? "");
            string expected = info.GetProperty("sha256").GetString() ?? "";

            if (!File.Exists(PythonPath(root)))
                return Set(LocalModelState.EnvironmentMissing, "AI 실행 환경과 모델이 없습니다.", null);
            if (!File.Exists(model))
                return Set(LocalModelState.ModelMissing, $"{ModelName} 모델이 없습니다.", null);
            if (new FileInfo(model).Length != ModelBytes || !Sha256(model).Equals(expected, StringComparison.OrdinalIgnoreCase))
                return Set(LocalModelState.ModelCorrupt, "모델 파일이 손상되었거나 버전이 다릅니다.", null);
            return Set(LocalModelState.Ready, $"{ModelName} 모델 준비됨", null);
        }
        catch (Exception error)
        {
            return Set(LocalModelState.Failed, Shorten(error.Message), null);
        }
    }

    private void OnDownloadEvent(string line)
    {
        using var json = JsonDocument.Parse(line);
        var root = json.RootElement;
        switch (root.GetProperty("event").GetString())
        {
            case "progress":
                long done = root.GetProperty("done").GetInt64();
                long total = Math.Max(1, root.GetProperty("total").GetInt64());
                Set(LocalModelState.Downloading,
                    $"다운로드 중 {done / 1_000_000.0:F1} / {total / 1_000_000.0:F1} MB", (double)done / total);
                break;
            case "ready":
                Set(LocalModelState.Downloading, "모델 검사 중", 1);
                break;
            case "error":
                throw new InvalidOperationException(root.GetProperty("message").GetString() ?? "다운로드 실패");
        }
    }

    private static async Task RunAsync(string program, IEnumerable<string> arguments, string root,
        Action<string> onLine, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException($"{Path.GetFileName(program)} 실행에 실패했습니다.");
        using var cancel = cancellationToken.Register(() => Kill(process));
        var tail = new Queue<string>();
        Task errors = Task.Run(async () =>
        {
            while (await process.StandardError.ReadLineAsync() is { } line)
                lock (tail)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    tail.Enqueue(line.Trim());
                    if (tail.Count > 5) tail.Dequeue();
                }
        });
        try
        {
            while (await process.StandardOutput.ReadLineAsync(cancellationToken) is { } line)
                if (!string.IsNullOrWhiteSpace(line)) onLine(line.Trim());
            await process.WaitForExitAsync(cancellationToken);
            await errors;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        finally
        {
            Kill(process);
        }
        if (process.ExitCode != 0)
        {
            string detail;
            lock (tail) detail = tail.Count > 0 ? tail.ToArray()[^1] : $"종료 코드 {process.ExitCode}";
            throw new InvalidOperationException(detail);
        }
    }

    private LocalModelState Set(LocalModelState state, string message, double? progress)
    {
        lock (_gate)
        {
            _state = state;
            _message = message;
            _progress = progress;
        }
        return state;
    }

    private string Root() => _rootOverride ?? LocalCubeSolver.FindProjectRoot();

    private static string PythonPath(string root) => Path.Combine(root, ".ai-venv", "bin", "python");

    private static string Sha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static string Shorten(string text)
    {
        text = text.Replace('\n', ' ').Trim();
        return text.Length <= 140 ? text : text[..137] + "...";
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
    }
}
