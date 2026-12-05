using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CubeGame.Avalonia.Scene;

namespace CubeGame.Avalonia.AI;

public record LocalSolveProgress(string Stage, string Message);
public record SolveStage(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("end_turn")] int EndTurn);
public record LocalSolveResult(string Moves, string Model, string Device, long Nodes, double Seconds, SolveStage[]? Stages = null);

public interface ILocalCubeSolver
{
    Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken);
}

/// <summary>Runs the public AlphaCube checkpoint locally, with no API credentials.</summary>
public sealed class LocalCubeSolver : ILocalCubeSolver
{
    public async Task<LocalSolveResult> SolveAsync(CubeNxN snapshot,
        Func<LocalSolveProgress, Task> progress, CancellationToken cancellationToken)
    {
        string root = FindProjectRoot();
        string python = Path.Combine(root, ".ai-venv", "bin", "python");
        if (!File.Exists(python))
            throw new InvalidOperationException("AI 실행 환경이 없습니다. 오른쪽 패널에서 AI 환경을 설치하세요.");

        var start = new ProcessStartInfo(python)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        start.ArgumentList.Add("-u");
        start.ArgumentList.Add(Path.Combine(root, "ai", "solve_cube.py"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(120));
        using var process = new Process { StartInfo = start };
        if (!process.Start()) throw new InvalidOperationException("AlphaCube 실행에 실패했습니다.");
        using var cancel = timeout.Token.Register(() => Kill(process));
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        try
        {
            string request = JsonSerializer.Serialize(new { size = snapshot.Size, faces = CubeStateCodec.CaptureFaces(snapshot), beam_width = 1024 });
            await process.StandardInput.WriteLineAsync(request.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            LocalSolveResult? result = null;
            string? error = null;
            while (await process.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var message = JsonSerializer.Deserialize<WorkerMessage>(line)
                    ?? throw new InvalidDataException("AlphaCube 응답을 읽을 수 없습니다.");
                switch (message.Event)
                {
                    case "progress":
                        await progress(new LocalSolveProgress(message.Stage ?? "loading", message.Message ?? ""));
                        break;
                    case "result":
                        result = new LocalSolveResult(message.Moves ?? "", message.Model ?? "AlphaCube small",
                            message.Device ?? "cpu", message.Nodes, message.Seconds, message.Stages);
                        break;
                    case "error":
                        error = message.Message;
                        break;
                    default:
                        throw new InvalidDataException("AlphaCube가 알 수 없는 응답을 보냈습니다.");
                }
            }
            await process.WaitForExitAsync(timeout.Token);
            string diagnostic = await stderr;
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout.IsCancellationRequested) throw new TimeoutException("AlphaCube 풀이 제한 시간(120초)을 넘었습니다.");
            if (error is not null || process.ExitCode != 0 || result is null)
                throw new InvalidOperationException(error ??
                    (string.IsNullOrWhiteSpace(diagnostic) ? "AlphaCube 결과가 없습니다." : diagnostic[..Math.Min(500, diagnostic.Length)]));
            return result;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException("AlphaCube 풀이 제한 시간(120초)을 넘었습니다.");
        }
        finally
        {
            Kill(process);
            await process.WaitForExitAsync();
            await stderr;
        }
    }

    internal static string FindProjectRoot()
    {
        foreach (string location in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        for (DirectoryInfo? directory = new(location); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "ai", "solve_cube.py")))
                return directory.FullName;
        throw new InvalidOperationException("ai/solve_cube.py를 찾을 수 없습니다. CubeGame 폴더에서 실행하세요.");
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
        catch (Win32Exception) { }
    }

    private sealed class WorkerMessage
    {
        [JsonPropertyName("event")] public string? Event { get; set; }
        [JsonPropertyName("stage")] public string? Stage { get; set; }
        [JsonPropertyName("message")] public string? Message { get; set; }
        [JsonPropertyName("moves")] public string? Moves { get; set; }
        [JsonPropertyName("model")] public string? Model { get; set; }
        [JsonPropertyName("device")] public string? Device { get; set; }
        [JsonPropertyName("nodes")] public long Nodes { get; set; }
        [JsonPropertyName("seconds")] public double Seconds { get; set; }
        [JsonPropertyName("stages")] public SolveStage[]? Stages { get; set; }
    }
}
