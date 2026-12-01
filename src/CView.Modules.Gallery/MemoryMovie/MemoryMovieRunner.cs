using System.Diagnostics;
using System.Text;

namespace CView.Modules.Gallery.MemoryMovie;

/// <summary>回忆影片一次运行的结果。</summary>
public sealed record MemoryMovieResult(int ExitCode, string OutputPath)
{
    public bool Success => ExitCode == 0;
}

/// <summary>
/// 回忆影片运行器:启动 ffmpeg 执行构建计划,解析 stderr 的 time= 汇报进度;
/// 取消/超时杀掉整棵进程树。stderr 全文带回用于失败提示。
/// </summary>
public static class MemoryMovieRunner
{
    public static async Task<MemoryMovieResult> RunAsync(
        string ffmpegPath, IReadOnlyList<string> args, MemoryMoviePlan plan,
        IProgress<double>? progress, CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in args)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        var stderr = new StringBuilder();
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (stderr)
            {
                stderr.AppendLine(e.Data);
            }

            // ffmpeg 进度行形如 "frame=… time=00:00:05.20 …"
            var marker = e.Data.IndexOf("time=", StringComparison.Ordinal);
            if (marker >= 0 && plan.TotalSeconds > 0
                && TimeSpan.TryParse(e.Data[(marker + 5)..].Split(' ')[0],
                    System.Globalization.CultureInfo.InvariantCulture, out var played))
            {
                progress?.Report(Math.Clamp(played.TotalSeconds / plan.TotalSeconds, 0, 1));
            }
        };

        if (!process.Start())
        {
            throw new InvalidOperationException("ffmpeg 启动失败");
        }

        process.BeginErrorReadLine();

        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        if (process.ExitCode != 0)
        {
            string detail;
            lock (stderr)
            {
                detail = stderr.ToString();
            }

            var tail = detail.Length > 300 ? detail[^300..] : detail;
            throw new InvalidOperationException($"ffmpeg 失败(退出码 {process.ExitCode}):{tail}");
        }

        return new MemoryMovieResult(0, plan.OutputPath);
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SystemException)
        {
            // 进程已自行退出,无需处理。
        }
    }
}
