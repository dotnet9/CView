namespace CView.Modules.Gallery.MemoryMovie;

/// <summary>回忆影片构建参数(纯逻辑,离线可测):N 张照片 → 交叉淡化拼成 MP4 的 ffmpeg 参数。</summary>
public sealed record MemoryMoviePlan(
    IReadOnlyList<string> ImagePaths,
    int SecondsPerPhoto,
    double FadeSeconds,
    int Width,
    int Height,
    string OutputPath)
{
    /// <summary>成片总时长:N×单张 − (N−1)×淡化重叠。</summary>
    public double TotalSeconds =>
        Math.Max(SecondsPerPhoto, ImagePaths.Count * SecondsPerPhoto - (ImagePaths.Count - 1) * FadeSeconds);
}

/// <summary>
/// 回忆影片的 ffmpeg 参数构建:每张照片静帧放大为 1280×720 片段(3s),
/// 相邻片段以 0.5s 交叉淡化串联;输出 H.264 + faststart。纯逻辑,离线可测。
/// </summary>
public static class MemoryMovieBuilder
{
    public const int SecondsPerPhoto = 3;
    public const double FadeSeconds = 0.5;
    public const int OutputWidth = 1280;
    public const int OutputHeight = 720;

    /// <summary>构建 ffmpeg 参数;照片按传入顺序拼接,至少需要 1 张。</summary>
    public static MemoryMoviePlan BuildPlan(
        IReadOnlyList<string> imagePaths, string outputPath,
        int secondsPerPhoto = SecondsPerPhoto, double fadeSeconds = FadeSeconds) =>
        new(imagePaths, secondsPerPhoto, fadeSeconds, OutputWidth, OutputHeight, outputPath);

    /// <summary>完整 ffmpeg 命令行参数(不含可执行文件路径)。</summary>
    public static IReadOnlyList<string> BuildArgs(MemoryMoviePlan plan)
    {
        var args = new List<string>();
        foreach (var image in plan.ImagePaths)
        {
            args.Add("-loop");
            args.Add("1");
            args.Add("-t");
            args.Add(plan.SecondsPerPhoto.ToString("0.##"));
            args.Add("-i");
            args.Add(image);
        }

        var filters = new List<string>();
        for (var i = 0; i < plan.ImagePaths.Count; i++)
        {
            filters.Add(
                $"[{i}:v]scale={plan.Width}:{plan.Height}:force_original_aspect_ratio=increase," +
                $"crop={plan.Width}:{plan.Height},setsar=1[v{i}]");
        }

        var filterComplex = string.Join(";", filters);
        if (plan.ImagePaths.Count > 1)
        {
            // 串联交叉淡化:[v0][v1]xfade=...[x1];[x1][v2]xfade=...[x2]…
            var offset = plan.SecondsPerPhoto - plan.FadeSeconds;
            var last = "v0";
            for (var i = 1; i < plan.ImagePaths.Count; i++)
            {
                var current = $"v{i}";
                var mixed = $"x{i}";
                filterComplex += $";[{last}][{current}]xfade=transition=fade:duration={plan.FadeSeconds:0.##}:offset={offset:0.##}[{mixed}]";
                last = mixed;
                offset += plan.SecondsPerPhoto - plan.FadeSeconds;
            }

            filterComplex += $";[{last}]format=yuv420p[vout]";
        }
        else
        {
            filterComplex += ";[v0]format=yuv420p[vout]";
        }

        args.Add("-filter_complex");
        args.Add(filterComplex);
        args.Add("-map");
        args.Add("[vout]");
        args.Add("-c:v");
        args.Add("libx264");
        args.Add("-preset");
        args.Add("veryfast");
        args.Add("-crf");
        args.Add("20");
        args.Add("-movflags");
        args.Add("+faststart");
        args.Add("-y");
        args.Add(plan.OutputPath);
        return args;
    }
}
