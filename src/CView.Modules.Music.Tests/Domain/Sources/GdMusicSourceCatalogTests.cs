using CView.Modules.Music.Domain.Sources;
using Xunit;

namespace CView.Modules.Music.Tests.Domain.Sources;

/// <summary>曲库源目录(原型标题栏搜索的「曲库源」下拉):十家聚合、默认 QQ 音乐、Id 唯一(请求参数与歌曲落库共用)。</summary>
public sealed class GdMusicSourceCatalogTests
{
    [Fact]
    public void Catalog_HasTheTenAggregatedSources_WithUniqueIds()
    {
        Assert.Equal(10, GdMusicSourceCatalog.Options.Length);
        Assert.Equal(
            GdMusicSourceCatalog.Options.Select(o => o.Id).Distinct().Count(),
            GdMusicSourceCatalog.Options.Length);
        Assert.Equal(
            ["tencent", "netease", "kuwo", "tidal", "qobuz", "joox", "bilibili", "apple", "ytmusic", "embeat"],
            GdMusicSourceCatalog.Options.Select(o => o.Id).ToList());
    }

    [Fact]
    public void Default_IsTencent_AndLeadsTheDropdown()
    {
        Assert.Equal("tencent", GdMusicSourceCatalog.Default.Id); // 原型定稿:默认 QQ 音乐
        Assert.Same(GdMusicSourceCatalog.Options[0], GdMusicSourceCatalog.Default); // 下拉第一位就是默认项
    }
}
