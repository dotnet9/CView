using CView.Modules.Gallery.MemoryMovie;

using Xunit;

namespace CView.Modules.Gallery.Tests;

/// <summary>回忆影片构建计划/参数:输入映射、淡化偏移、输出参数纯逻辑断言。</summary>
public sealed class MemoryMovieBuilderTests
{
    [Fact]
    public void BuildArgs_SingleImage_NoXfade()
    {
        var plan = MemoryMovieBuilder.BuildPlan(["C:/a.jpg"], "C:/out.mp4");
        var args = MemoryMovieBuilder.BuildArgs(plan);

        Assert.Equal(1, plan.ImagePaths.Count);
        Assert.Contains("-loop", args);
        Assert.Contains("C:/a.jpg", args);
        Assert.DoesNotContain("xfade", string.Join(' ', args));
        Assert.Contains("libx264", args);
        Assert.Contains("C:/out.mp4", args);
    }

    [Fact]
    public void BuildArgs_ThreeImages_ChainedXfadeWithCumulativeOffsets()
    {
        var plan = MemoryMovieBuilder.BuildPlan(
            ["C:/a.jpg", "C:/b.jpg", "C:/c.jpg"], "C:/out.mp4");
        var args = MemoryMovieBuilder.BuildArgs(plan);
        var joined = string.Join(' ', args);

        // 三张 → 3 路输入、2 段 xfade;偏移按 3s 单张 - 0.5s 淡化累计(2.5 / 5)。
        Assert.Equal(3, plan.ImagePaths.Count);
        // xfade 是 filter_complex 大字符串的一部分,不是独立参数。
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(joined, "xfade=").Count);
        Assert.Contains("duration=0.5", joined);
        Assert.Contains("offset=2.5", joined);
        Assert.Contains("offset=5", joined);
        Assert.Contains("format=yuv420p", joined);
        // 3×3s − 2×0.5s 重叠 = 8s。
        Assert.Equal(8.0, plan.TotalSeconds, precision: 1);
    }

    [Fact]
    public void TotalSeconds_SinglePhoto_EqualsPerPhotoDuration()
    {
        var plan = MemoryMovieBuilder.BuildPlan(["C:/a.jpg"], "C:/out.mp4", secondsPerPhoto: 4);
        Assert.Equal(4, plan.TotalSeconds, precision: 1);
    }
}
