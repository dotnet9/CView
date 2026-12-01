using CView.Modules.Music.Sources;

using Xunit;

namespace CView.Modules.Music.Tests;

/// <summary>音乐源 Provider 解析纯逻辑:RadioBrowser/GD/Music-Api 三形态 JSON。</summary>
public sealed class MusicSourceProviderParseTests
{
    [Fact]
    public void RadioBrowser_Parse_MapsNameUrlAndFirstTag()
    {
        const string json = """
            [
              { "name": "Jazz FM", "url_resolved": "http://jazz.example/stream", "tags": "jazz,smooth", "country": "UK" },
              { "name": "Broken", "url": "" }
            ]
            """;
        var stations = RadioBrowserProvider.ParseStations(json);

        Assert.Equal(1, stations.Count);
        Assert.Equal("Jazz FM", stations[0].Name);
        Assert.Equal("http://jazz.example/stream", stations[0].Url);
        Assert.Equal("jazz", stations[0].Group);
    }

    [Fact]
    public void GdMusic_ParseSongs_MapsIdUrlIdNameArtist()
    {
        const string json = """
            [
              { "id": "1", "url_id": "1u", "name": "晴天", "artist": ["周杰伦"], "source": "netease" },
              { "id": "2", "name": "七里香", "artist": ["周杰伦"], "source": "kuwo" }
            ]
            """;
        var songs = GdMusicProvider.ParseSongs(json, "kuwo");

        Assert.Equal(2, songs.Count);
        Assert.Equal("晴天", songs[0].Name);
        Assert.Equal("1u", songs[0].UrlId);
        Assert.Equal("netease", songs[0].SourceId);
        Assert.Equal("周杰伦", songs[0].Artist);
        // 无 url_id 回落 id。
        Assert.Equal("2", songs[1].UrlId);
    }

    [Fact]
    public void GdMusic_ParseUrl_ExtractsUrlField()
    {
        Assert.Equal("http://s/a.m3u8", GdMusicProvider.ParseUrl("""{"url":"http://s/a.m3u8"}"""));
        Assert.Null(GdMusicProvider.ParseUrl("{}"));
        Assert.Null(GdMusicProvider.ParseUrl("not-json"));
    }

    [Fact]
    public void MusicApi_ParseSearch_LenientFields()
    {
        const string json = """
            { "code": 0, "data": [
              { "id": "9", "title": "七里香", "singer": "周杰伦", "platform": "kuwo" }
            ] }
            """;
        var songs = MusicApiProvider.ParseSearch(json);

        Assert.Single(songs);
        Assert.Equal("七里香", songs[0].Name);
        Assert.Equal("9", songs[0].SongId);
        Assert.Equal("周杰伦", songs[0].Artist);
        Assert.Equal("kuwo", songs[0].SourceId);
    }
}
