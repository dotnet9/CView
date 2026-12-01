using CView.Modules.Gallery.ViewModels;

using Xunit;

namespace CView.Modules.Gallery.Tests;

/// <summary>拼图布局加权:1 满幅 / 2 对分 / 3 一大二小 / 4 均分;越界返回均分。</summary>
public sealed class CollageLayoutTests
{
    [Fact]
    public void One_FullBleed()
    {
        var spans = CollageLayout.ForCount(1);
        Assert.Equal([(0, 0, 2, 2)], spans);
    }

    [Fact]
    public void Two_SplitColumns()
    {
        var spans = CollageLayout.ForCount(2);
        Assert.Equal([(0, 0, 2, 1), (0, 1, 2, 1)], spans);
    }

    [Fact]
    public void Three_BigTopTwoBottom()
    {
        var spans = CollageLayout.ForCount(3);
        Assert.Equal([(0, 0, 1, 2), (1, 0, 1, 1), (1, 1, 1, 1)], spans);
    }

    [Fact]
    public void Four_Quad()
    {
        var spans = CollageLayout.ForCount(4);
        Assert.Equal([(0, 0, 1, 1), (0, 1, 1, 1), (1, 0, 1, 1), (1, 1, 1, 1)], spans);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void OutOfRange_FallsBackToQuad(int count)
    {
        var spans = CollageLayout.ForCount(count);
        Assert.All(spans, s => Assert.Equal(1, s.RowSpan));
    }
}
