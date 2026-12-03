using CView.Modules.Music.Domain.Search;
using CView.Modules.Music.Domain.Sources;
using CView.Modules.Music.Infrastructure.Sources;
using CView.Modules.Music.TestSupport;
using Lang = CView.Modules.Music.Localization.Language;
using Tr = CView.Shell.Localization.Tr;
using Xunit;

namespace CView.Modules.Music.Tests.Infrastructure.Sources;

/// <summary>搜歌源检索适配器:不支持搜歌的源给出点名的原因;同一源同一词第二次不再打接口。</summary>
public sealed class OnlineSongSearchTests : IDisposable
{
    private readonly MusicTestLibrary _lib = new();

    public void Dispose() => _lib.Dispose();

    [Fact]
    public async Task SearchAsync_StationSource_ThrowsNamingTheSource()
    {
        var station = _lib.Database.AddSource("电台", "http://radio.example/list.m3u", MusicSourceKinds.M3u);

        var error = await Assert.ThrowsAsync<MusicSourceException>(
            () => new OnlineSongSearch().SearchAsync(station, "周杰伦"));

        Assert.Equal(Tr.F(Lang.Provider.SearchNotSupportedFormat, station.Name), error.Message);
    }

    [Fact]
    public async Task SearchAsync_UnknownKind_ThrowsNamingTheKind()
    {
        var odd = _lib.Database.AddSource("怪源", "http://odd.example", "nope");

        var error = await Assert.ThrowsAsync<MusicSourceException>(
            () => new OnlineSongSearch().SearchAsync(odd, "周杰伦"));

        Assert.Equal(Tr.F(Lang.Player.UnknownSourceKindFormat, "nope"), error.Message);
    }

    [Fact]
    public async Task SearchAsync_SameSourceAndKeywordAgain_IsServedFromCache()
    {
        using var stub = new GdStub();
        var source = stub.AddSource(_lib.Database);
        var search = new OnlineSongSearch();

        var first = await search.SearchAsync(source, "周杰伦");
        var requestsAfterFirst = stub.Requests;
        var second = await search.SearchAsync(source, "周杰伦");

        Assert.Equal(["晴天", "七里香"], first.Select(song => song.Name).ToList());
        Assert.Equal(first.Select(song => song.SongId).ToList(), second.Select(song => song.SongId).ToList());
        Assert.True(requestsAfterFirst >= 1); // 第一次确实打到了假服务
        Assert.Equal(requestsAfterFirst, stub.Requests); // 第二次走缓存
    }
}
